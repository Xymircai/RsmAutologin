// SPDX-License-Identifier: MPL-2.0
using System.Collections.Concurrent;

namespace EasLoginHelper;

public sealed class IpgDecryptMonitor : IDisposable
{
    private static readonly TimeSpan DebounceDelay = TimeSpan.FromMilliseconds(900);
    private static readonly TimeSpan CooldownWindow = TimeSpan.FromSeconds(60);

    private readonly IpgDecryptSettingsStore _store;
    private readonly IpgStaRunner _sta = new();
    private readonly IpgWorkerClient _worker = new();
    private readonly SemaphoreSlim _operationGate = new(1, 1);
    private readonly object _watchLock = new();
    private readonly object _opLock = new();
    private readonly List<FileSystemWatcher> _watchers = [];
    private readonly ConcurrentDictionary<string, DateTime> _pendingFiles = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, int> _pendingFileRetries = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, long> _selfDecryptedSuppressUntil = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, (DateTime AttemptUtc, DateTime LastWriteUtc)> _cooldowns = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<Guid, IpgTargetStatus> _targetStatuses = new();
    private readonly ConcurrentDictionary<Guid, IpgFailedFileRecord[]> _targetFailedFiles = new();
    private readonly ConcurrentDictionary<Guid, string[]> _targetPendingFiles = new();
    private readonly System.Threading.Timer _debounceTimer;
    private readonly CancellationTokenSource _stopping = new();
    private CancellationTokenSource? _operationCts;
    private int _activeOperations;
    private int _autoDrainRunning;
    private bool _paused;
    private bool _disposed;

    public string Status { get; private set; } = "请添加需要解密的文件夹路径。";
    public bool Paused => _paused;
    public bool Busy => Volatile.Read(ref _activeOperations) > 0;
    public IpgDecryptSettingsStore Store => _store;

    public event Action<string, bool>? StatusChanged;
    public event Action<IpgTargetStatus>? TargetStatusUpdated;
    public event Action<bool>? BusyChanged;
    public event Action? ConfigurationReloaded;

    public IpgDecryptMonitor(IpgDecryptSettingsStore store)
    {
        _store = store;
        _debounceTimer = new System.Threading.Timer(_ => _ = DrainPendingAutoFilesAsync(), null, Timeout.Infinite, Timeout.Infinite);
        RebuildWatchers();
        UpdateIdleStatus();
    }

    public IpgTargetStatus? GetTargetStatus(Guid id) =>
        _targetStatuses.TryGetValue(id, out var status) ? status : null;

    public IReadOnlyList<IpgFailedFileRecord> GetFailedFiles(Guid id) =>
        _targetFailedFiles.TryGetValue(id, out var items) ? items : [];

    internal void SetFailedFilesForTest(Guid id, IEnumerable<IpgFailedFileRecord> records) =>
        _targetFailedFiles[id] = records.ToArray();

    public Task<string> WriteDiagnosticsAsync() => IpgDiagnostics.WriteAsync(_store, _worker);

    public void Pause(bool paused)
    {
        if (_disposed || _paused == paused) return;
        _paused = paused;
        if (paused) CancelCurrentOperation();
        RebuildWatchers();
        UpdateIdleStatus();
        ConfigurationReloaded?.Invoke();
    }

    public void CancelCurrentOperation()
    {
        if (_disposed) return;
        var cancelled = false;
        lock (_opLock)
        {
            if (_operationCts is { IsCancellationRequested: false })
            {
                _operationCts.Cancel();
                cancelled = true;
            }
        }
        if (cancelled)
            PublishStatus("正在停止当前扫描/解密...", false);
    }

    public void ConfigurationChanged(bool triggerInitialScan = false)
    {
        if (_disposed) return;
        var validIds = _store.Current.Targets.Select(t => t.Id).ToHashSet();
        foreach (var existing in _targetStatuses.Keys.ToArray())
            if (!validIds.Contains(existing)) _targetStatuses.TryRemove(existing, out _);
        foreach (var existing in _targetFailedFiles.Keys.ToArray())
            if (!validIds.Contains(existing)) _targetFailedFiles.TryRemove(existing, out _);
        foreach (var existing in _targetPendingFiles.Keys.ToArray())
            if (!validIds.Contains(existing)) _targetPendingFiles.TryRemove(existing, out _);

        RebuildWatchers();
        UpdateIdleStatus();
        ConfigurationReloaded?.Invoke();
        if (triggerInitialScan && _store.Current.FeatureUnlocked && _store.Current.AutoDecryptEnabled && !_paused && _store.Current.Targets.Count > 0)
            _ = DecryptTargetsAsync(_store.Current.Targets.ToArray(), fromAutoMonitor: true);
    }

    public async Task RefreshStatusesAsync(IEnumerable<IpgTargetEntry>? subset = null, bool forceFullScan = false)
    {
        if (_disposed) return;
        var targets = ResolveLatestTargets(subset);
        if (targets.Length == 0)
        {
            UpdateIdleStatus();
            return;
        }

        OperationScope? op = null;
        try
        {
            op = await BeginOperationScopeAsync();
            var token = op.Token;
            targets = ResolveLatestTargets(subset);
            if (targets.Length == 0)
            {
                UpdateIdleStatus();
                return;
            }
            PublishStatus(forceFullScan ? "正在全量扫描路径的 IP-Guard 加密状态..." : "正在增量扫描路径的 IP-Guard 加密状态...", false);
            var includeSub = _store.Current.IncludeSubdirectories;
            var totalEncrypted = 0;
            var totalNoPerm = 0;
            var ipgMissing = false;

            foreach (var target in targets)
            {
                if (token.IsCancellationRequested) break;
                var status = await InspectTargetAsync(target, includeSub, forceFullScan, token);
                _targetStatuses[target.Id] = status;
                TargetStatusUpdated?.Invoke(status);
                totalEncrypted += status.EncryptedCount;
                totalNoPerm += status.NoPermissionCount;
                ipgMissing |= status.IpgMissing;
            }

            if (token.IsCancellationRequested && !_stopping.IsCancellationRequested)
                PublishStatus("已手动停止扫描，现在可以添加或移除文件夹。", false);
            else if (ipgMissing)
                PublishStatus(IpgUnavailableStatusMessage(), false);
            else if (totalEncrypted > 0)
                PublishStatus($"扫描完成：发现 {totalEncrypted} 个可解密文件" + (totalNoPerm > 0 ? $"，{totalNoPerm} 个无解密权限。" : "，点击「全部解密」即可处理。"), false);
            else if (totalNoPerm > 0)
                PublishStatus($"扫描完成：发现 {totalNoPerm} 个已加密文件，但本机暂无解密授权。", false);
            else if (targets.Any(t => _targetStatuses.TryGetValue(t.Id, out var s) && s.StatusText.Contains("资源管理器", StringComparison.Ordinal)))
                PublishStatus("扫描完成：已通过资源管理器识别 IP-Guard，点击「全部解密」可直接对加密文件执行解密。", false);
            else if (targets.Any(t => _targetStatuses.TryGetValue(t.Id, out var s) && s.FailedCount > 0))
                PublishStatus("扫描完成：部分文件检查异常或菜单未响应，可右键文件夹查看明细并点击「全部解密」重试。", false);
            else if (targets.All(t => _targetStatuses.TryGetValue(t.Id, out var s) && s.StatusText.Contains("无新增", StringComparison.Ordinal)))
                PublishStatus("增量扫描完成：所选文件夹均无新增或修改的文件，已跳过历史文件。", false);
            else
                PublishStatus("扫描完成：当前待查文件均为未加密状态。", false);
        }
        catch (OperationCanceledException)
        {
            if (!_stopping.IsCancellationRequested)
                PublishStatus("已手动停止扫描，现在可以添加或移除文件夹。", false);
        }
        finally
        {
            op?.Dispose();
        }
    }

    public async Task<IpgBatchSummary> DecryptTargetsAsync(IEnumerable<IpgTargetEntry>? subset = null,
        bool fromAutoMonitor = false, bool forceFullScan = false)
    {
        if (_disposed)
            return new IpgBatchSummary(0, 0, 0, 0, 0, 0, false, "");

        var targets = ResolveLatestTargets(subset);
        if (targets.Length == 0)
        {
            if (!fromAutoMonitor) PublishStatus("请先添加需要解密的文件夹路径。", false);
            return new IpgBatchSummary(0, 0, 0, 0, 0, 0, false, "没有可处理的文件夹。");
        }

        var totalFiles = 0;
        var skippedHistorical = 0;
        var decrypted = 0;
        var already = 0;
        var noPerm = 0;
        var unconfirmed = 0;
        var failed = 0;
        var ipgMissing = false;
        OperationScope? op = null;
        try
        {
            op = await BeginOperationScopeAsync();
            var token = op.Token;
            // Re-resolve targets after waiting for the operation gate so newly updated watermarks are used.
            targets = ResolveLatestTargets(subset);
            if (targets.Length == 0)
                return new IpgBatchSummary(0, 0, 0, 0, 0, 0, false, "没有可处理的文件夹。");

            var includeSub = _store.Current.IncludeSubdirectories;
            var silent = _store.Current.SilentDecrypt;

            if (!fromAutoMonitor)
                PublishStatus(forceFullScan ? "正在全量扫描并解密指定文件夹..." : "正在检查新增/修改文件并执行解密...", false);

            foreach (var target in targets)
            {
                if (token.IsCancellationRequested) break;
                var targetResult = await ProcessTargetAsync(target, includeSub, silent, fromAutoMonitor, forceFullScan, token);
                _targetStatuses[target.Id] = targetResult.Status;
                TargetStatusUpdated?.Invoke(targetResult.Status);

                totalFiles += targetResult.TotalFiles;
                skippedHistorical += targetResult.SkippedHistorical;
                decrypted += targetResult.Decrypted;
                already += targetResult.Already;
                noPerm += targetResult.NoPerm;
                unconfirmed += targetResult.Unconfirmed;
                failed += targetResult.Failed;
                ipgMissing |= targetResult.IpgMissing;
            }

            if (token.IsCancellationRequested && !_stopping.IsCancellationRequested)
            {
                var stoppedText = decrypted > 0
                    ? $"已手动停止解密（已成功解密 {decrypted} 个文件），现在可以添加或移除文件夹。"
                    : "已手动停止扫描/解密，现在可以添加或移除文件夹。";
                PublishStatus(stoppedText, false);
                return new IpgBatchSummary(totalFiles, decrypted, already, noPerm, unconfirmed, failed, ipgMissing, stoppedText);
            }

            var summaryText = FormatSummary(totalFiles, skippedHistorical, decrypted, already, noPerm, unconfirmed, failed, ipgMissing, fromAutoMonitor);
            var notifyBalloon = !silent && (fromAutoMonitor ? decrypted > 0 : (decrypted > 0 || noPerm > 0 || failed > 0 || unconfirmed > 0 || ipgMissing));
            if (!fromAutoMonitor || decrypted > 0 || ipgMissing)
                PublishStatus(summaryText, notifyBalloon);

            return new IpgBatchSummary(totalFiles, decrypted, already, noPerm, unconfirmed, failed, ipgMissing, summaryText);
        }
        catch (OperationCanceledException)
        {
            var stoppedText = decrypted > 0
                ? $"已手动停止解密（已成功解密 {decrypted} 个文件），现在可以添加或移除文件夹。"
                : "已手动停止扫描/解密，现在可以添加或移除文件夹。";
            if (!_stopping.IsCancellationRequested) PublishStatus(stoppedText, false);
            return new IpgBatchSummary(totalFiles, decrypted, already, noPerm, unconfirmed, failed, ipgMissing, stoppedText);
        }
        finally
        {
            op?.Dispose();
        }
    }

    private IpgTargetEntry[] ResolveLatestTargets(IEnumerable<IpgTargetEntry>? subset)
    {
        if (subset is null) return _store.Current.Targets.ToArray();
        var ids = subset.Select(t => t.Id).ToHashSet();
        return _store.Current.Targets.Where(t => ids.Contains(t.Id)).ToArray();
    }

    internal static bool IsRetryableFailureCategory(string category) =>
        category is "待确认" or "解密失败" or "检查失败" or "菜单未响应";

    internal static bool ShouldAdvanceWatermarkAfterInspect(
        int encrypted, int noPerm, int explorerReady, int failedRecordCount, int ipgMissingCount) =>
        encrypted == 0 && noPerm == 0 && explorerReady == 0 && failedRecordCount == 0 && ipgMissingCount == 0;

    internal static bool ShouldAdvanceWatermarkAfterProcess(
        bool cancelled, bool ipgMissing, int unconfirmed, int failed, int ipgMissingCount,
        int skippedByCooldown, int missingCount) =>
        !cancelled && !ipgMissing && unconfirmed == 0 && failed == 0 &&
        ipgMissingCount == 0 && skippedByCooldown == 0 && missingCount == 0;

    private async Task<IpgTargetStatus> InspectTargetAsync(IpgTargetEntry target, bool includeSub, bool forceFullScan, CancellationToken token)
    {
        if (token.IsCancellationRequested)
            return new IpgTargetStatus(target.Id, "已停止", 0, 0, false, false);

        if (!await CheckTargetExistsAsync(target, token))
            return new IpgTargetStatus(target.Id, target.IsDirectory ? "文件夹不存在" : "文件不存在", 0, 0, true, false);

        if (!target.IsDirectory)
        {
            var inspection = await InspectFileAsync(target.Path, token);
            return new IpgTargetStatus(target.Id, inspection.Detail,
                inspection.State == IpgFileState.EncryptedCanDecrypt ? 1 : 0,
                inspection.State == IpgFileState.EncryptedNoPermission ? 1 : 0,
                inspection.State == IpgFileState.Missing,
                inspection.State == IpgFileState.IpgNotInstalled);
        }

        var scanStartedUtc = DateTime.UtcNow;
        var sinceUtc = forceFullScan ? null : target.LastScannedUtc;
        TargetStatusUpdated?.Invoke(new IpgTargetStatus(target.Id, sinceUtc.HasValue ? "正在增量扫描..." : "正在全量枚举文件...", 0, 0, false, false));
        var enumResult = await EnumerateTargetFilesAsync(target, includeSub, sinceUtc, token);
        if (token.IsCancellationRequested)
            return new IpgTargetStatus(target.Id, "已停止", 0, 0, false, false);

        var files = enumResult.Files;
        var hasPendingRetries = _targetFailedFiles.TryGetValue(target.Id, out var prevFails) &&
            prevFails.Any(r => IsRetryableFailureCategory(r.Category));
        if (files.Length == 0)
        {
            if (enumResult.IncrementalApplied && enumResult.SkippedHistoricalCount > 0)
            {
                if (!hasPendingRetries)
                    _store.UpdateTargetWatermark(target.Id, scanStartedUtc);
                return new IpgTargetStatus(target.Id, $"无新增/更新（跳过 {enumResult.SkippedHistoricalCount} 历史文件）", 0, 0, false, false,
                    prevFails?.Length ?? 0);
            }
            return new IpgTargetStatus(target.Id, "空文件夹", 0, 0, false, false);
        }

        var clientPresent = IpgShellDecryptor.IsIpgClientPresent();
        var encrypted = 0;
        var noPerm = 0;
        var explorerReady = 0;
        var ipgDetected = 0;
        var ipgMissingCount = 0;
        var checkedCount = 0;
        var failedRecords = new List<IpgFailedFileRecord>();
        var pendingDecryptPaths = new List<string>();
        var lastProgressTick = Environment.TickCount64;

        foreach (var file in files)
        {
            if (token.IsCancellationRequested) break;
            var inspection = await InspectFileAsync(file, token);
            checkedCount++;
            if (inspection.State == IpgFileState.IpgNotInstalled)
            {
                ipgMissingCount++;
                if (clientPresent && failedRecords.Count < 500)
                    failedRecords.Add(new IpgFailedFileRecord(file, "菜单未响应", inspection.Detail, DateTime.UtcNow));
                if (!clientPresent && ipgDetected == 0 && ipgMissingCount >= 3)
                    return new IpgTargetStatus(target.Id, "未检测到 IP-Guard", 0, 0, false, true);
            }
            else if (inspection.State == IpgFileState.Error)
            {
                if (failedRecords.Count < 500)
                    failedRecords.Add(new IpgFailedFileRecord(file, "检查失败", inspection.Detail, DateTime.UtcNow));
            }
            else if (inspection.State is IpgFileState.NotEncrypted or IpgFileState.EncryptedCanDecrypt or IpgFileState.EncryptedNoPermission or IpgFileState.ExplorerProxyReady)
            {
                ipgDetected++;
                if (inspection.State == IpgFileState.EncryptedCanDecrypt)
                {
                    encrypted++;
                    if (pendingDecryptPaths.Count < 2000) pendingDecryptPaths.Add(file);
                }
                else if (inspection.State == IpgFileState.EncryptedNoPermission)
                {
                    noPerm++;
                    if (failedRecords.Count < 500)
                        failedRecords.Add(new IpgFailedFileRecord(file, "无解密权限", inspection.Detail, DateTime.UtcNow));
                }
                else if (inspection.State == IpgFileState.ExplorerProxyReady)
                {
                    explorerReady++;
                    if (pendingDecryptPaths.Count < 2000) pendingDecryptPaths.Add(file);
                }
            }

            var now = Environment.TickCount64;
            if (now - lastProgressTick >= 350)
            {
                lastProgressTick = now;
                var modeLabel = enumResult.IncrementalApplied ? "增量扫描中" : "扫描中";
                var progressText = $"{modeLabel} ({checkedCount}/{files.Length})";
                TargetStatusUpdated?.Invoke(new IpgTargetStatus(target.Id, progressText, encrypted, noPerm, false, false));
                var label = Path.GetFileName(target.Path);
                if (string.IsNullOrEmpty(label)) label = target.Path;
                PublishStatus($"正在{modeLabel}「{label}」：{checkedCount}/{files.Length} 个文件（可随时点「停止扫描」）...", false);
            }
        }

        if (token.IsCancellationRequested)
        {
            if (failedRecords.Count > 0) _targetFailedFiles[target.Id] = failedRecords.ToArray();
            if (pendingDecryptPaths.Count > 0) _targetPendingFiles[target.Id] = pendingDecryptPaths.ToArray();
            return new IpgTargetStatus(target.Id, $"已停止（已扫 {checkedCount}/{files.Length}）", encrypted, noPerm, false, false, failedRecords.Count);
        }

        _targetFailedFiles[target.Id] = failedRecords.ToArray();
        _targetPendingFiles[target.Id] = pendingDecryptPaths.ToArray();

        if (ipgDetected == 0 && ipgMissingCount > 0)
            return new IpgTargetStatus(target.Id, clientPresent ? "IP-Guard 菜单不可用" : "未检测到 IP-Guard", 0, 0, false, true, failedRecords.Count);

        // Only advance the watermark during read-only inspection if every file was cleanly confirmed unencrypted.
        if (ShouldAdvanceWatermarkAfterInspect(encrypted, noPerm, explorerReady, failedRecords.Count, ipgMissingCount))
            _store.UpdateTargetWatermark(target.Id, scanStartedUtc);

        var prefix = enumResult.IncrementalApplied ? "增量" : "";
        var text = encrypted > 0
            ? (noPerm > 0 ? $"{prefix}可解密 {encrypted} / 无权限 {noPerm}" : $"{prefix}含 {encrypted} 个加密文件")
            : noPerm > 0
                ? $"{prefix}含 {noPerm} 个无权限加密文件"
                : explorerReady > 0
                    ? $"待解密 {explorerReady} 个（资源管理器识别）"
                    : failedRecords.Count > 0
                        ? $"{prefix}检查异常 {failedRecords.Count} 个（右键可查看）"
                        : enumResult.IncrementalApplied
                            ? $"新增 {files.Length} 个均未加密（跳过 {enumResult.SkippedHistoricalCount} 历史）"
                            : $"共 {files.Length} 个文件（未加密）";
        return new IpgTargetStatus(target.Id, text, encrypted, noPerm, false, false, failedRecords.Count);
    }

    private async Task<(IpgTargetStatus Status, int TotalFiles, int SkippedHistorical, int Decrypted, int Already, int NoPerm, int Unconfirmed, int Failed, bool IpgMissing)>
        ProcessTargetAsync(IpgTargetEntry target, bool includeSub, bool silent, bool fromAutoMonitor, bool forceFullScan, CancellationToken token)
    {
        if (token.IsCancellationRequested)
            return (new IpgTargetStatus(target.Id, "已停止", 0, 0, false, false), 0, 0, 0, 0, 0, 0, 0, false);

        if (!await CheckTargetExistsAsync(target, token))
            return (new IpgTargetStatus(target.Id, target.IsDirectory ? "文件夹不存在" : "文件不存在", 0, 0, true, false), 0, 0, 0, 0, 0, 0, 0, false);

        var scanStartedUtc = DateTime.UtcNow;
        var sinceUtc = forceFullScan ? null : target.LastScannedUtc;
        TargetStatusUpdated?.Invoke(new IpgTargetStatus(target.Id, sinceUtc.HasValue ? "正在增量扫描..." : "正在全量枚举文件...", 0, 0, false, false));
        var enumResult = await EnumerateTargetFilesAsync(target, includeSub, sinceUtc, token);
        if (token.IsCancellationRequested)
            return (new IpgTargetStatus(target.Id, "已停止", 0, 0, false, false), 0, 0, 0, 0, 0, 0, 0, false);

        var enumeratedSet = new HashSet<string>(enumResult.Files, StringComparer.OrdinalIgnoreCase);
        var extraFiles = new List<string>();
        var existingFailureByPath = new Dictionary<string, IpgFailedFileRecord>(StringComparer.OrdinalIgnoreCase);

        if (_targetPendingFiles.TryGetValue(target.Id, out var pendingFiles) && pendingFiles.Length > 0)
        {
            extraFiles.AddRange(pendingFiles);
        }

        if (_targetFailedFiles.TryGetValue(target.Id, out var previousFailures))
        {
            foreach (var rec in previousFailures)
            {
                existingFailureByPath[rec.Path] = rec;
                if (IsRetryableFailureCategory(rec.Category))
                    extraFiles.Add(rec.Path);
            }
        }

        // Only pre-filter retry/pending files with local File.Exists when not using the desktop worker;
        // elevated File.Exists returns false for user-mapped network drives.
        IEnumerable<string> candidateExtras = _worker.CanUseDesktopWorker
            ? extraFiles
            : extraFiles.Where(File.Exists);

        var files = enumResult.Files.Concat(candidateExtras).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        if (files.Length == 0)
        {
            _targetFailedFiles[target.Id] = [];
            _targetPendingFiles[target.Id] = [];
            if (enumResult.IncrementalApplied && enumResult.SkippedHistoricalCount > 0)
            {
                _store.UpdateTargetWatermark(target.Id, scanStartedUtc);
                var skipStatus = new IpgTargetStatus(target.Id, $"无新增/更新（跳过 {enumResult.SkippedHistoricalCount} 历史文件）", 0, 0, false, false);
                return (skipStatus, 0, enumResult.SkippedHistoricalCount, 0, 0, 0, 0, 0, false);
            }
            return (new IpgTargetStatus(target.Id, "空文件夹", 0, 0, false, false), 0, 0, 0, 0, 0, 0, 0, false);
        }

        var clientPresent = IpgShellDecryptor.IsIpgClientPresent();
        int decrypted = 0, already = 0, noPerm = 0, unconfirmed = 0, failed = 0, ipgMissingCount = 0,
            skippedByCooldown = 0, missingCount = 0, checkedCount = 0;
        var failedRecords = new List<IpgFailedFileRecord>();
        var remainingPending = new List<string>();
        var ipgMissing = false;
        var lastProgressTick = Environment.TickCount64;

        IpgSilentTrace.Write($"=== ProcessTarget start (version={Branding.FileVersion}, elevated={Diagnostics.IsElevated()}, files={files.Length}, skippedHistorical={enumResult.SkippedHistoricalCount}, incremental={enumResult.IncrementalApplied}, silent={silent}, auto={fromAutoMonitor}, useWorker={_worker.CanUseDesktopWorker}) ===");
        using var silentScope = new IpgSilentDecryptScope(silent);
        foreach (var file in files)
        {
            if (token.IsCancellationRequested) break;
            if (fromAutoMonitor && ShouldSkipCooldown(file))
            {
                skippedByCooldown++;
                if (existingFailureByPath.TryGetValue(file, out var prevRecord) && failedRecords.Count < 500)
                    failedRecords.Add(prevRecord);
                if (remainingPending.Count < 2000) remainingPending.Add(file);
                continue;
            }

            var result = await DecryptFileAsync(file, silent, silentScope, token);
            checkedCount++;
            switch (result.Outcome)
            {
                case IpgDecryptOutcome.Decrypted:
                    decrypted++;
                    _cooldowns.TryRemove(file, out _);
                    MarkSelfDecrypted(file);
                    break;
                case IpgDecryptOutcome.AlreadyDecrypted:
                    already++;
                    _cooldowns.TryRemove(file, out _);
                    break;
                case IpgDecryptOutcome.NoPermission:
                    noPerm++;
                    if (failedRecords.Count < 500)
                        failedRecords.Add(new IpgFailedFileRecord(file, "无解密权限", result.Detail, DateTime.UtcNow));
                    RecordCooldown(file);
                    break;
                case IpgDecryptOutcome.Unconfirmed:
                    unconfirmed++;
                    if (failedRecords.Count < 500)
                        failedRecords.Add(new IpgFailedFileRecord(file, "待确认", result.Detail, DateTime.UtcNow));
                    if (remainingPending.Count < 2000) remainingPending.Add(file);
                    RecordCooldown(file);
                    break;
                case IpgDecryptOutcome.IpgNotInstalled:
                    ipgMissingCount++;
                    if (clientPresent && failedRecords.Count < 500)
                        failedRecords.Add(new IpgFailedFileRecord(file, "菜单未响应", result.Detail, DateTime.UtcNow));
                    if (clientPresent && remainingPending.Count < 2000) remainingPending.Add(file);
                    if (!clientPresent && decrypted == 0 && already == 0 && noPerm == 0 && ipgMissingCount >= 3)
                        ipgMissing = true;
                    break;
                case IpgDecryptOutcome.Missing:
                    if (enumeratedSet.Contains(file))
                        missingCount++;
                    break;
                case IpgDecryptOutcome.Failed:
                    failed++;
                    if (failedRecords.Count < 500)
                        failedRecords.Add(new IpgFailedFileRecord(file, "解密失败", result.Detail, DateTime.UtcNow));
                    if (remainingPending.Count < 2000) remainingPending.Add(file);
                    RecordCooldown(file);
                    break;
            }
            if (ipgMissing) break;

            var now = Environment.TickCount64;
            if (now - lastProgressTick >= 350)
            {
                lastProgressTick = now;
                var modeLabel = enumResult.IncrementalApplied ? "增量处理中" : "处理中";
                var progressText = $"{modeLabel} ({checkedCount}/{files.Length})";
                TargetStatusUpdated?.Invoke(new IpgTargetStatus(target.Id, progressText, 0, noPerm, false, false));
                if (!fromAutoMonitor)
                {
                    var label = Path.GetFileName(target.Path);
                    if (string.IsNullOrEmpty(label)) label = target.Path;
                    PublishStatus($"正在{modeLabel}「{label}」：{checkedCount}/{files.Length} 个文件（可随时点「停止扫描」）...", false);
                }
            }
        }

        if (!ipgMissing && !token.IsCancellationRequested && decrypted == 0 && already == 0 && noPerm == 0 && unconfirmed == 0 && failed == 0 && ipgMissingCount > 0)
            ipgMissing = true;

        var watermarkAdvanced = ShouldAdvanceWatermarkAfterProcess(
            token.IsCancellationRequested, ipgMissing, unconfirmed, failed, ipgMissingCount, skippedByCooldown, missingCount);
        if (watermarkAdvanced)
            _store.UpdateTargetWatermark(target.Id, scanStartedUtc);

        IpgSilentTrace.WriteScoped(silentScope.Clock, "Target",
            $"ProcessTarget end decrypted={decrypted} already={already} noPerm={noPerm} unconfirmed={unconfirmed} " +
            $"failed={failed} ipgMissingCount={ipgMissingCount} skippedCooldown={skippedByCooldown} missing={missingCount} watermarkAdvanced={watermarkAdvanced}");

        string statusText;
        if (token.IsCancellationRequested)
            statusText = decrypted > 0 ? $"已停止（已解密 {decrypted}）" : $"已停止（已查 {checkedCount}/{files.Length}）";
        else if (ipgMissing) statusText = clientPresent ? "IP-Guard 菜单不可用" : "未检测到 IP-Guard";
        else
        {
            var baselineTag = $"上次扫描时间：{(watermarkAdvanced ? scanStartedUtc : (target.LastScannedUtc ?? scanStartedUtc)).ToLocalTime():HH:mm}";
            var parts = new List<string>();
            if (decrypted > 0) parts.Add(enumResult.IncrementalApplied ? $"增量已解密 {decrypted}" : $"已解密 {decrypted}");
            if (noPerm > 0) parts.Add($"无权限 {noPerm}");
            if (unconfirmed > 0) parts.Add($"待确认 {unconfirmed}");
            if (failed > 0) parts.Add($"失败 {failed}");
            if (ipgMissingCount > 0) parts.Add($"菜单未响应 {ipgMissingCount}");
            if (parts.Count > 0)
            {
                parts.Add(baselineTag);
                statusText = string.Join("，", parts);
            }
            else if (enumResult.IncrementalApplied)
            {
                statusText = $"新增 {files.Length} 个未加密（跳过 {enumResult.SkippedHistoricalCount} 历史，{baselineTag}）";
            }
            else
            {
                statusText = $"共 {files.Length} 个文件未加密（{baselineTag}）";
            }
        }

        if (!token.IsCancellationRequested || failedRecords.Count > 0)
            _targetFailedFiles[target.Id] = failedRecords.ToArray();
        if (!token.IsCancellationRequested)
            _targetPendingFiles[target.Id] = remainingPending.ToArray();

        var status = new IpgTargetStatus(target.Id, statusText, 0, noPerm, false, ipgMissing, failedRecords.Count);
        return (status, files.Length, enumResult.SkippedHistoricalCount, decrypted, already, noPerm, unconfirmed, failed, ipgMissing);
    }

    private async Task<bool> CheckTargetExistsAsync(IpgTargetEntry target, CancellationToken token)
    {
        if (_worker.CanUseDesktopWorker)
        {
            var reply = await _worker.SendAsync(new IpgWorkerRequest("exists", target.Path, target.IsDirectory), TimeSpan.FromSeconds(15), token);
            if (reply is { Ok: true, Exists: { } exists }) return exists;
        }
        return target.IsDirectory ? Directory.Exists(target.Path) : File.Exists(target.Path);
    }

    private async Task<IpgFileEnumerationResult> EnumerateTargetFilesAsync(IpgTargetEntry target, bool includeSub, DateTime? sinceUtc, CancellationToken token)
    {
        if (_worker.CanUseDesktopWorker)
        {
            var reply = await _worker.SendAsync(new IpgWorkerRequest("enumerate", target.Path, target.IsDirectory, includeSub, SinceUtc: sinceUtc), TimeSpan.FromSeconds(45), token);
            if (reply is { Ok: true, Files: { } files })
                return new IpgFileEnumerationResult(files, reply.SkippedHistoricalCount, sinceUtc.HasValue);
        }
        return await _sta.RunAsync(() => IpgShellDecryptor.EnumerateFilesDetailed(target, includeSub, sinceUtc, token), token);
    }

    private async Task<IpgFileInspection> InspectFileAsync(string filePath, CancellationToken token)
    {
        var (detail, _) = await InspectFileDetailedAsync(filePath, token);
        return detail.Inspection;
    }

    private async Task<(IpgDetailedInspection Detail, bool UsedWorker)> InspectFileDetailedAsync(string filePath, CancellationToken token)
    {
        if (_worker.CanUseDesktopWorker)
        {
            var reply = await _worker.SendAsync(new IpgWorkerRequest("inspect", filePath), TimeSpan.FromSeconds(20), token);
            if (reply is { Ok: true, Inspection: { } detail })
            {
                if (detail.Inspection.State is not (IpgFileState.IpgNotInstalled or IpgFileState.Error))
                    return (detail, true);
                // Worker reported no IPG menu or error; try in-process once as fallback before concluding.
                var fallback = await _sta.RunAsync(() => IpgShellDecryptor.InspectFileDetailed(filePath), token);
                if (fallback.Inspection.State is not (IpgFileState.IpgNotInstalled or IpgFileState.Error))
                    return (fallback, false);
                return (detail, true);
            }
        }
        var inProc = await _sta.RunAsync(() => IpgShellDecryptor.InspectFileDetailed(filePath), token);
        return (inProc, false);
    }

    private async Task<(IpgFileSnapshot Snapshot, IpgOverlayCheckResult Overlay)> CaptureSnapshotAndOverlayAsync(
        string filePath, bool preferWorker, CancellationToken token)
    {
        if (preferWorker && _worker.CanUseDesktopWorker)
        {
            var reply = await _worker.SendAsync(new IpgWorkerRequest("snapshot", filePath), TimeSpan.FromSeconds(10), token);
            if (reply is { Ok: true, Snapshot: { } snap })
                return (snap, reply.OverlayState ?? IpgOverlayCheckResult.Unavailable);
        }
        return await _sta.RunAsync(() => (
            IpgExplorerShellProxy.CaptureFileSnapshot(filePath),
            IpgExplorerShellProxy.CheckOcularOverlay(filePath)), token);
    }

    private async Task<IpgFileDecryptResult> DecryptFileAsync(string filePath, bool silent, IpgSilentDecryptScope silentScope, CancellationToken token)
    {
        var (detail, usedWorker) = await InspectFileDetailedAsync(filePath, token);
        var inspection = detail.Inspection;
        IpgSilentTrace.WriteScoped(silentScope.Clock, "Decrypt",
            $"Path={(usedWorker ? "Worker" : "InProc")} src={detail.Source} ext={IpgSilentTrace.SafeExtension(filePath)} inspect={inspection.State} silent={silent}");

        if (inspection.State is not (IpgFileState.EncryptedCanDecrypt or IpgFileState.ExplorerProxyReady))
        {
            return inspection.State switch
            {
                IpgFileState.NotEncrypted => new IpgFileDecryptResult(filePath, IpgDecryptOutcome.AlreadyDecrypted, "无需解密（未加密）"),
                IpgFileState.EncryptedNoPermission => new IpgFileDecryptResult(filePath, IpgDecryptOutcome.NoPermission, "已加密但本机无解密授权"),
                IpgFileState.IpgNotInstalled => new IpgFileDecryptResult(filePath, IpgDecryptOutcome.IpgNotInstalled, "未检测到 IP-Guard 文档加密系统"),
                IpgFileState.Missing => new IpgFileDecryptResult(filePath, IpgDecryptOutcome.Missing, "文件不存在"),
                _ => new IpgFileDecryptResult(filePath, IpgDecryptOutcome.Failed, inspection.Detail)
            };
        }

        var preferExplorerProxy = string.Equals(detail.Source, "explorer", StringComparison.Ordinal);
        var (beforeSnap, beforeOverlay) = await CaptureSnapshotAndOverlayAsync(filePath, usedWorker, token);
        var wasOverlayLocked = beforeOverlay == IpgOverlayCheckResult.Locked;

        // Arm High-integrity popup observation BEFORE invoking IP-Guard.
        silentScope.EnsureActivated();
        var dismissedBefore = silentScope.DismissedCount;
        var terminalBefore = silentScope.TerminalSequence;

        if (usedWorker && _worker.CanUseDesktopWorker)
        {
            IpgSilentTrace.WriteScoped(silentScope.Clock, "Decrypt",
                $"Sending decrypt RPC to DesktopWorker preferExplorer={preferExplorerProxy} overlay={beforeOverlay}");
            var reply = await _worker.SendAsync(
                new IpgWorkerRequest("decrypt", filePath, Silent: silent, PreferExplorerProxy: preferExplorerProxy),
                TimeSpan.FromSeconds(40), token);
            IpgSilentTrace.WriteScoped(silentScope.Clock, "Decrypt",
                $"DesktopWorker reply ok={reply?.Ok} outcome={reply?.DecryptResult?.Outcome} detail='{IpgSilentTrace.Truncate(reply?.DecryptResult?.Detail, 50)}' err='{IpgSilentTrace.Truncate(reply?.Error, 50)}'");

            if (reply is { Ok: true, DecryptResult: { } res })
            {
                if (res.Outcome == IpgDecryptOutcome.Decrypted)
                {
                    silentScope.WaitForPopupAfterDecrypt(dismissedBefore + 1, 900, token);
                    return res;
                }
                if (res.Outcome == IpgDecryptOutcome.IpgNotInstalled && !preferExplorerProxy)
                {
                    var expReply = await _worker.SendAsync(
                        new IpgWorkerRequest("decrypt", filePath, Silent: silent, PreferExplorerProxy: true),
                        TimeSpan.FromSeconds(40), token);
                    if (expReply is { Ok: true, DecryptResult: { } expRes })
                    {
                        res = expRes;
                        preferExplorerProxy = true;
                        if (res.Outcome == IpgDecryptOutcome.Decrypted)
                        {
                            silentScope.WaitForPopupAfterDecrypt(dismissedBefore + 1, 900, token);
                            return res;
                        }
                    }
                }
                return await ConfirmUnconfirmedAsync(filePath, res, silentScope, terminalBefore,
                    beforeSnap, wasOverlayLocked, usedWorker: true, usedExplorerProxy: preferExplorerProxy, silent: silent, token: token);
            }

            // Worker RPC failed or timed out; re-check if decryption actually completed before falling back.
            var postErrorInspect = await InspectFileAsync(filePath, token);
            if (postErrorInspect.State == IpgFileState.NotEncrypted)
            {
                silentScope.WaitForPopupAfterDecrypt(dismissedBefore + 1, 900, token);
                return new IpgFileDecryptResult(filePath, IpgDecryptOutcome.Decrypted, "已解密（重连后确认）");
            }
        }

        IpgSilentTrace.WriteScoped(silentScope.Clock, "Decrypt",
            $"InProcessPath ext={IpgSilentTrace.SafeExtension(filePath)} preferExplorer={preferExplorerProxy} silent={silent}");
        var terminalBeforeFallback = silentScope.TerminalSequence;
        var inProcRes = await _sta.RunAsync(() => IpgShellDecryptor.DecryptFile(
            filePath, silent, silentScope, token, enablePopupObserver: true, preferExplorerProxy: preferExplorerProxy), token);
        IpgSilentTrace.WriteScoped(silentScope.Clock, "Decrypt",
            $"InProcessPath outcome={inProcRes.Outcome} detail='{IpgSilentTrace.Truncate(inProcRes.Detail, 50)}'");
        return await ConfirmUnconfirmedAsync(filePath, inProcRes, silentScope, terminalBeforeFallback,
            beforeSnap, wasOverlayLocked, usedWorker: false, usedExplorerProxy: preferExplorerProxy, silent: silent, token: token);
    }

    internal static IpgFileDecryptResult? MapTerminalDialog(string filePath, IpgTerminalDialog? dialog) => dialog?.Kind switch
    {
        IpgTerminalDialogKind.NoValidFile => new IpgFileDecryptResult(filePath, IpgDecryptOutcome.AlreadyDecrypted,
            "IP-Guard 提示“没有合法的文件”，按未加密文件处理"),
        IpgTerminalDialogKind.Failure => new IpgFileDecryptResult(filePath, IpgDecryptOutcome.Failed,
            "IP-Guard 解密失败：" + (string.IsNullOrWhiteSpace(dialog.Text) ? dialog.Title : dialog.Text)),
        _ => null
    };

    private async Task<IpgFileDecryptResult> ConfirmUnconfirmedAsync(string filePath, IpgFileDecryptResult result,
        IpgSilentDecryptScope silentScope, long terminalBefore, IpgFileSnapshot beforeSnap, bool wasOverlayLocked,
        bool usedWorker, bool usedExplorerProxy, bool silent, CancellationToken token)
    {
        if (result.Outcome != IpgDecryptOutcome.Unconfirmed) return result;

        var startedAt = Environment.TickCount64;
        var timeoutAt = startedAt + 30000;
        var retriedViaExplorer = usedExplorerProxy;
        IpgTerminalDialog? observed = null;
        while (!token.IsCancellationRequested)
        {
            if (silentScope.GetTerminalDialogAfter(terminalBefore) is { } terminal)
            {
                observed = terminal;
                if (MapTerminalDialog(filePath, terminal) is { } terminalResult)
                {
                    IpgSilentTrace.WriteScoped(silentScope.Clock, "Decrypt",
                        $"TerminalResult seq={terminal.Sequence} outcome={terminalResult.Outcome} detail='{IpgSilentTrace.Truncate(terminalResult.Detail, 120)}'");
                    return terminalResult;
                }
            }

            var (checkDetail, _) = await InspectFileDetailedAsync(filePath, token);
            var inspection = checkDetail.Inspection;
            if (inspection.State == IpgFileState.NotEncrypted)
                return new IpgFileDecryptResult(filePath, IpgDecryptOutcome.Decrypted, "已解密（延迟状态确认）");
            if (inspection.State == IpgFileState.EncryptedNoPermission)
                return new IpgFileDecryptResult(filePath, IpgDecryptOutcome.NoPermission, "本机无解密授权");

            var (afterSnap, afterOverlay) = await CaptureSnapshotAndOverlayAsync(filePath, usedWorker, token);
            var snapshotChanged = IpgExplorerShellProxy.SnapshotChanged(beforeSnap, afterSnap);
            var overlayCleared = wasOverlayLocked && afterOverlay == IpgOverlayCheckResult.NotLocked;

            if ((overlayCleared && (inspection.State == IpgFileState.ExplorerProxyReady || snapshotChanged)) ||
                (observed?.Kind == IpgTerminalDialogKind.Success && (snapshotChanged || overlayCleared || inspection.State == IpgFileState.ExplorerProxyReady)))
            {
                return new IpgFileDecryptResult(filePath, IpgDecryptOutcome.Decrypted, "已解密（延迟状态确认）");
            }

            // If initial COM invocation produced no dialog and no file change after ~3.2s total
            // (2.2s in DecryptFile + 1.0s here, with no active IP-Guard progress/modal dialog),
            // retry once via Explorer shell proxy in case sdcontext64.dll ignored out-of-Explorer invocation.
            if (!retriedViaExplorer && observed is null && !snapshotChanged &&
                !silentScope.HasVisibleIpgDialog() && Environment.TickCount64 - startedAt >= 1000)
            {
                retriedViaExplorer = true;
                IpgSilentTrace.WriteScoped(silentScope.Clock, "Decrypt",
                    "Unconfirmed with no observed dialog/change -> retrying once via Explorer proxy");
                var dismissedBefore = silentScope.DismissedCount;
                IpgFileDecryptResult? retryRes = null;
                if (usedWorker && _worker.CanUseDesktopWorker)
                {
                    var reply = await _worker.SendAsync(
                        new IpgWorkerRequest("decrypt", filePath, Silent: silent, PreferExplorerProxy: true),
                        TimeSpan.FromSeconds(30), token);
                    if (reply is { Ok: true }) retryRes = reply.DecryptResult;
                }
                else
                {
                    retryRes = await _sta.RunAsync(() => IpgShellDecryptor.DecryptFile(
                        filePath, silent, silentScope, token, enablePopupObserver: true, preferExplorerProxy: true), token);
                }

                if (retryRes is { Outcome: IpgDecryptOutcome.Decrypted })
                {
                    silentScope.WaitForPopupAfterDecrypt(dismissedBefore + 1, 900, token);
                    return retryRes;
                }
                if (retryRes is { Outcome: IpgDecryptOutcome.AlreadyDecrypted or IpgDecryptOutcome.NoPermission or IpgDecryptOutcome.Failed })
                    return retryRes;
            }

            if (Environment.TickCount64 >= timeoutAt) break;
            await Task.Delay(300, token);
        }

        var detail = observed?.Kind == IpgTerminalDialogKind.Success
            ? "IP-Guard 已提示解密完成，但文件状态在 30 秒内仍未刷新"
            : result.Detail;
        return new IpgFileDecryptResult(filePath, IpgDecryptOutcome.Unconfirmed, detail);
    }

    private static string IpgUnavailableStatusMessage() =>
        IpgShellDecryptor.IsIpgClientPresent()
            ? "已检测到 IP-Guard 客户端，但右键菜单未返回加解密项；可在托盘点击「导出 IPG 诊断报告」排查。"
            : "未检测到 IP-Guard 文档加密系统，请确认本机已安装 IP-Guard 客户端。";

    private void RebuildWatchers()
    {
        lock (_watchLock)
        {
            foreach (var watcher in _watchers)
            {
                try { watcher.EnableRaisingEvents = false; watcher.Dispose(); }
                catch (Exception) { }
            }
            _watchers.Clear();

            if (_disposed || _paused || !_store.Current.FeatureUnlocked || !_store.Current.AutoDecryptEnabled) return;

            var includeSub = _store.Current.IncludeSubdirectories;
            foreach (var target in _store.Current.Targets)
            {
                try
                {
                    if (target.IsDirectory)
                    {
                        if (!Directory.Exists(target.Path)) continue;
                        var watcher = new FileSystemWatcher(target.Path)
                        {
                            IncludeSubdirectories = includeSub,
                            InternalBufferSize = 65536,
                            NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.CreationTime | NotifyFilters.Size
                        };
                        HookWatcher(watcher, target);
                        watcher.EnableRaisingEvents = true;
                        _watchers.Add(watcher);
                    }
                    else
                    {
                        var dir = Path.GetDirectoryName(target.Path);
                        var fileName = Path.GetFileName(target.Path);
                        if (string.IsNullOrEmpty(dir) || string.IsNullOrEmpty(fileName) || !Directory.Exists(dir)) continue;
                        var watcher = new FileSystemWatcher(dir, fileName)
                        {
                            IncludeSubdirectories = false,
                            InternalBufferSize = 16384,
                            NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.CreationTime | NotifyFilters.Size
                        };
                        HookWatcher(watcher, target);
                        watcher.EnableRaisingEvents = true;
                        _watchers.Add(watcher);
                    }
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { }
            }
        }
    }

    private void HookWatcher(FileSystemWatcher watcher, IpgTargetEntry target)
    {
        watcher.Created += (_, e) => EnqueueAutoFile(e.FullPath);
        watcher.Changed += (_, e) => EnqueueAutoFile(e.FullPath);
        watcher.Renamed += (_, e) => EnqueueAutoFile(e.FullPath);
        watcher.Error += (_, e) => OnWatcherError(target, e.GetException());
    }

    private void OnWatcherError(IpgTargetEntry target, Exception? error)
    {
        if (_disposed || _paused || !_store.Current.AutoDecryptEnabled) return;
        IpgSilentTrace.Write($"[Watcher] Buffer/monitor error on target ({error?.GetType().Name ?? "Unknown"}): rebuilding watchers and running incremental recovery scan");
        RebuildWatchers();
        _ = DecryptTargetsAsync([target], fromAutoMonitor: true);
    }

    private void EnqueueAutoFile(string fullPath)
    {
        if (_disposed || _paused || !_store.Current.AutoDecryptEnabled) return;
        if (string.IsNullOrWhiteSpace(fullPath) ||
            IpgShellDecryptor.IsTemporaryOfficeLockFile(fullPath) ||
            IpgShellDecryptor.IsSkippedPath(fullPath))
            return;
        if (IsRecentlySelfDecrypted(fullPath)) return;

        // When a subfolder is moved or pasted into a watched directory, Windows reports the directory itself;
        // enqueue files inside it so moved encrypted trees are not missed.
        if (Directory.Exists(fullPath))
        {
            if (!_store.Current.IncludeSubdirectories) return;
            try
            {
                var dirTarget = new IpgTargetEntry { Path = fullPath, IsDirectory = true };
                var nested = IpgShellDecryptor.EnumerateFiles(dirTarget, includeSubdirectories: true);
                foreach (var child in nested.Take(500))
                {
                    if (!IsRecentlySelfDecrypted(child))
                        _pendingFiles[child] = DateTime.UtcNow;
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
        else
        {
            _pendingFiles[fullPath] = DateTime.UtcNow;
        }

        try { _debounceTimer.Change(DebounceDelay, Timeout.InfiniteTimeSpan); }
        catch (ObjectDisposedException) { }
    }

    private void MarkSelfDecrypted(string filePath)
    {
        var now = Environment.TickCount64;
        _selfDecryptedSuppressUntil[filePath] = now + 3500;
        if (_selfDecryptedSuppressUntil.Count > 256)
        {
            foreach (var pair in _selfDecryptedSuppressUntil.ToArray())
                if (pair.Value <= now) _selfDecryptedSuppressUntil.TryRemove(pair.Key, out _);
        }
    }

    private bool IsRecentlySelfDecrypted(string filePath)
    {
        if (!_selfDecryptedSuppressUntil.TryGetValue(filePath, out var until)) return false;
        if (Environment.TickCount64 <= until) return true;
        _selfDecryptedSuppressUntil.TryRemove(filePath, out _);
        return false;
    }

    private static bool IsFileWriteLocked(string filePath)
    {
        try
        {
            if (!File.Exists(filePath)) return false;
            using var stream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.Read);
            return false;
        }
        catch (IOException)
        {
            return true;
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }
    }

    private async Task DrainPendingAutoFilesAsync()
    {
        if (_disposed || _paused || !_store.Current.AutoDecryptEnabled) return;
        if (Interlocked.Exchange(ref _autoDrainRunning, 1) != 0) return;

        var gateHeld = false;
        try
        {
            // Never race with an active manual scan/decrypt operation or open two concurrent silent scopes.
            if (!_operationGate.Wait(0))
            {
                if (!_pendingFiles.IsEmpty && !_disposed)
                    try { _debounceTimer.Change(DebounceDelay, Timeout.InfiniteTimeSpan); } catch (ObjectDisposedException) { }
                return;
            }
            gateHeld = true;

            var ready = new List<string>();
            var cutoff = DateTime.UtcNow - TimeSpan.FromMilliseconds(500);
            foreach (var pair in _pendingFiles.ToArray())
            {
                if (pair.Value <= cutoff && _pendingFiles.TryRemove(pair.Key, out _))
                    ready.Add(pair.Key);
            }

            if (ready.Count == 0)
            {
                if (!_pendingFiles.IsEmpty)
                    try { _debounceTimer.Change(DebounceDelay, Timeout.InfiniteTimeSpan); } catch (ObjectDisposedException) { }
                return;
            }

            var decrypted = 0;
            var ipgMissing = false;
            var deferredLocked = false;
            var silent = _store.Current.SilentDecrypt;
            var affectedTargetIds = new HashSet<Guid>();
            var decryptedTargetIds = new HashSet<Guid>();
            var targets = _store.Current.Targets.ToArray();

            IpgSilentTrace.Write($"=== AutoMonitor drain start (version={Branding.FileVersion}, elevated={Diagnostics.IsElevated()}, ready={ready.Count}, silent={silent}, useWorker={_worker.CanUseDesktopWorker}) ===");
            using var silentScope = new IpgSilentDecryptScope(silent);
            foreach (var file in ready)
            {
                if (_stopping.IsCancellationRequested || _paused || !_store.Current.AutoDecryptEnabled) break;
                if (ShouldSkipCooldown(file)) continue;

                // If a newly created/saved file is still being written by another application (download/copy/Office save),
                // defer briefly instead of failing and triggering the 60s cooldown.
                if (IsFileWriteLocked(file))
                {
                    var retries = _pendingFileRetries.AddOrUpdate(file, 1, (_, c) => c + 1);
                    if (retries <= 10)
                    {
                        _pendingFiles[file] = DateTime.UtcNow.AddMilliseconds(1500);
                        deferredLocked = true;
                        continue;
                    }
                }
                _pendingFileRetries.TryRemove(file, out _);

                var result = await DecryptFileAsync(file, silent, silentScope, _stopping.Token);
                if (result.Outcome is IpgDecryptOutcome.Decrypted or IpgDecryptOutcome.AlreadyDecrypted)
                {
                    if (result.Outcome == IpgDecryptOutcome.Decrypted)
                    {
                        decrypted++;
                        MarkSelfDecrypted(file);
                    }
                    _cooldowns.TryRemove(file, out _);
                    foreach (var target in targets)
                    {
                        if (!TargetOwnsFile(target, file)) continue;
                        affectedTargetIds.Add(target.Id);
                        if (result.Outcome == IpgDecryptOutcome.Decrypted) decryptedTargetIds.Add(target.Id);
                        RemoveFailedFile(target.Id, file);
                    }
                }
                else if (result.Outcome is IpgDecryptOutcome.NoPermission or IpgDecryptOutcome.Unconfirmed or IpgDecryptOutcome.Failed)
                {
                    RecordCooldown(file);
                    var category = result.Outcome switch
                    {
                        IpgDecryptOutcome.NoPermission => "无解密权限",
                        IpgDecryptOutcome.Unconfirmed => "待确认",
                        _ => "解密失败"
                    };
                    var record = new IpgFailedFileRecord(file, category, result.Detail, DateTime.UtcNow);
                    foreach (var target in targets)
                    {
                        if (!TargetOwnsFile(target, file)) continue;
                        var count = UpsertFailedFile(target.Id, record);
                        var updatedStatus = new IpgTargetStatus(target.Id, $"后台异常 {count} 个（右键可查看）", 0, 0, false, false, count);
                        _targetStatuses[target.Id] = updatedStatus;
                        TargetStatusUpdated?.Invoke(updatedStatus);
                    }
                }
                else if (result.Outcome == IpgDecryptOutcome.IpgNotInstalled)
                {
                    if (IpgShellDecryptor.IsIpgClientPresent())
                    {
                        var record = new IpgFailedFileRecord(file, "菜单未响应", result.Detail, DateTime.UtcNow);
                        foreach (var target in targets)
                        {
                            if (!TargetOwnsFile(target, file)) continue;
                            var count = UpsertFailedFile(target.Id, record);
                            var updatedStatus = new IpgTargetStatus(target.Id, $"后台异常 {count} 个（右键可查看）", 0, 0, false, false, count);
                            _targetStatuses[target.Id] = updatedStatus;
                            TargetStatusUpdated?.Invoke(updatedStatus);
                        }
                    }
                    else
                    {
                        ipgMissing = true;
                        break;
                    }
                }
            }

            if (ipgMissing)
            {
                PublishStatus("后台监控：" + IpgUnavailableStatusMessage(), false);
            }
            else if (affectedTargetIds.Count > 0)
            {
                if (decrypted > 0) PublishStatus($"后台监控已自动解密 {decrypted} 个新增/更新文件。", !silent);
                foreach (var target in targets.Where(t => affectedTargetIds.Contains(t.Id)))
                {
                    // Never advance directory-wide LastScannedUtc from partial FileSystemWatcher batches;
                    // doing so would hide older unprocessed or buffer-dropped encrypted files from incremental scans.
                    var wasDecrypted = decryptedTargetIds.Contains(target.Id);
                    var remaining = GetFailedFiles(target.Id).Count;
                    var text = remaining > 0
                        ? $"后台异常 {remaining} 个（右键可查看）"
                        : wasDecrypted
                            ? (target.LastScannedUtc is { } last
                                ? $"后台已自动解密（上次扫描时间：{last.ToLocalTime():HH:mm}）"
                                : "后台已自动解密")
                            : "后台检查完成（无需解密）";
                    var updatedStatus = new IpgTargetStatus(target.Id, text, 0, 0, false, false, remaining);
                    _targetStatuses[target.Id] = updatedStatus;
                    TargetStatusUpdated?.Invoke(updatedStatus);
                }
            }

            if (!_pendingFiles.IsEmpty && !_disposed)
            {
                var nextDelay = deferredLocked ? TimeSpan.FromMilliseconds(2000) : DebounceDelay;
                try { _debounceTimer.Change(nextDelay, Timeout.InfiniteTimeSpan); } catch (ObjectDisposedException) { }
            }
        }
        catch (OperationCanceledException) { }
        finally
        {
            if (gateHeld)
            {
                try { _operationGate.Release(); } catch (ObjectDisposedException) { }
            }
            Interlocked.Exchange(ref _autoDrainRunning, 0);
        }
    }

    private int UpsertFailedFile(Guid targetId, IpgFailedFileRecord record)
    {
        var updated = _targetFailedFiles.AddOrUpdate(targetId,
            _ => [record],
            (_, existing) =>
            {
                var list = existing.Where(x => !string.Equals(x.Path, record.Path, StringComparison.OrdinalIgnoreCase)).ToList();
                if (list.Count >= 500) list.RemoveAt(0);
                list.Add(record);
                return list.ToArray();
            });
        return updated.Length;
    }

    private void RemoveFailedFile(Guid targetId, string filePath)
    {
        if (!_targetFailedFiles.TryGetValue(targetId, out var existing) || existing.Length == 0) return;
        var filtered = existing.Where(x => !string.Equals(x.Path, filePath, StringComparison.OrdinalIgnoreCase)).ToArray();
        _targetFailedFiles[targetId] = filtered;
    }

    private static bool TargetOwnsFile(IpgTargetEntry target, string filePath)
    {
        if (!target.IsDirectory)
            return string.Equals(target.Path, filePath, StringComparison.OrdinalIgnoreCase);
        var prefix = target.Path.EndsWith(Path.DirectorySeparatorChar) ? target.Path : target.Path + Path.DirectorySeparatorChar;
        return filePath.StartsWith(prefix, StringComparison.OrdinalIgnoreCase);
    }

    private bool ShouldSkipCooldown(string filePath)
    {
        if (!_cooldowns.TryGetValue(filePath, out var entry)) return false;
        var elapsed = DateTime.UtcNow - entry.AttemptUtc;
        if (elapsed > CooldownWindow) return false;
        if (entry.LastWriteUtc.Year <= 1601)
            return elapsed < TimeSpan.FromSeconds(15);
        try
        {
            if (!File.Exists(filePath)) return elapsed < TimeSpan.FromSeconds(15);
            return File.GetLastWriteTimeUtc(filePath) == entry.LastWriteUtc;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return elapsed < TimeSpan.FromSeconds(15);
        }
    }

    private void RecordCooldown(string filePath)
    {
        try
        {
            var lastWrite = File.Exists(filePath) ? File.GetLastWriteTimeUtc(filePath) : DateTime.MinValue;
            _cooldowns[filePath] = (DateTime.UtcNow, lastWrite);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            _cooldowns[filePath] = (DateTime.UtcNow, DateTime.MinValue);
        }
    }

    private static string FormatSummary(int totalFiles, int skippedHistorical, int decrypted, int already, int noPerm, int unconfirmed, int failed, bool ipgMissing, bool fromAuto)
    {
        if (ipgMissing)
            return IpgUnavailableStatusMessage();
        if (totalFiles == 0 && skippedHistorical > 0)
            return $"增量扫描完成：无新增或修改的文件（已跳过 {skippedHistorical} 个历史文件）。";
        if (totalFiles == 0)
            return "所选路径下未找到可处理的文件。";

        var prefix = fromAuto ? "后台监控增量扫描完成：" : (skippedHistorical > 0 ? "增量解密完成：" : "解密完成：");
        var parts = new List<string>();
        if (decrypted > 0) parts.Add($"成功解密 {decrypted} 个");
        if (already > 0) parts.Add($"未加密 {already} 个");
        if (noPerm > 0) parts.Add($"无解密权限 {noPerm} 个");
        if (unconfirmed > 0) parts.Add($"待确认 {unconfirmed} 个");
        if (failed > 0) parts.Add($"失败 {failed} 个");
        if (skippedHistorical > 0) parts.Add($"已跳过历史文件 {skippedHistorical} 个");
        return prefix + (parts.Count > 0 ? string.Join("，", parts) + "。" : $"已检查 {totalFiles} 个文件。");
    }

    private void UpdateIdleStatus()
    {
        var count = _store.Current.Targets.Count;
        string text;
        if (count == 0)
            text = "请添加需要解密的文件夹路径，支持拖入文件夹或点击「添加文件夹」。";
        else if (!_store.Current.AutoDecryptEnabled)
            text = $"已保存 {count} 个文件夹。点击「全部解密」或勾选「后台自动监控并解密」。";
        else if (_paused)
            text = $"IPG 后台自动监控已暂停（共 {count} 个文件夹）。";
        else
            text = $"后台自动监控已开启，正在监听 {count} 个文件夹。";
        PublishStatus(text, false);
    }

    private void PublishStatus(string text, bool notifyBalloon)
    {
        Status = text;
        StatusChanged?.Invoke(text, notifyBalloon);
    }

    private async Task<OperationScope> BeginOperationScopeAsync()
    {
        await _operationGate.WaitAsync(_stopping.Token);
        var cts = CancellationTokenSource.CreateLinkedTokenSource(_stopping.Token);
        lock (_opLock)
        {
            _operationCts = cts;
        }
        if (Interlocked.Increment(ref _activeOperations) == 1) BusyChanged?.Invoke(true);
        return new OperationScope(this, cts);
    }

    private void EndOperationScope(CancellationTokenSource cts)
    {
        lock (_opLock)
        {
            if (ReferenceEquals(_operationCts, cts)) _operationCts = null;
        }
        cts.Dispose();
        if (Interlocked.Decrement(ref _activeOperations) == 0) BusyChanged?.Invoke(false);
        try { _operationGate.Release(); } catch (ObjectDisposedException) { }
    }

    private sealed class OperationScope(IpgDecryptMonitor owner, CancellationTokenSource cts) : IDisposable
    {
        public CancellationToken Token => cts.Token;
        public void Dispose() => owner.EndOperationScope(cts);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _stopping.Cancel();
        _debounceTimer.Dispose();
        RebuildWatchers();
        _worker.Dispose();
        _sta.Dispose();
        _operationGate.Dispose();
        _stopping.Dispose();
    }
}
