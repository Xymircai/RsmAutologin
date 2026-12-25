// SPDX-License-Identifier: MPL-2.0
using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;
using ComIDataObject = System.Runtime.InteropServices.ComTypes.IDataObject;

namespace EasLoginHelper;

internal static class IpgShellDecryptor
{
    private const uint IdCmdFirst = 1;
    private const uint IdCmdLast = 0x7FFF;
    internal const uint InvalidCommandOffset = uint.MaxValue;
    private const uint CmfNormal = 0x00000000;
    private const uint CmfExplore = 0x00000004;
    private const uint CmfExtendedVerbs = 0x00000100;
    private const uint ClassicQueryFlags = CmfNormal | CmfExplore;
    private static readonly IntPtr HkeyClassesRoot = new(unchecked((int)0x80000000));
    private const uint KeyRead = 0x20019;
    private const uint GcsVerbA = 0x00000000;
    private const uint GcsVerbW = 0x00000004;
    private const uint CmicMaskFlagNoUi = 0x00000400;
    private const uint CmicMaskUnicode = 0x00004000;
    private const int SwHide = 0;
    private const int SwShowNormal = 1;

    private const uint MiimState = 0x00000001;
    private const uint MiimId = 0x00000002;
    private const uint MiimSubMenu = 0x00000004;
    private const uint MiimString = 0x00000040;
    private const uint MiimFType = 0x00000100;
    private const uint MfsDisabled = 0x00000003;
    private const uint MfByPosition = 0x00000400;
    private const uint WmInitMenuPopup = 0x0117;

    private static readonly Guid DefaultSafeDocContextClsid = new("A8A5D364-5D3F-4DF0-9B4E-CD8DD8B09E09");
    private static readonly Guid IidShellFolder = new("000214E6-0000-0000-C000-000000000046");
    private static readonly Guid IidDataObject = new("0000010E-0000-0000-C000-000000000046");
    private static readonly Guid IidContextMenu = new("000214E4-0000-0000-C000-000000000046");

    private static readonly HashSet<string> SkippedDirectoryNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "$baksd",
        "$LBak",
        "$RECYCLE.BIN",
        "System Volume Information"
    };

    internal static bool IsTemporaryOfficeLockFile(string path)
    {
        var name = Path.GetFileName(path);
        return name.StartsWith("~$", StringComparison.Ordinal) ||
            name.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase);
    }

    internal static bool IsSkippedPath(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return false;
        var span = path.AsSpan();
        while (span.Length > 0)
        {
            var sep = span.IndexOfAny(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            var segment = sep >= 0 ? span[..sep] : span;
            if (segment.Length > 0 && SkippedDirectoryNames.Contains(segment.ToString()))
                return true;
            if (sep < 0) break;
            span = span[(sep + 1)..];
        }
        return false;
    }

    internal static bool HasNativeContainerSignature(string filePath)
    {
        var extension = Path.GetExtension(filePath);
        var isZip = extension.Equals(".zip", StringComparison.OrdinalIgnoreCase) ||
            extension.Equals(".xlsx", StringComparison.OrdinalIgnoreCase);
        var is7z = extension.Equals(".7z", StringComparison.OrdinalIgnoreCase);
        if (!isZip && !is7z) return false;

        try
        {
            Span<byte> header = stackalloc byte[6];
            using var stream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var read = stream.Read(header);
            if (is7z)
                return read == header.Length && header[0] == 0x37 && header[1] == 0x7A && header[2] == 0xBC &&
                    header[3] == 0xAF && header[4] == 0x27 && header[5] == 0x1C;
            return read >= 4 && header[0] == 0x50 && header[1] == 0x4B &&
                ((header[2] == 0x03 && header[3] == 0x04) ||
                 (header[2] == 0x05 && header[3] == 0x06) ||
                 (header[2] == 0x07 && header[3] == 0x08));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return false;
        }
    }

    internal static bool HasEncryptedMenuSignal(IReadOnlyList<IpgMenuItemSnapshot> items)
    {
        foreach (var item in items)
        {
            var text = NormalizeMenuLabel(item.Text);
            var verb = item.Verb.Trim();
            if ((IsFastEncryptCommand(text, verb) && item.Disabled) ||
                (IsRequestDecryptCommand(text, verb) && !item.Disabled) ||
                (IsViewPropertiesCommand(text, verb) && !item.Disabled))
                return true;
        }
        return false;
    }

    internal static bool HasUnencryptedMenuSignal(IReadOnlyList<IpgMenuItemSnapshot> items)
    {
        foreach (var item in items)
        {
            var text = NormalizeMenuLabel(item.Text);
            var verb = item.Verb.Trim();
            if (IsFastEncryptCommand(text, verb) && !item.Disabled)
                return true;
        }
        return false;
    }

    internal static bool HasUnexpandedIpgRootOnly(IReadOnlyList<IpgMenuItemSnapshot> items)
    {
        var hasRoot = false;
        foreach (var item in items)
        {
            var text = NormalizeMenuLabel(item.Text);
            var verb = item.Verb.Trim();
            if (IsDecryptCommand(text, verb) ||
                IsFastEncryptCommand(text, verb) ||
                IsRequestDecryptCommand(text, verb) ||
                IsViewPropertiesCommand(text, verb))
                return false;
            if (IsIpgRootLabel(text)) hasRoot = true;
        }
        return hasRoot;
    }

    internal static IpgFileInspection GuardNativeContainerInspection(
        IpgFileInspection inspection,
        IReadOnlyList<IpgMenuItemSnapshot> items,
        Func<string, IpgOverlayCheckResult>? overlayProbe = null)
    {
        if (inspection.State != IpgFileState.EncryptedCanDecrypt)
            return inspection;

        // If IP-Guard's own menu already indicates the file is encrypted (e.g. Fast Encryption disabled,
        // or Request Decryption / View Properties enabled), never downgrade to NotEncrypted even if a
        // transparent read sees PK/7z bytes or icon overlay detection is unavailable.
        if (HasEncryptedMenuSignal(items))
            return inspection;

        if (!HasNativeContainerSignature(inspection.Path))
            return inspection;

        var overlay = (overlayProbe ?? IpgExplorerShellProxy.CheckOcularOverlay)(inspection.Path);
        if (overlay == IpgOverlayCheckResult.Locked)
            return inspection;

        // Only suppress container false-positives when we have positive confirmation it isn't encrypted:
        // either the overlay handler is active and reports NotLocked, or Fast Encryption is explicitly enabled.
        if (overlay == IpgOverlayCheckResult.Unavailable && !HasUnencryptedMenuSignal(items))
            return inspection;

        return new IpgFileInspection(inspection.Path, IpgFileState.NotEncrypted,
            "检测到标准 ZIP/7Z/XLSX 文件头且未发现 IP-Guard 加密锁，无需解密");
    }

    internal static bool IsSkippedDirectoryName(string name) => SkippedDirectoryNames.Contains(name);

    internal static IReadOnlyList<string> EnumerateFiles(IpgTargetEntry target, bool includeSubdirectories,
        CancellationToken token = default) =>
        EnumerateFilesDetailed(target, includeSubdirectories, sinceUtc: null, token).Files;

    internal static IpgFileEnumerationResult EnumerateFilesDetailed(IpgTargetEntry target, bool includeSubdirectories,
        DateTime? sinceUtc = null, CancellationToken token = default)
    {
        if (token.IsCancellationRequested) return new IpgFileEnumerationResult([], 0, sinceUtc.HasValue);

        var files = new List<string>();
        var skippedHistorical = 0;
        using var session = new IpgFileEnumerationSession(target, includeSubdirectories, sinceUtc);
        while (!token.IsCancellationRequested)
        {
            var batch = session.ReadNextBatch(maxFiles: 512, maxSkippedPerBatch: 8192, token);
            if (batch.Files.Length > 0) files.AddRange(batch.Files);
            skippedHistorical += batch.SkippedHistoricalDelta;
            if (!batch.HasMore) break;
        }
        return new IpgFileEnumerationResult(files.ToArray(), skippedHistorical, sinceUtc.HasValue);
    }

    internal static bool IsSafeDocHandlerRegistered() => ResolveSafeDocClsid() is not null;

    internal static bool IsSdHelperRunning()
    {
        try
        {
            foreach (var name in new[] { "sdhelper2", "osdhelper2", "SDGuarder64", "SDGuarder" })
            {
                var procs = System.Diagnostics.Process.GetProcessesByName(name);
                try { if (procs.Length > 0) return true; }
                finally { foreach (var p in procs) p.Dispose(); }
            }
        }
        catch (Exception) { }
        return false;
    }

    internal static bool IsIpgClientPresent() =>
        IsSafeDocHandlerRegistered() ||
        File.Exists(Path.Combine(Environment.SystemDirectory, "sdcontext64.dll")) ||
        IsSdHelperRunning();

    internal static string? ResolveSafeDocDllPath(out Guid? clsid)
    {
        clsid = ResolveSafeDocClsid();
        if (clsid is not { } id) return null;
        try
        {
            using var key = Registry.ClassesRoot.OpenSubKey($@"CLSID\{id:B}\InprocServer32");
            return key?.GetValue(null) as string;
        }
        catch (Exception) { return null; }
    }

    internal static IpgFileInspection InspectFile(string filePath) => InspectFileDetailed(filePath).Inspection;

    internal static IpgDetailedInspection InspectFileDetailed(string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
            return new IpgDetailedInspection(new IpgFileInspection(filePath, IpgFileState.Missing, "文件不存在"), "none", 0, []);

        try
        {
            IpgDetailedInspection? bestFallback = null;
            bool? overlayLockedCache = null;
            bool GetOverlayLocked() => overlayLockedCache ??= IpgExplorerShellProxy.IsOcularOverlayLocked(filePath);

            bool ShouldContinue(IpgDetailedInspection candidate)
            {
                if (candidate.Inspection.State is IpgFileState.IpgNotInstalled or IpgFileState.Error)
                    return true;
                if (candidate.Inspection.State == IpgFileState.NotEncrypted)
                {
                    if (HasUnexpandedIpgRootOnly(candidate.MenuItems))
                        return true;
                    // If the menu gave no explicit Fast Encryption / Decrypt File confirmation and the
                    // file actually carries IP-Guard's lock overlay, keep trying fallback paths.
                    if (!HasUnencryptedMenuSignal(candidate.MenuItems) && GetOverlayLocked())
                        return true;
                }
                if (candidate.Inspection.State == IpgFileState.EncryptedCanDecrypt &&
                    candidate.Inspection.DecryptCommandOffset is null)
                    return true;
                return false;
            }

            void RememberCandidate(IpgDetailedInspection candidate)
            {
                if (bestFallback is null ||
                    (bestFallback.Inspection.State is IpgFileState.IpgNotInstalled or IpgFileState.Error &&
                     candidate.Inspection.State is not (IpgFileState.IpgNotInstalled or IpgFileState.Error)) ||
                    (bestFallback.RawMenuCount == 0 && candidate.RawMenuCount > 0))
                {
                    bestFallback = candidate;
                }
            }

            var direct = QueryFileContextMenu(filePath, preferDirectHandler: true, ClassicQueryFlags);
            if (!ShouldContinue(direct))
                return direct;
            RememberCandidate(direct);

            // Direct TSafeDocContext returned no usable IPG items (or errored / left submenu unexpanded);
            // retry via full Shell IContextMenu aggregation with CMF_EXPLORE (Win11 classic menu).
            var fallback = QueryFileContextMenu(filePath, preferDirectHandler: false, ClassicQueryFlags);
            if (!ShouldContinue(fallback))
                return fallback;
            RememberCandidate(fallback);

            // Some shell handlers only surface entries under extended verbs.
            var extended = QueryFileContextMenu(filePath, preferDirectHandler: false, ClassicQueryFlags | CmfExtendedVerbs);
            if (!ShouldContinue(extended))
                return extended;
            RememberCandidate(extended);

            // All in-process COM paths saw no usable IPG items (e.g. Win11 modern SDContext3 skipped the file
            // and sdcontext64.dll restricts itself to explorer.exe); query classic Explorer verbs out-of-process.
            var explorer = IpgExplorerShellProxy.InspectFileViaExplorer(filePath);
            if (explorer.Inspection.State != IpgFileState.IpgNotInstalled)
                return explorer;

            return bestFallback ?? (direct.RawMenuCount == 0 ? fallback : direct);
        }
        catch (Exception e) when (e is COMException or ExternalException or IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            return new IpgDetailedInspection(
                new IpgFileInspection(filePath, IpgFileState.Error, "检查失败：" + e.Message),
                "error", 0, [], e.GetType().Name + ": " + e.Message);
        }
    }

    private static IpgDetailedInspection QueryFileContextMenu(string filePath, bool preferDirectHandler, uint queryFlags)
    {
        var source = preferDirectHandler ? "direct" : "shell";
        try
        {
            return WithContextMenu(filePath, preferDirectHandler, queryFlags, (cm, hMenu, usedDirect) =>
            {
                var actualSource = usedDirect ? "direct" : "shell";
                var items = ReadMenuItems(cm, hMenu);
                var inspection = GuardNativeContainerInspection(ClassifyMenu(filePath, items), items);
                return new IpgDetailedInspection(inspection, actualSource, items.Count, items.ToArray());
            });
        }
        catch (Exception e) when (e is COMException or ExternalException or IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            return new IpgDetailedInspection(
                new IpgFileInspection(filePath, IpgFileState.Error, "检查失败：" + e.Message),
                source, 0, [], e.GetType().Name + ": " + e.Message);
        }
    }

    internal static IpgFileDecryptResult DecryptFile(string filePath, bool silent = true,
        IpgSilentDecryptScope? sharedSilentScope = null, CancellationToken token = default,
        bool enablePopupObserver = true, bool preferExplorerProxy = false)
    {
        if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
            return new IpgFileDecryptResult(filePath, IpgDecryptOutcome.Missing, "文件不存在");

        IpgSilentDecryptScope? ownedScope = null;
        try
        {
            var activeScope = sharedSilentScope ?? (enablePopupObserver && silent ? (ownedScope = new IpgSilentDecryptScope(true)) : null);
            var dismissedBefore = activeScope?.DismissedCount ?? 0;
            var terminalBefore = activeScope?.TerminalSequence ?? 0;

            if (preferExplorerProxy)
            {
                activeScope?.EnsureActivated();
                dismissedBefore = activeScope?.DismissedCount ?? 0;
                var directExplorerResult = IpgExplorerShellProxy.DecryptFileViaExplorer(
                    filePath, token, knownEncrypted: true, scope: activeScope);
                if (directExplorerResult.Outcome == IpgDecryptOutcome.Decrypted)
                    activeScope?.WaitForPopupAfterDecrypt(dismissedBefore + 1, 900, token);
                return directExplorerResult;
            }

            var beforeSnapshot = IpgExplorerShellProxy.CaptureFileSnapshot(filePath);
            var wasOverlayLocked = IpgExplorerShellProxy.IsOcularOverlayLocked(filePath);

            (IpgFileInspection Inspection, int InvokeHr, bool Invoked, bool HasUnexpandedRoot, string Stage, string? Error)
                TryInvokeSafe(bool preferDirect, uint queryFlags, string stageName)
            {
                try
                {
                    return WithContextMenu(filePath, preferDirect, queryFlags, (cm, hMenu, usedDirect) =>
                    {
                        var actualStage = usedDirect ? "direct" : stageName;
                        var items = ReadMenuItems(cm, hMenu);
                        var inspection = GuardNativeContainerInspection(ClassifyMenu(filePath, items), items);
                        var unexpandedRoot = HasUnexpandedIpgRootOnly(items);
                        if (inspection.State != IpgFileState.EncryptedCanDecrypt || inspection.DecryptCommandOffset is not { } offset)
                            return (Inspection: inspection, InvokeHr: 0, Invoked: false, HasUnexpandedRoot: unexpandedRoot, Stage: actualStage, Error: (string?)null);

                        activeScope?.EnsureActivated();
                        dismissedBefore = activeScope?.DismissedCount ?? 0;
                        terminalBefore = activeScope?.TerminalSequence ?? 0;
                        var hr = InvokeMenuCommand(cm, offset, Path.GetDirectoryName(filePath) ?? "", silent);
                        return (Inspection: inspection, InvokeHr: hr, Invoked: true, HasUnexpandedRoot: false, Stage: actualStage, Error: (string?)null);
                    });
                }
                catch (Exception e) when (e is COMException or ExternalException or IOException or UnauthorizedAccessException or InvalidOperationException)
                {
                    return (new IpgFileInspection(filePath, IpgFileState.Error, "检查失败：" + e.Message),
                        0, false, false, stageName, e.GetType().Name + ": " + e.Message);
                }
            }

            (bool PreferDirect, uint Flags, string Name)[] stages =
            [
                (true, ClassicQueryFlags, "direct"),
                (false, ClassicQueryFlags, "shell"),
                (false, ClassicQueryFlags | CmfExtendedVerbs, "extended")
            ];

            var sawEncrypted = wasOverlayLocked;
            string? lastInvokeError = null;
            IpgFileInspection? lastNonMissingInspection = null;

            foreach (var (preferDirect, flags, name) in stages)
            {
                if (token.IsCancellationRequested) break;
                var stage = TryInvokeSafe(preferDirect, flags, name);

                if (stage.Invoked)
                {
                    sawEncrypted = true;
                    IpgSilentTrace.WriteScoped(activeScope?.Clock, "Shell",
                        $"Invoke stage={stage.Stage} ext={IpgSilentTrace.SafeExtension(filePath)} hr=0x{stage.InvokeHr:X8} silent={silent}");

                    if (stage.InvokeHr < 0)
                    {
                        lastInvokeError = $"调用 IP-Guard 解密失败 (0x{stage.InvokeHr:X8})";
                        continue;
                    }

                    // IP-Guard may complete the filter-driver rewrite slightly asynchronously after InvokeCommand returns.
                    int[] delaysMs = [150, 250, 400, 600, 800];
                    foreach (var delay in delaysMs)
                    {
                        if (token.IsCancellationRequested) break;
                        IpgStaRunner.PumpWait(delay, token);

                        if (activeScope?.GetTerminalDialogAfter(terminalBefore) is { } dialog &&
                            IpgDecryptMonitor.MapTerminalDialog(filePath, dialog) is { } mapped)
                        {
                            return mapped;
                        }

                        var check = InspectFile(filePath);
                        if (check.State == IpgFileState.NotEncrypted)
                        {
                            activeScope?.WaitForPopupAfterDecrypt(dismissedBefore + 1, 900, token);
                            return new IpgFileDecryptResult(filePath, IpgDecryptOutcome.Decrypted, "已解密");
                        }
                        if (check.State == IpgFileState.EncryptedNoPermission)
                            return new IpgFileDecryptResult(filePath, IpgDecryptOutcome.NoPermission, "本机无解密授权");

                        var afterSnap = IpgExplorerShellProxy.CaptureFileSnapshot(filePath);
                        var overlayCleared = wasOverlayLocked && !IpgExplorerShellProxy.IsOcularOverlayLocked(filePath);
                        if (check.State != IpgFileState.EncryptedCanDecrypt &&
                            (IpgExplorerShellProxy.SnapshotChanged(beforeSnapshot, afterSnap) || overlayCleared))
                        {
                            activeScope?.WaitForPopupAfterDecrypt(dismissedBefore + 1, 900, token);
                            return new IpgFileDecryptResult(filePath, IpgDecryptOutcome.Decrypted, "已解密");
                        }
                    }

                    // If still unconfirmed after the initial 2.2s poll, hand off to ConfirmUnconfirmedAsync in the
                    // parent process (which owns the active WinEvent dialog observer and decides whether to wait
                    // for a progress/terminal dialog or fall back once to Explorer proxy).
                    if (activeScope?.GetTerminalDialogAfter(terminalBefore) is { } lateDialog &&
                        IpgDecryptMonitor.MapTerminalDialog(filePath, lateDialog) is { } lateMapped)
                    {
                        return lateMapped;
                    }

                    return new IpgFileDecryptResult(filePath, IpgDecryptOutcome.Unconfirmed,
                        "已触发解密，但仍显示为加密（文件可能被占用或权限受限）");
                }

                if (stage.Inspection.State == IpgFileState.EncryptedCanDecrypt)
                    sawEncrypted = true;

                if (stage.Inspection.State == IpgFileState.NotEncrypted &&
                    !stage.HasUnexpandedRoot && !wasOverlayLocked)
                {
                    return new IpgFileDecryptResult(filePath, IpgDecryptOutcome.AlreadyDecrypted, "无需解密（未加密）");
                }

                if (stage.Inspection.State == IpgFileState.EncryptedNoPermission)
                {
                    return new IpgFileDecryptResult(filePath, IpgDecryptOutcome.NoPermission, "已加密但本机无解密授权");
                }

                if (stage.Inspection.State is not (IpgFileState.IpgNotInstalled or IpgFileState.Error))
                    lastNonMissingInspection = stage.Inspection;
            }

            if (token.IsCancellationRequested)
                return new IpgFileDecryptResult(filePath, IpgDecryptOutcome.Unconfirmed, "操作已取消");

            // Fallback to invoking the Decrypt verb directly inside explorer.exe via IShellDispatch.
            activeScope?.EnsureActivated();
            dismissedBefore = activeScope?.DismissedCount ?? 0;
            var explorerResult = IpgExplorerShellProxy.DecryptFileViaExplorer(
                filePath, token, knownEncrypted: sawEncrypted, scope: activeScope);
            if (explorerResult.Outcome == IpgDecryptOutcome.Decrypted)
                activeScope?.WaitForPopupAfterDecrypt(dismissedBefore + 1, 900, token);

            if (explorerResult.Outcome == IpgDecryptOutcome.IpgNotInstalled)
            {
                if (lastInvokeError is not null)
                    return new IpgFileDecryptResult(filePath, IpgDecryptOutcome.Failed, lastInvokeError);
                if (lastNonMissingInspection is { State: IpgFileState.EncryptedNoPermission })
                    return new IpgFileDecryptResult(filePath, IpgDecryptOutcome.NoPermission, "已加密但本机无解密授权");
                if (sawEncrypted)
                    return new IpgFileDecryptResult(filePath, IpgDecryptOutcome.Unconfirmed,
                        "已触发解密，但仍显示为加密（文件可能被占用或权限受限）");
            }
            return explorerResult;
        }
        catch (Exception e) when (e is COMException or ExternalException or IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            return new IpgFileDecryptResult(filePath, IpgDecryptOutcome.Failed, "解密失败：" + e.Message);
        }
        finally
        {
            ownedScope?.Dispose();
        }
    }

    internal static IpgFileInspection ClassifyMenu(string filePath, IReadOnlyList<IpgMenuItemSnapshot> items)
    {
        var ipgPresent = false;
        IpgMenuItemSnapshot? decryptItem = null;
        IpgMenuItemSnapshot? fastEncryptItem = null;
        IpgMenuItemSnapshot? requestDecryptItem = null;
        IpgMenuItemSnapshot? viewPropsItem = null;

        foreach (var item in items)
        {
            var text = NormalizeMenuLabel(item.Text);
            var verb = item.Verb.Trim();

            if (IsIpgRootLabel(text)) ipgPresent = true;

            if (IsDecryptCommand(text, verb))
            {
                ipgPresent = true;
                if (decryptItem is null || (decryptItem.Disabled && !item.Disabled))
                    decryptItem = item;
            }
            else if (IsFastEncryptCommand(text, verb))
            {
                ipgPresent = true;
                fastEncryptItem ??= item;
            }
            else if (IsRequestDecryptCommand(text, verb))
            {
                ipgPresent = true;
                requestDecryptItem ??= item;
            }
            else if (IsViewPropertiesCommand(text, verb))
            {
                ipgPresent = true;
                viewPropsItem ??= item;
            }
        }

        if (!ipgPresent)
            return new IpgFileInspection(filePath, IpgFileState.IpgNotInstalled, "未检测到 IP-Guard 文档加密系统");

        if (decryptItem is not null && !decryptItem.Disabled)
        {
            uint? offset = decryptItem.CommandOffset == InvalidCommandOffset ? null : decryptItem.CommandOffset;
            return new IpgFileInspection(filePath, IpgFileState.EncryptedCanDecrypt, "已加密（可解密）", offset);
        }

        var appearsEncrypted =
            (requestDecryptItem is not null && !requestDecryptItem.Disabled) ||
            (viewPropsItem is not null && !viewPropsItem.Disabled) ||
            (fastEncryptItem is not null && fastEncryptItem.Disabled);

        if (appearsEncrypted)
            return new IpgFileInspection(filePath, IpgFileState.EncryptedNoPermission, "已加密（无解密权限）");

        return new IpgFileInspection(filePath, IpgFileState.NotEncrypted, "未加密");
    }

    internal static string NormalizeMenuLabel(string? text)
    {
        if (string.IsNullOrEmpty(text)) return "";
        var tab = text.IndexOf('\t');
        if (tab >= 0) text = text[..tab];
        var clean = text.Replace("&", "", StringComparison.Ordinal).Trim();
        while (clean.EndsWith("...", StringComparison.Ordinal) || clean.EndsWith('…'))
            clean = clean.EndsWith("...", StringComparison.Ordinal) ? clean[..^3].TrimEnd() : clean[..^1].TrimEnd();

        // Strip standard Windows localized accelerator suffix like "(D)" or "（D）" left behind after removing '&'.
        if (clean.Length >= 3)
        {
            var open = clean[^3];
            var ch = clean[^2];
            var close = clean[^1];
            if (((open == '(' && close == ')') || (open == '（' && close == '）')) && char.IsAsciiLetterOrDigit(ch))
                clean = clean[..^3].TrimEnd();
        }
        return clean;
    }

    private static bool IsIpgRootLabel(string text) =>
        text.Equals("文档加密系统", StringComparison.Ordinal) ||
        text.Equals("文件加密系统", StringComparison.Ordinal) ||
        text.Equals("文檔加密系統", StringComparison.Ordinal) ||
        text.Equals("Encrypted File System", StringComparison.OrdinalIgnoreCase) ||
        text.Contains("文档加密", StringComparison.Ordinal) ||
        text.Contains("文件加密", StringComparison.Ordinal) ||
        text.Contains("文檔加密", StringComparison.Ordinal) ||
        text.Contains("Encrypted File", StringComparison.OrdinalIgnoreCase);

    private static bool IsDecryptCommand(string text, string verb)
    {
        if (verb.Equals("Decrypt file", StringComparison.OrdinalIgnoreCase)) return true;
        if (text.Contains("申请", StringComparison.Ordinal) ||
            text.Contains("申請", StringComparison.Ordinal) ||
            text.Contains("外发", StringComparison.Ordinal) ||
            text.Contains("外發", StringComparison.Ordinal) ||
            text.Contains("Request", StringComparison.OrdinalIgnoreCase))
            return false;
        return text.Equals("解密文件", StringComparison.Ordinal) ||
            text.Equals("解密檔案", StringComparison.Ordinal) ||
            text.Equals("解密文档", StringComparison.Ordinal) ||
            text.Equals("解密文檔", StringComparison.Ordinal) ||
            text.Equals("文件解密", StringComparison.Ordinal) ||
            text.Equals("文档解密", StringComparison.Ordinal) ||
            text.Equals("立即解密", StringComparison.Ordinal) ||
            text.Equals("Decrypt file", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsFastEncryptCommand(string text, string verb) =>
        verb.Equals("Fast Encryption", StringComparison.OrdinalIgnoreCase) ||
        text.Equals("快速加密", StringComparison.Ordinal) ||
        text.Equals("Fast Encryption", StringComparison.OrdinalIgnoreCase);

    private static bool IsRequestDecryptCommand(string text, string verb) =>
        verb.Equals("Request decryption", StringComparison.OrdinalIgnoreCase) ||
        text.Equals("申请解密", StringComparison.Ordinal) ||
        text.Equals("申請解密", StringComparison.Ordinal) ||
        text.Equals("Request decryption", StringComparison.OrdinalIgnoreCase);

    private static bool IsViewPropertiesCommand(string text, string verb) =>
        verb.Equals("View file properties", StringComparison.OrdinalIgnoreCase) ||
        text.Equals("查看文档属性", StringComparison.Ordinal) ||
        text.Equals("查看文檔屬性", StringComparison.Ordinal) ||
        text.Equals("View file properties", StringComparison.OrdinalIgnoreCase);

    private static T WithContextMenu<T>(string filePath, bool preferDirectHandler, uint queryFlags, Func<IContextMenu, IntPtr, bool, T> action)
    {
        var hr = SHParseDisplayName(filePath, IntPtr.Zero, out var pidl, 0, out _);
        if (hr != 0 || pidl == IntPtr.Zero)
            throw new COMException($"无法解析文件路径 (0x{hr:X8})。", hr);

        IShellFolder? folder = null;
        object? dataObj = null;
        object? handlerObj = null;
        IntPtr hMenu = IntPtr.Zero;
        IntPtr pidlParent = IntPtr.Zero;
        IntPtr hKeyStar = IntPtr.Zero;
        try
        {
            var iidFolder = IidShellFolder;
            hr = SHBindToParent(pidl, ref iidFolder, out folder, out var pidlChild);
            if (hr != 0 || folder is null)
                throw new COMException($"无法绑定父目录 (0x{hr:X8})。", hr);

            IContextMenu? contextMenu = null;
            var usedDirect = false;
            if (preferDirectHandler && TryCreateSafeDocHandler(filePath, folder, pidlChild, out dataObj, out handlerObj, out var directMenu, out pidlParent, out hKeyStar))
            {
                contextMenu = directMenu;
                usedDirect = true;
            }
            else
            {
                var iidCm = IidContextMenu;
                hr = folder.GetUIObjectOf(IntPtr.Zero, 1, [pidlChild], ref iidCm, IntPtr.Zero, out handlerObj);
                if (hr != 0 || handlerObj is not IContextMenu fallbackMenu)
                    throw new COMException($"无法获取文件右键菜单 (0x{hr:X8})。", hr);
                contextMenu = fallbackMenu;
            }

            hMenu = CreatePopupMenu();
            if (hMenu == IntPtr.Zero)
                throw new InvalidOperationException("无法创建临时上下文菜单句柄。");

            hr = contextMenu.QueryContextMenu(hMenu, 0, IdCmdFirst, IdCmdLast, queryFlags);
            if (hr < 0)
                throw new COMException($"查询右键菜单失败 (0x{hr:X8})。", hr);

            return action(contextMenu, hMenu, usedDirect);
        }
        finally
        {
            if (hMenu != IntPtr.Zero) DestroyMenu(hMenu);
            if (handlerObj is not null && Marshal.IsComObject(handlerObj)) Marshal.FinalReleaseComObject(handlerObj);
            if (dataObj is not null && Marshal.IsComObject(dataObj)) Marshal.FinalReleaseComObject(dataObj);
            if (folder is not null && Marshal.IsComObject(folder)) Marshal.FinalReleaseComObject(folder);
            if (hKeyStar != IntPtr.Zero) RegCloseKey(hKeyStar);
            if (pidlParent != IntPtr.Zero) ILFree(pidlParent);
            ILFree(pidl);
        }
    }

    private static bool TryCreateSafeDocHandler(string filePath, IShellFolder folder, IntPtr pidlChild,
        out object? dataObj, out object? handlerObj, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out IContextMenu? menu,
        out IntPtr pidlParent, out IntPtr hKeyStar)
    {
        dataObj = null;
        handlerObj = null;
        menu = null;
        pidlParent = IntPtr.Zero;
        hKeyStar = IntPtr.Zero;
        if (ResolveSafeDocClsid() is not { } clsid) return false;

        try
        {
            var iidData = IidDataObject;
            var hr = folder.GetUIObjectOf(IntPtr.Zero, 1, [pidlChild], ref iidData, IntPtr.Zero, out dataObj);
            if (hr != 0 || dataObj is not ComIDataObject comDataObj) return false;

            var type = Type.GetTypeFromCLSID(clsid, throwOnError: false);
            if (type is null) return false;
            handlerObj = Activator.CreateInstance(type);
            if (handlerObj is not IShellExtInit extInit || handlerObj is not IContextMenu contextMenu)
                return false;

            var parentDir = Path.GetDirectoryName(filePath);
            if (!string.IsNullOrEmpty(parentDir))
                _ = SHParseDisplayName(parentDir, IntPtr.Zero, out pidlParent, 0, out _);
            _ = RegOpenKeyExW(HkeyClassesRoot, "*", 0, KeyRead, out hKeyStar);

            hr = extInit.Initialize(pidlParent, comDataObj, hKeyStar);
            if (hr < 0)
            {
                if (hKeyStar != IntPtr.Zero) { RegCloseKey(hKeyStar); hKeyStar = IntPtr.Zero; }
                if (pidlParent != IntPtr.Zero) { ILFree(pidlParent); pidlParent = IntPtr.Zero; }
                return false;
            }

            menu = contextMenu;
            return true;
        }
        catch (Exception e) when (e is COMException or ExternalException or InvalidCastException or MissingMethodException)
        {
            if (handlerObj is not null && Marshal.IsComObject(handlerObj)) Marshal.FinalReleaseComObject(handlerObj);
            if (dataObj is not null && Marshal.IsComObject(dataObj)) Marshal.FinalReleaseComObject(dataObj);
            if (hKeyStar != IntPtr.Zero) RegCloseKey(hKeyStar);
            if (pidlParent != IntPtr.Zero) ILFree(pidlParent);
            handlerObj = null;
            dataObj = null;
            menu = null;
            hKeyStar = IntPtr.Zero;
            pidlParent = IntPtr.Zero;
            return false;
        }
    }

    private static Guid? ResolveSafeDocClsid()
    {
        try
        {
            using var key = Registry.ClassesRoot.OpenSubKey(@"*\shellex\ContextMenuHandlers\TSafeDocContext");
            if (key?.GetValue(null) is string value && Guid.TryParse(value, out var parsed))
                return parsed;

            using var clsidKey = Registry.ClassesRoot.OpenSubKey($@"CLSID\{DefaultSafeDocContextClsid:B}\InprocServer32");
            if (clsidKey is not null) return DefaultSafeDocContextClsid;
        }
        catch (Exception e) when (e is UnauthorizedAccessException or System.Security.SecurityException or IOException) { }
        return null;
    }

    private static List<IpgMenuItemSnapshot> ReadMenuItems(IContextMenu cm, IntPtr hMenu)
    {
        var list = new List<IpgMenuItemSnapshot>();
        CollectMenuItems(cm, hMenu, list, depth: 0);
        return list;
    }

    private static void CollectMenuItems(IContextMenu cm, IntPtr hMenu, List<IpgMenuItemSnapshot> list, int depth)
    {
        if (depth > 4) return;
        var count = GetMenuItemCount(hMenu);
        for (uint i = 0; i < count; i++)
        {
            var mii = new MENUITEMINFO
            {
                cbSize = (uint)Marshal.SizeOf<MENUITEMINFO>(),
                fMask = MiimState | MiimId | MiimSubMenu | MiimString | MiimFType,
                dwTypeData = new string('\0', 256),
                cch = 256
            };
            if (!GetMenuItemInfoW(hMenu, i, true, ref mii)) continue;

            var disabled = (mii.fState & MfsDisabled) != 0;
            var hasSubMenu = mii.hSubMenu != IntPtr.Zero;
            var validId = mii.wID >= IdCmdFirst && mii.wID <= IdCmdLast;
            var commandOffset = validId ? mii.wID - IdCmdFirst : (hasSubMenu ? 0u : InvalidCommandOffset);
            var verb = "";
            if (!hasSubMenu && validId)
                verb = TryGetVerb(cm, commandOffset);

            var text = mii.dwTypeData?.TrimEnd('\0') ?? "";
            if (text.Length == 0)
            {
                var fallbackText = new StringBuilder(256);
                if (GetMenuStringW(hMenu, i, fallbackText, fallbackText.Capacity, MfByPosition) > 0)
                    text = fallbackText.ToString();
            }
            if (text.Length > 0 || verb.Length > 0 || hasSubMenu)
                list.Add(new IpgMenuItemSnapshot(text, verb, disabled, commandOffset, hasSubMenu));

            if (hasSubMenu)
            {
                if (cm is IContextMenu3 cm3)
                {
                    try { cm3.HandleMenuMsg2(WmInitMenuPopup, mii.hSubMenu, (IntPtr)i, out _); }
                    catch (Exception) { }
                }
                else if (cm is IContextMenu2 cm2)
                {
                    try { cm2.HandleMenuMsg(WmInitMenuPopup, mii.hSubMenu, (IntPtr)i); }
                    catch (Exception) { }
                }
                CollectMenuItems(cm, mii.hSubMenu, list, depth + 1);
            }
        }
    }

    private static string TryGetVerb(IContextMenu cm, uint commandOffset)
    {
        var buffer = new byte[512];
        if (cm.GetCommandString((UIntPtr)commandOffset, GcsVerbW, IntPtr.Zero, buffer, 256) == 0)
        {
            var unicode = Encoding.Unicode.GetString(buffer);
            var nul = unicode.IndexOf('\0');
            var value = nul >= 0 ? unicode[..nul] : unicode;
            if (!string.IsNullOrWhiteSpace(value)) return value;
        }
        Array.Clear(buffer);
        if (cm.GetCommandString((UIntPtr)commandOffset, GcsVerbA, IntPtr.Zero, buffer, 256) == 0)
        {
            var nul = Array.IndexOf(buffer, (byte)0);
            var len = nul >= 0 ? nul : buffer.Length;
            var ascii = Encoding.Default.GetString(buffer, 0, len);
            if (!string.IsNullOrWhiteSpace(ascii)) return ascii;
        }
        return "";
    }

    private static int InvokeMenuCommand(IContextMenu cm, uint commandOffset, string directory, bool silent)
    {
        var dirAnsi = IntPtr.Zero;
        var dirUni = IntPtr.Zero;
        try
        {
            if (!string.IsNullOrEmpty(directory))
            {
                dirAnsi = Marshal.StringToCoTaskMemAnsi(directory);
                dirUni = Marshal.StringToCoTaskMemUni(directory);
            }
            var ici = new CMINVOKECOMMANDINFOEX
            {
                cbSize = Marshal.SizeOf<CMINVOKECOMMANDINFOEX>(),
                fMask = silent ? (CmicMaskUnicode | CmicMaskFlagNoUi) : CmicMaskUnicode,
                hwnd = IntPtr.Zero,
                lpVerb = (IntPtr)commandOffset,
                lpVerbW = (IntPtr)commandOffset,
                lpDirectory = dirAnsi,
                lpDirectoryW = dirUni,
                nShow = silent ? SwHide : SwShowNormal
            };
            return cm.InvokeCommand(ref ici);
        }
        finally
        {
            if (dirAnsi != IntPtr.Zero) Marshal.FreeCoTaskMem(dirAnsi);
            if (dirUni != IntPtr.Zero) Marshal.FreeCoTaskMem(dirUni);
        }
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHParseDisplayName(string name, IntPtr pbc, out IntPtr ppidl, uint sfgaoIn, out uint psfgaoOut);

    [DllImport("shell32.dll")]
    private static extern int SHBindToParent(IntPtr pidl, ref Guid riid, out IShellFolder ppv, out IntPtr ppidlLast);

    [DllImport("shell32.dll")]
    private static extern void ILFree(IntPtr pidl);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode)]
    private static extern int RegOpenKeyExW(IntPtr hKey, string lpSubKey, uint ulOptions, uint samDesired, out IntPtr phkResult);

    [DllImport("advapi32.dll")]
    private static extern int RegCloseKey(IntPtr hKey);

    [DllImport("user32.dll")]
    private static extern IntPtr CreatePopupMenu();

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyMenu(IntPtr hMenu);

    [DllImport("user32.dll")]
    private static extern int GetMenuItemCount(IntPtr hMenu);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetMenuItemInfoW(IntPtr hMenu, uint uItem, [MarshalAs(UnmanagedType.Bool)] bool fByPosition, ref MENUITEMINFO lpmii);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetMenuStringW(IntPtr hMenu, uint uIDItem, StringBuilder lpString, int cchMax, uint flags);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct MENUITEMINFO
    {
        public uint cbSize;
        public uint fMask;
        public uint fType;
        public uint fState;
        public uint wID;
        public IntPtr hSubMenu;
        public IntPtr hbmpChecked;
        public IntPtr hbmpUnchecked;
        public IntPtr dwItemData;
        public string dwTypeData;
        public uint cch;
        public IntPtr hbmpItem;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct CMINVOKECOMMANDINFOEX
    {
        public int cbSize;
        public uint fMask;
        public IntPtr hwnd;
        public IntPtr lpVerb;
        public IntPtr lpParameters;
        public IntPtr lpDirectory;
        public int nShow;
        public uint dwHotKey;
        public IntPtr hIcon;
        public IntPtr lpTitle;
        public IntPtr lpVerbW;
        public IntPtr lpParametersW;
        public IntPtr lpDirectoryW;
        public IntPtr lpTitleW;
        public POINT ptInvoke;
    }

    [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("000214E6-0000-0000-C000-000000000046")]
    private interface IShellFolder
    {
        [PreserveSig] int ParseDisplayName(IntPtr hwnd, IntPtr pbc, [MarshalAs(UnmanagedType.LPWStr)] string pszDisplayName, ref uint pchEaten, out IntPtr ppidl, ref uint pdwAttributes);
        [PreserveSig] int EnumObjects(IntPtr hwnd, uint grfFlags, out IntPtr ppenumIDList);
        [PreserveSig] int BindToObject(IntPtr pidl, IntPtr pbc, ref Guid riid, out IntPtr ppv);
        [PreserveSig] int BindToStorage(IntPtr pidl, IntPtr pbc, ref Guid riid, out IntPtr ppv);
        [PreserveSig] int CompareIDs(IntPtr lParam, IntPtr pidl1, IntPtr pidl2);
        [PreserveSig] int CreateViewObject(IntPtr hwndOwner, ref Guid riid, out IntPtr ppv);
        [PreserveSig] int GetAttributesOf(uint cidl, [MarshalAs(UnmanagedType.LPArray)] IntPtr[] apidl, ref uint rgfInOut);
        [PreserveSig] int GetUIObjectOf(IntPtr hwndOwner, uint cidl, [MarshalAs(UnmanagedType.LPArray)] IntPtr[] apidl, ref Guid riid, IntPtr rgfReserved, [MarshalAs(UnmanagedType.Interface)] out object ppv);
        [PreserveSig] int GetDisplayNameOf(IntPtr pidl, uint uFlags, IntPtr pName);
        [PreserveSig] int SetNameOf(IntPtr hwnd, IntPtr pidl, [MarshalAs(UnmanagedType.LPWStr)] string pszName, uint uFlags, out IntPtr ppidlOut);
    }

    [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("000214E4-0000-0000-C000-000000000046")]
    private interface IContextMenu
    {
        [PreserveSig] int QueryContextMenu(IntPtr hMenu, uint indexMenu, uint idCmdFirst, uint idCmdLast, uint uFlags);
        [PreserveSig] int InvokeCommand(ref CMINVOKECOMMANDINFOEX pici);
        [PreserveSig] int GetCommandString(UIntPtr idCmd, uint uFlags, IntPtr pwReserved, [Out, MarshalAs(UnmanagedType.LPArray)] byte[] pszName, uint cchMax);
    }

    [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("000214F4-0000-0000-C000-000000000046")]
    private interface IContextMenu2
    {
        [PreserveSig] int QueryContextMenu(IntPtr hMenu, uint indexMenu, uint idCmdFirst, uint idCmdLast, uint uFlags);
        [PreserveSig] int InvokeCommand(ref CMINVOKECOMMANDINFOEX pici);
        [PreserveSig] int GetCommandString(UIntPtr idCmd, uint uFlags, IntPtr pwReserved, [Out, MarshalAs(UnmanagedType.LPArray)] byte[] pszName, uint cchMax);
        [PreserveSig] int HandleMenuMsg(uint uMsg, IntPtr wParam, IntPtr lParam);
    }

    [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("BCFCE0A0-EC17-11D0-8D10-00A0C90F2719")]
    private interface IContextMenu3
    {
        [PreserveSig] int QueryContextMenu(IntPtr hMenu, uint indexMenu, uint idCmdFirst, uint idCmdLast, uint uFlags);
        [PreserveSig] int InvokeCommand(ref CMINVOKECOMMANDINFOEX pici);
        [PreserveSig] int GetCommandString(UIntPtr idCmd, uint uFlags, IntPtr pwReserved, [Out, MarshalAs(UnmanagedType.LPArray)] byte[] pszName, uint cchMax);
        [PreserveSig] int HandleMenuMsg(uint uMsg, IntPtr wParam, IntPtr lParam);
        [PreserveSig] int HandleMenuMsg2(uint uMsg, IntPtr wParam, IntPtr lParam, out IntPtr plResult);
    }

    [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("000214E8-0000-0000-C000-000000000046")]
    private interface IShellExtInit
    {
        [PreserveSig] int Initialize(IntPtr pidlFolder, ComIDataObject pdtobj, IntPtr hKeyProgID);
    }
}

internal sealed class IpgStaRunner : IDisposable
{
    private const uint QsAllEvents = 0x04BF;
    private const uint PmRemove = 0x0001;

    private readonly ConcurrentQueue<Action> _queue = new();
    private readonly AutoResetEvent _signal = new(false);
    private readonly Thread _thread;
    private volatile bool _disposed;

    internal IpgStaRunner()
    {
        _thread = new Thread(Loop) { IsBackground = true, Name = "IPG Shell STA Worker" };
        _thread.SetApartmentState(ApartmentState.STA);
        _thread.Start();
    }

    internal Task<T> RunAsync<T>(Func<T> work, CancellationToken token = default)
    {
        if (_disposed) return Task.FromCanceled<T>(new CancellationToken(true));
        var tcs = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        try
        {
            _queue.Enqueue(() =>
            {
                if (token.IsCancellationRequested) { tcs.TrySetCanceled(token); return; }
                try { tcs.TrySetResult(work()); }
                catch (Exception e) { tcs.TrySetException(e); }
            });
            _signal.Set();
        }
        catch (ObjectDisposedException)
        {
            tcs.TrySetCanceled();
        }
        return tcs.Task;
    }

    internal static void PumpWait(int milliseconds, CancellationToken token)
    {
        if (milliseconds <= 0 || token.IsCancellationRequested) return;
        var isSta = Thread.CurrentThread.GetApartmentState() == ApartmentState.STA;
        var until = Environment.TickCount64 + milliseconds;
        while (!token.IsCancellationRequested)
        {
            if (isSta) PumpPendingMessages();
            var remaining = until - Environment.TickCount64;
            if (remaining <= 0) break;
            var slice = (uint)Math.Min(remaining, 25);
            if (isSta)
                _ = MsgWaitForMultipleObjects(0, null, false, slice, QsAllEvents);
            else
                Thread.Sleep((int)slice);
        }
        if (isSta) PumpPendingMessages();
    }

    private void Loop()
    {
        var addedRef = false;
        try
        {
            _signal.SafeWaitHandle.DangerousAddRef(ref addedRef);
            var handles = new[] { _signal.SafeWaitHandle.DangerousGetHandle() };
            while (true)
            {
                while (_queue.TryDequeue(out var item))
                {
                    item();
                    PumpPendingMessages();
                }
                if (_disposed) break;
                _ = MsgWaitForMultipleObjects(1, handles, false, 100, QsAllEvents);
                PumpPendingMessages();
            }
        }
        finally
        {
            if (addedRef) _signal.SafeWaitHandle.DangerousRelease();
        }
    }

    private static void PumpPendingMessages()
    {
        while (PeekMessageW(out var msg, IntPtr.Zero, 0, 0, PmRemove))
        {
            TranslateMessage(ref msg);
            DispatchMessageW(ref msg);
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        try { _signal.Set(); } catch (ObjectDisposedException) { }
        _thread.Join(1500);
        _signal.Dispose();
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MSG
    {
        public IntPtr hwnd;
        public uint message;
        public IntPtr wParam;
        public IntPtr lParam;
        public uint time;
        public int ptX;
        public int ptY;
    }

    [DllImport("user32.dll")]
    private static extern uint MsgWaitForMultipleObjects(uint nCount, IntPtr[]? pHandles,
        [MarshalAs(UnmanagedType.Bool)] bool fWaitAll, uint dwMilliseconds, uint dwWakeMask);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool PeekMessageW(out MSG lpMsg, IntPtr hWnd, uint wMsgFilterMin, uint wMsgFilterMax, uint wRemoveMsg);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool TranslateMessage(ref MSG lpMsg);

    [DllImport("user32.dll")]
    private static extern IntPtr DispatchMessageW(ref MSG lpMsg);
}

internal sealed record IpgFileBatchResult(
    string[] Files,
    int SkippedHistoricalDelta,
    bool HasMore,
    bool IncrementalApplied);

/// <summary>
/// Incrementally streams matching files from a folder tree in small batches so callers can
/// inspect and immediately decrypt encrypted files without waiting for large local or SMB
/// directory trees to finish enumerating.
/// </summary>
internal sealed class IpgFileEnumerationSession : IDisposable
{
    private readonly IpgTargetEntry _target;
    private readonly bool _includeSubdirectories;
    private readonly DateTime? _effectiveSince;
    private readonly bool _incrementalApplied;
    private readonly Stack<DirectoryInfo> _pendingDirs = new();
    private DirectoryInfo? _currentDir;
    private IEnumerator<FileInfo>? _currentFiles;
    private bool _singleFileChecked;
    private bool _done;
    private bool _disposed;

    internal IpgFileEnumerationSession(IpgTargetEntry target, bool includeSubdirectories, DateTime? sinceUtc)
    {
        _target = target;
        _includeSubdirectories = includeSubdirectories;
        _incrementalApplied = sinceUtc.HasValue;
        _effectiveSince = sinceUtc?.ToUniversalTime().AddSeconds(-5);

        if (target.IsDirectory)
        {
            if (Directory.Exists(target.Path))
                _pendingDirs.Push(new DirectoryInfo(target.Path));
            else
                _done = true;
        }
    }

    internal IpgFileBatchResult ReadNextBatch(int maxFiles = 24, int maxSkippedPerBatch = 1000, CancellationToken token = default)
    {
        if (_disposed || _done || token.IsCancellationRequested)
            return new IpgFileBatchResult([], 0, false, _incrementalApplied);

        var limitFiles = Math.Max(1, maxFiles);
        var limitSkipped = Math.Max(1, maxSkippedPerBatch);

        if (!_target.IsDirectory)
        {
            _done = true;
            if (_singleFileChecked || !File.Exists(_target.Path) || IpgShellDecryptor.IsSkippedPath(_target.Path))
                return new IpgFileBatchResult([], 0, false, _incrementalApplied);
            _singleFileChecked = true;
            if (_effectiveSince is { } cutoff)
            {
                try
                {
                    var info = new FileInfo(_target.Path);
                    if (info.LastWriteTimeUtc < cutoff && info.CreationTimeUtc < cutoff)
                        return new IpgFileBatchResult([], 1, false, true);
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                    return new IpgFileBatchResult([], 0, false, _incrementalApplied);
                }
            }
            return new IpgFileBatchResult([_target.Path], 0, false, _incrementalApplied);
        }

        var files = new List<string>(Math.Min(limitFiles, 64));
        var skippedDelta = 0;

        while (files.Count < limitFiles && skippedDelta < limitSkipped && !token.IsCancellationRequested)
        {
            if (_currentFiles is null)
            {
                if (_pendingDirs.Count == 0)
                {
                    _done = true;
                    break;
                }
                _currentDir = _pendingDirs.Pop();
                try
                {
                    _currentFiles = _currentDir.EnumerateFiles().GetEnumerator();
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                    _currentDir = null;
                    continue;
                }
            }

            var moved = false;
            FileInfo? currentFile = null;
            try
            {
                moved = _currentFiles.MoveNext();
                if (moved) currentFile = _currentFiles.Current;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                moved = false;
            }

            if (!moved)
            {
                var finishedDir = _currentDir;
                _currentFiles.Dispose();
                _currentFiles = null;
                _currentDir = null;

                if (_includeSubdirectories && finishedDir is not null && !token.IsCancellationRequested)
                {
                    try
                    {
                        foreach (var sub in finishedDir.EnumerateDirectories())
                        {
                            if (token.IsCancellationRequested) break;
                            if (IpgShellDecryptor.IsSkippedDirectoryName(sub.Name)) continue;
                            try
                            {
                                if ((sub.Attributes & FileAttributes.ReparsePoint) != 0) continue;
                                _pendingDirs.Push(sub);
                            }
                            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
                        }
                    }
                    catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
                }
                continue;
            }

            if (currentFile is null) continue;
            try
            {
                if (IpgShellDecryptor.IsTemporaryOfficeLockFile(currentFile.FullName)) continue;
                if (_effectiveSince is { } cutoff &&
                    currentFile.LastWriteTimeUtc < cutoff &&
                    currentFile.CreationTimeUtc < cutoff)
                {
                    skippedDelta++;
                    continue;
                }
                files.Add(currentFile.FullName);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }

        if (_currentFiles is null && _pendingDirs.Count == 0)
            _done = true;

        return new IpgFileBatchResult(files.ToArray(), skippedDelta, HasMore: !_done, IncrementalApplied: _incrementalApplied);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _done = true;
        _currentFiles?.Dispose();
        _currentFiles = null;
        _currentDir = null;
        _pendingDirs.Clear();
    }
}
