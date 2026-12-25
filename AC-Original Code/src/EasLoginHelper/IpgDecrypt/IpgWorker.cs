// SPDX-License-Identifier: MPL-2.0
using System.Buffers.Binary;
using System.ComponentModel;
using System.Diagnostics;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text.Json;

namespace EasLoginHelper;

internal sealed record IpgWorkerRequest(
    string Kind,
    string? Path = null,
    bool IsDirectory = false,
    bool IncludeSubdirectories = true,
    bool Silent = false,
    DateTime? SinceUtc = null,
    bool PreferExplorerProxy = false,
    string? CursorId = null,
    int BatchSize = 24);

internal sealed record IpgWorkerReply(
    bool Ok,
    string? Error = null,
    bool? Exists = null,
    string[]? Files = null,
    int SkippedHistoricalCount = 0,
    IpgDetailedInspection? Inspection = null,
    IpgFileDecryptResult? DecryptResult = null,
    string? UserName = null,
    bool? Elevated = null,
    bool? HandlerRegistered = null,
    bool? SdHelperRunning = null,
    string[]? LoadedIpgModules = null,
    IpgFileSnapshot? Snapshot = null,
    IpgOverlayCheckResult? OverlayState = null,
    string[]? OverlayClsids = null,
    bool HasMore = false,
    string? CursorId = null);

/// <summary>
/// Runs in the interactive desktop user's unelevated (Medium integrity) session via ExplorerDesktopLaunch,
/// matching explorer.exe's exact token so IP-Guard's TSafeDocContext (sdcontext64.dll) IPC and user-mapped
/// network drives (e.g. N:\) work identically to manual right-clicking in Explorer.
/// </summary>
internal static class IpgWorker
{
    internal const string Argument = "--ipg-worker";
    internal const string PipePrefix = "EasLoginHelper.Ipg.";

    internal static async Task<int> RunAsync(string token, string processId, string ownerId)
    {
        if (Diagnostics.IsElevated() || !Guid.TryParseExact(token, "N", out _) || !uint.TryParse(processId, out var parentId))
            return 1;
        try
        {
            using var current = WindowsIdentity.GetCurrent();
            var owner = new SecurityIdentifier(ownerId);
            if (current.User is not { } user || !WebsiteProcessIdentity.InCurrentSession(parentId))
                return 1;

            var security = new PipeSecurity();
            security.SetAccessRuleProtection(true, false);
            security.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.NetworkSid, null),
                PipeAccessRights.FullControl, AccessControlType.Deny));
            security.AddAccessRule(new PipeAccessRule(user, PipeAccessRights.FullControl, AccessControlType.Allow));
            if (owner != user)
                security.AddAccessRule(new PipeAccessRule(owner, PipeAccessRights.ReadWrite | PipeAccessRights.Synchronize,
                    AccessControlType.Allow));

            using var pipe = NamedPipeServerStreamAcl.Create(PipePrefix + token, PipeDirection.InOut, 1,
                PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.FirstPipeInstance, 0, 0, security);
            using (var startup = new CancellationTokenSource(TimeSpan.FromSeconds(15)))
            {
                await pipe.WaitForConnectionAsync(startup.Token).ConfigureAwait(false);
            }
            if (!WebsiteProcessIdentity.GetNamedPipeClientProcessId(pipe.SafePipeHandle, out var actualClient) ||
                parentId != actualClient)
                return 1;

            using var sta = new IpgStaRunner();
            var enumSessions = new Dictionary<string, IpgFileEnumerationSession>(StringComparer.Ordinal);
            try
            {
                while (true)
                {
                    var command = await IpgPipe.ReadAsync<IpgWorkerRequest>(pipe, CancellationToken.None).ConfigureAwait(false);
                    var reply = await DispatchAsync(command, sta, enumSessions).ConfigureAwait(false);
                    await IpgPipe.WriteAsync(pipe, reply, CancellationToken.None).ConfigureAwait(false);
                }
            }
            finally
            {
                foreach (var session in enumSessions.Values) session.Dispose();
                enumSessions.Clear();
            }
        }
        catch (EndOfStreamException) { return 0; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or
            OperationCanceledException or JsonException or System.Security.SecurityException or Win32Exception)
        { return 1; }
    }

    private static async Task<IpgWorkerReply> DispatchAsync(IpgWorkerRequest request, IpgStaRunner sta,
        Dictionary<string, IpgFileEnumerationSession> enumSessions)
    {
        try
        {
            switch (request.Kind)
            {
                case "ping":
                    return new IpgWorkerReply(true,
                        UserName: WindowsIdentity.GetCurrent().Name,
                        Elevated: Diagnostics.IsElevated(),
                        HandlerRegistered: IpgShellDecryptor.IsSafeDocHandlerRegistered(),
                        SdHelperRunning: IpgShellDecryptor.IsSdHelperRunning(),
                        LoadedIpgModules: IpgDiagnostics.ListLoadedIpgModules(),
                        OverlayClsids: IpgExplorerShellProxy.ListOverlayHandlerClsids());

                case "explorer-inspect":
                    var explorerInspection = await sta.RunAsync(() =>
                        IpgExplorerShellProxy.InspectFileViaExplorer(request.Path ?? "")).ConfigureAwait(false);
                    return new IpgWorkerReply(true, Inspection: explorerInspection);

                case "snapshot":
                    var snapPath = request.Path ?? "";
                    var snapInfo = await sta.RunAsync(() => (
                        Snapshot: IpgExplorerShellProxy.CaptureFileSnapshot(snapPath),
                        Overlay: IpgExplorerShellProxy.CheckOcularOverlay(snapPath))).ConfigureAwait(false);
                    return new IpgWorkerReply(true, Snapshot: snapInfo.Snapshot, OverlayState: snapInfo.Overlay);

                case "exists":
                    var targetPath = request.Path ?? "";
                    var exists = request.IsDirectory ? Directory.Exists(targetPath) : File.Exists(targetPath);
                    return new IpgWorkerReply(true, Exists: exists);

                case "enumerate":
                    var entry = new IpgTargetEntry { Path = request.Path ?? "", IsDirectory = request.IsDirectory };
                    var enumResult = await sta.RunAsync(() =>
                        IpgShellDecryptor.EnumerateFilesDetailed(entry, request.IncludeSubdirectories, request.SinceUtc)).ConfigureAwait(false);
                    return new IpgWorkerReply(true, Files: enumResult.Files, SkippedHistoricalCount: enumResult.SkippedHistoricalCount);

                case "enum-start":
                    // Cap open sessions to prevent leaked handles if a previous caller disconnected abnormally.
                    if (enumSessions.Count >= 8)
                    {
                        foreach (var stale in enumSessions.Values) stale.Dispose();
                        enumSessions.Clear();
                    }
                    var startEntry = new IpgTargetEntry { Path = request.Path ?? "", IsDirectory = request.IsDirectory };
                    var batchLimit = Math.Clamp(request.BatchSize, 1, 128);
                    var session = new IpgFileEnumerationSession(startEntry, request.IncludeSubdirectories, request.SinceUtc);
                    var firstBatch = await sta.RunAsync(() => session.ReadNextBatch(batchLimit)).ConfigureAwait(false);
                    string? cursorId = null;
                    if (firstBatch.HasMore)
                    {
                        cursorId = Guid.NewGuid().ToString("N");
                        enumSessions[cursorId] = session;
                    }
                    else
                    {
                        session.Dispose();
                    }
                    return new IpgWorkerReply(true, Files: firstBatch.Files,
                        SkippedHistoricalCount: firstBatch.SkippedHistoricalDelta,
                        HasMore: firstBatch.HasMore, CursorId: cursorId);

                case "enum-next":
                    if (string.IsNullOrEmpty(request.CursorId) || !enumSessions.TryGetValue(request.CursorId, out var activeSession))
                        return new IpgWorkerReply(false, "枚举游标不存在或已失效。");
                    var nextLimit = Math.Clamp(request.BatchSize, 1, 128);
                    var nextBatch = await sta.RunAsync(() => activeSession.ReadNextBatch(nextLimit)).ConfigureAwait(false);
                    if (!nextBatch.HasMore)
                    {
                        enumSessions.Remove(request.CursorId);
                        activeSession.Dispose();
                    }
                    return new IpgWorkerReply(true, Files: nextBatch.Files,
                        SkippedHistoricalCount: nextBatch.SkippedHistoricalDelta,
                        HasMore: nextBatch.HasMore, CursorId: nextBatch.HasMore ? request.CursorId : null);

                case "enum-close":
                    if (!string.IsNullOrEmpty(request.CursorId) && enumSessions.Remove(request.CursorId, out var closingSession))
                        closingSession.Dispose();
                    return new IpgWorkerReply(true);

                case "inspect":
                    var inspection = await sta.RunAsync(() =>
                        IpgShellDecryptor.InspectFileDetailed(request.Path ?? "")).ConfigureAwait(false);
                    return new IpgWorkerReply(true, Inspection: inspection);

                case "decrypt":
                    // Silent popup/audio suppression and terminal dialog observation live in the elevated parent
                    // process; never allocate an IpgPopupSuppressor inside the long-lived worker process.
                    var result = await sta.RunAsync(() =>
                        IpgShellDecryptor.DecryptFile(
                            request.Path ?? "",
                            request.Silent,
                            sharedSilentScope: null,
                            token: CancellationToken.None,
                            enablePopupObserver: false,
                            preferExplorerProxy: request.PreferExplorerProxy)).ConfigureAwait(false);
                    return new IpgWorkerReply(true, DecryptResult: result);

                default:
                    return new IpgWorkerReply(false, "未知的 IPG 工作进程命令。");
            }
        }
        catch (Exception e)
        {
            return new IpgWorkerReply(false, e.GetType().Name + ": " + e.Message);
        }
    }
}

internal sealed class IpgWorkerClient : IDisposable
{
    private readonly SemaphoreSlim _serial = new(1, 1);
    private readonly CancellationTokenSource _stopping = new();
    private NamedPipeClientStream? _pipe;
    private DateTime _retryAfterUtc = DateTime.MinValue;
    private bool _disposed;

    internal string? LastError { get; private set; }
    internal bool CanUseDesktopWorker => Diagnostics.IsElevated();

    internal async Task<IpgWorkerReply?> SendAsync(IpgWorkerRequest request, TimeSpan timeout, CancellationToken token = default)
    {
        if (_disposed || !CanUseDesktopWorker) return null;
        if (_pipe is null && DateTime.UtcNow < _retryAfterUtc) return null;

        try { await _serial.WaitAsync(token).ConfigureAwait(false); }
        catch (OperationCanceledException) { return null; }
        try
        {
            if (_disposed) return null;
            if (_pipe is null && DateTime.UtcNow < _retryAfterUtc) return null;

            var isIdempotent = request.Kind is not ("decrypt" or "enum-next");
            for (var attempt = 0; attempt < 2; attempt++)
            {
                using var deadline = CancellationTokenSource.CreateLinkedTokenSource(_stopping.Token, token);
                deadline.CancelAfter(timeout);
                var hadExistingPipe = _pipe is not null;
                var requestSent = false;
                try
                {
                    var pipe = _pipe ??= await ConnectAsync(deadline.Token).ConfigureAwait(false);
                    await IpgPipe.WriteAsync(pipe, request, deadline.Token).ConfigureAwait(false);
                    requestSent = true;
                    var reply = await IpgPipe.ReadAsync<IpgWorkerReply>(pipe, deadline.Token).ConfigureAwait(false);
                    LastError = reply.Ok ? null : reply.Error;
                    return reply;
                }
                catch (OperationCanceledException) when (token.IsCancellationRequested && !_stopping.IsCancellationRequested)
                {
                    // User manually cancelled while an RPC was in flight; reset pipe so next op starts clean.
                    ResetPipe();
                    throw;
                }
                catch (Exception e) when (e is COMException or Win32Exception or IOException or
                    UnauthorizedAccessException or InvalidOperationException or OperationCanceledException or JsonException)
                {
                    LastError = e.GetType().Name + ": " + e.Message;
                    ResetPipe();
                    if (attempt == 0 && (!requestSent || isIdempotent) &&
                        !token.IsCancellationRequested && !_stopping.IsCancellationRequested)
                    {
                        if (!hadExistingPipe)
                            try { await Task.Delay(150, token).ConfigureAwait(false); } catch (OperationCanceledException) { throw; }
                        continue;
                    }
                    _retryAfterUtc = DateTime.UtcNow.AddMilliseconds(800);
                    return null;
                }
            }
            return null;
        }
        finally { _serial.Release(); }
    }

    private void ResetPipe()
    {
        try { _pipe?.Dispose(); } catch (Exception) { }
        _pipe = null;
    }

    private static async Task<NamedPipeClientStream> ConnectAsync(CancellationToken token)
    {
        var key = Guid.NewGuid().ToString("N");
        var user = await LaunchWorkerAsync(key, token).ConfigureAwait(false);
        var pipe = new NamedPipeClientStream(".", IpgWorker.PipePrefix + key,
            PipeAccessRights.ReadWrite | PipeAccessRights.Synchronize, PipeOptions.Asynchronous,
            TokenImpersonationLevel.Identification, HandleInheritability.None);
        try
        {
            await pipe.ConnectAsync(token).ConfigureAwait(false);
            if (!WebsiteProcessIdentity.GetNamedPipeServerProcessId(pipe.SafePipeHandle, out var id) ||
                !WebsiteProcessIdentity.IsCaller(id, user))
                throw new IOException("无法验证 IPG 桌面工作进程的 Windows 用户。");
            return pipe;
        }
        catch { pipe.Dispose(); throw; }
    }

    private static Task<SecurityIdentifier> LaunchWorkerAsync(string key, CancellationToken token)
    {
        var launched = new TaskCompletionSource<SecurityIdentifier>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try
            {
                var executable = Environment.ProcessPath ?? throw new IOException("无法确定助手的 EXE 路径。");
                var user = WebsiteProcessIdentity.DesktopUser();
                using var caller = WindowsIdentity.GetCurrent();
                var owner = caller.User ?? throw new IOException("无法确定助手的 Windows 用户。");
                token.ThrowIfCancellationRequested();
                ExplorerDesktopLaunch.Open(executable, $"{IpgWorker.Argument} {key} {Environment.ProcessId} {owner.Value}");
                launched.SetResult(user);
            }
            catch (Exception e) { launched.SetException(e); }
        }) { IsBackground = true, Name = "IPG worker launch" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return launched.Task.WaitAsync(token);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _stopping.Cancel();
        ResetPipe();
        _stopping.Dispose();
    }
}

internal static class IpgPipe
{
    private const int MaxMessageBytes = 8 * 1024 * 1024;

    internal static async Task WriteAsync<T>(Stream stream, T message, CancellationToken token)
    {
        var data = JsonSerializer.SerializeToUtf8Bytes(message);
        if (data.Length > MaxMessageBytes) throw new IOException("IPG 消息太大。");
        var size = new byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(size, data.Length);
        await stream.WriteAsync(size, token).ConfigureAwait(false);
        await stream.WriteAsync(data, token).ConfigureAwait(false);
        await stream.FlushAsync(token).ConfigureAwait(false);
    }

    internal static async Task<T> ReadAsync<T>(Stream stream, CancellationToken token)
    {
        var size = new byte[4];
        await stream.ReadExactlyAsync(size, token).ConfigureAwait(false);
        var length = BinaryPrimitives.ReadInt32LittleEndian(size);
        if (length is <= 0 or > MaxMessageBytes) throw new IOException("IPG 消息长度无效。");
        var data = new byte[length];
        await stream.ReadExactlyAsync(data, token).ConfigureAwait(false);
        return JsonSerializer.Deserialize<T>(data) ?? throw new IOException("IPG 消息为空。");
    }
}

internal static class IpgDiagnostics
{
    internal const string Argument = "--ipg-diagnose";

    internal static async Task<string> WriteAsync(IpgDecryptSettingsStore store, IpgWorkerClient? existingWorker = null)
    {
        var reportPath = Path.Combine(SettingsStore.DataDirectory, "ipg-diagnose.json");
        var dllPath = IpgShellDecryptor.ResolveSafeDocDllPath(out var clsid);
        string? dllVersion = null;
        if (!string.IsNullOrEmpty(dllPath) && File.Exists(dllPath))
        {
            try { dllVersion = FileVersionInfo.GetVersionInfo(dllPath).FileVersion; }
            catch (Exception) { }
        }

        string? desktopUser = null;
        try { desktopUser = WebsiteProcessIdentity.DesktopUser().Value; }
        catch (Exception e) { desktopUser = "Error: " + e.Message; }

        IpgWorkerClient? ownedWorker = null;
        var worker = existingWorker ?? (ownedWorker = new IpgWorkerClient());
        IpgWorkerReply? ping = null;
        try
        {
            if (worker.CanUseDesktopWorker)
                ping = await worker.SendAsync(new IpgWorkerRequest("ping"), TimeSpan.FromSeconds(10)).ConfigureAwait(false);

            var sampleProbes = new List<object>();
            var tempProbeFile = Path.Combine(Path.GetTempPath(), "EasLoginHelper-ipg-diag-" + Guid.NewGuid().ToString("N") + ".txt");
            try
            {
                File.WriteAllText(tempProbeFile, "ipg diagnostic probe");
                sampleProbes.Add(await ProbeFileAsync("TempLocalFile", tempProbeFile, worker, ping?.Ok == true).ConfigureAwait(false));
            }
            finally
            {
                try { if (File.Exists(tempProbeFile)) File.Delete(tempProbeFile); } catch (Exception) { }
            }

            foreach (var target in store.Current.Targets.Take(5))
            {
                bool inProcExists = Directory.Exists(target.Path);
                bool? workerExists = null;
                string? sampleFile = null;
                if (ping?.Ok == true)
                {
                    var exReply = await worker.SendAsync(new IpgWorkerRequest("exists", target.Path, true), TimeSpan.FromSeconds(8)).ConfigureAwait(false);
                    workerExists = exReply?.Exists;
                    if (workerExists == true)
                    {
                        var enumReply = await worker.SendAsync(new IpgWorkerRequest("enumerate", target.Path, true, false), TimeSpan.FromSeconds(15)).ConfigureAwait(false);
                        sampleFile = enumReply?.Files?.FirstOrDefault();
                    }
                }
                if (sampleFile is null && inProcExists)
                {
                    sampleFile = IpgShellDecryptor.EnumerateFiles(target, false).FirstOrDefault();
                }

                object? probe = sampleFile is not null
                    ? await ProbeFileAsync("TargetSample", sampleFile, worker, ping?.Ok == true).ConfigureAwait(false)
                    : null;

                sampleProbes.Add(new
                {
                    TargetPath = target.Path,
                    InProcessDirectoryExists = inProcExists,
                    WorkerDirectoryExists = workerExists,
                    SampleFileName = sampleFile is null ? null : Path.GetFileName(sampleFile),
                    SampleProbe = probe
                });
            }

            var report = new
            {
                CreatedUtc = DateTime.UtcNow,
                ApplicationVersion = Branding.Version,
                WindowsVersion = Environment.OSVersion.VersionString,
                Architecture = RuntimeInformation.ProcessArchitecture.ToString(),
                Elevated = Diagnostics.IsElevated(),
                CurrentUser = WindowsIdentity.GetCurrent().Name,
                CurrentUserSid = WindowsIdentity.GetCurrent().User?.Value,
                DesktopUserSid = desktopUser,
                SafeDocClsid = clsid?.ToString("B"),
                SafeDocDllPath = dllPath,
                SafeDocDllVersion = dllVersion,
                SdHelperRunning = IpgShellDecryptor.IsSdHelperRunning(),
                InProcessLoadedIpgModules = ListLoadedIpgModules(),
                InProcessOverlayClsids = IpgExplorerShellProxy.ListOverlayHandlerClsids(),
                WorkerConnected = ping?.Ok == true,
                WorkerUser = ping?.UserName,
                WorkerElevated = ping?.Elevated,
                WorkerHandlerRegistered = ping?.HandlerRegistered,
                WorkerSdHelperRunning = ping?.SdHelperRunning,
                WorkerLoadedIpgModules = ping?.LoadedIpgModules,
                WorkerOverlayClsids = ping?.OverlayClsids,
                WorkerError = worker.LastError,
                Probes = sampleProbes
            };

            SettingsStore.WriteAtomically(reportPath, report);
            return reportPath;
        }
        finally
        {
            ownedWorker?.Dispose();
        }
    }

    internal static string[] ListLoadedIpgModules()
    {
        try
        {
            using var proc = Process.GetCurrentProcess();
            var list = new List<string>();
            foreach (ProcessModule mod in proc.Modules)
            {
                var name = mod.ModuleName ?? "";
                if (name.Contains("sd", StringComparison.OrdinalIgnoreCase) ||
                    name.Contains("safe", StringComparison.OrdinalIgnoreCase) ||
                    name.Contains("ocular", StringComparison.OrdinalIgnoreCase) ||
                    name.Contains("ifoc", StringComparison.OrdinalIgnoreCase))
                    list.Add(name);
            }
            return list.Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(s => s, StringComparer.OrdinalIgnoreCase).ToArray();
        }
        catch (Exception) { return []; }
    }

    private static async Task<object> ProbeFileAsync(string label, string filePath, IpgWorkerClient worker, bool useWorker)
    {
        IpgDetailedInspection? inProc = null;
        IpgDetailedInspection? explorerDirect = null;
        IpgOverlayCheckResult? overlayState = null;
        var staThread = new Thread(() =>
        {
            inProc = IpgShellDecryptor.InspectFileDetailed(filePath);
            explorerDirect = IpgExplorerShellProxy.InspectFileViaExplorer(filePath);
            overlayState = IpgExplorerShellProxy.CheckOcularOverlay(filePath);
        }) { IsBackground = true };
        staThread.SetApartmentState(ApartmentState.STA);
        staThread.Start();
        staThread.Join(8000);

        IpgDetailedInspection? viaWorker = null;
        IpgDetailedInspection? viaWorkerExplorer = null;
        IpgOverlayCheckResult? workerOverlayState = null;
        if (useWorker)
        {
            var reply = await worker.SendAsync(new IpgWorkerRequest("inspect", filePath), TimeSpan.FromSeconds(20)).ConfigureAwait(false);
            viaWorker = reply?.Inspection;
            var expReply = await worker.SendAsync(new IpgWorkerRequest("explorer-inspect", filePath), TimeSpan.FromSeconds(20)).ConfigureAwait(false);
            viaWorkerExplorer = expReply?.Inspection;
            var snapReply = await worker.SendAsync(new IpgWorkerRequest("snapshot", filePath), TimeSpan.FromSeconds(15)).ConfigureAwait(false);
            workerOverlayState = snapReply?.OverlayState;
        }

        return new
        {
            Label = label,
            OverlayLocked = overlayState == IpgOverlayCheckResult.Locked,
            OverlayState = overlayState?.ToString(),
            WorkerOverlayState = workerOverlayState?.ToString(),
            InProcess = Summarize(inProc),
            InProcessExplorerProxy = Summarize(explorerDirect),
            DesktopWorker = Summarize(viaWorker),
            DesktopWorkerExplorerProxy = Summarize(viaWorkerExplorer)
        };
    }

    private static object? Summarize(IpgDetailedInspection? detail) => detail is null ? null : new
    {
        State = detail.Inspection.State.ToString(),
        detail.Inspection.Detail,
        detail.Source,
        detail.RawMenuCount,
        detail.Error,
        MenuItems = detail.MenuItems.Select(m => new { m.Text, m.Verb, m.Disabled, m.CommandOffset, m.IsSubMenu }).ToArray()
    };
}
