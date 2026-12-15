// SPDX-License-Identifier: MPL-2.0
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace EasLoginHelper;

internal enum IpgTerminalDialogKind
{
    None,
    Success,
    NoValidFile,
    Failure
}

internal sealed record IpgTerminalDialog(long Sequence, IpgTerminalDialogKind Kind, string Title, string Text);

internal sealed class IpgSilentDecryptScope : IDisposable
{
    private readonly bool _enabled;
    private readonly Stopwatch _sw = Stopwatch.StartNew();
    private IpgPopupSuppressor? _suppressor;
    private bool _disposed;

    internal IpgSilentDecryptScope(bool enabled)
    {
        _enabled = enabled;
    }

    internal Stopwatch Clock => _sw;
    internal int DismissedCount => _suppressor?.DismissedCount ?? 0;
    internal int MutedSessionCount => _suppressor?.MutedSessionCount ?? 0;
    internal bool BeepSuppressed => _suppressor?.BeepSuppressed ?? false;
    internal long TerminalSequence => _suppressor?.TerminalSequence ?? 0;
    internal IpgTerminalDialog? GetTerminalDialogAfter(long sequence) => _suppressor?.GetTerminalDialogAfter(sequence);
    internal bool HasVisibleIpgDialog() => _suppressor?.HasVisibleIpgDialog() ?? false;

    internal void EnsureActivated()
    {
        if (_disposed || _suppressor is not null) return;
        IpgSilentTrace.WriteScoped(_sw, "Scope", $"Activate start (elevated={Diagnostics.IsElevated()}, pid={Environment.ProcessId}, silent={_enabled})");
        _suppressor = new IpgPopupSuppressor(_sw, _enabled);
        IpgSilentTrace.WriteScoped(_sw, "Scope",
            $"Activate ready (mutedSessions={_suppressor.MutedSessionCount}, beepSuppressed={_suppressor.BeepSuppressed})");
    }

    internal void WaitForPopupAfterDecrypt(int expectedDismissals, int maxMilliseconds, CancellationToken token)
    {
        if (!_enabled || _disposed || _suppressor is null) return;
        IpgSilentTrace.WriteScoped(_sw, "Scope",
            $"WaitForPopup start (currentDismissals={DismissedCount}, expected={expectedDismissals}, maxMs={maxMilliseconds})");
        _suppressor.WaitForDismissalCount(expectedDismissals, maxMilliseconds, token);
        IpgSilentTrace.WriteScoped(_sw, "Scope",
            $"WaitForPopup end (currentDismissals={DismissedCount})");
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        if (_suppressor is not null)
        {
            IpgSilentTrace.WriteScoped(_sw, "Scope", $"Dispose start (totalDismissals={_suppressor.DismissedCount})");
            _suppressor.Dispose();
            _suppressor = null;
            IpgSilentTrace.WriteScoped(_sw, "Scope", "Dispose complete");
        }
    }
}

internal sealed class IpgPopupSuppressor : IDisposable
{
    private const uint EventSystemForeground = 0x0003;
    private const uint EventSystemDialogStart = 0x0010;
    private const uint EventObjectCreate = 0x8000;
    private const uint EventObjectShow = 0x8002;
    private const uint WinEventOutOfContext = 0x0000;
    private const int ObjidWindow = 0;
    private const int ChildidSelf = 0;

    private const uint WmGetText = 0x000D;
    private const uint WmClose = 0x0010;
    private const uint WmQuit = 0x0012;
    private const uint WmCommand = 0x0111;
    private const uint WmTimer = 0x0113;
    private const uint BmClick = 0x00F5;
    private const uint SmtoAbortIfHung = 0x0002;

    private const int SwHide = 0;
    private const int GwlExStyle = -20;
    private const long WsExTopMost = 0x00000008L;
    private const long WsExToolWindow = 0x00000080L;
    private const long WsExLayered = 0x00080000L;
    private const long WsExNoActivate = 0x08000000L;
    private const uint LwaAlpha = 0x00000002;
    private const uint SwpNoSize = 0x0001;
    private const uint SwpNoZOrder = 0x0004;
    private const uint SwpNoActivate = 0x0010;
    private const uint SwpHideWindow = 0x0080;
    private static readonly IntPtr HwndBottom = new(1);

    private readonly Stopwatch _sw;
    private readonly bool _suppressUi;
    private readonly ManualResetEventSlim _ready = new(false);
    private readonly ConcurrentDictionary<uint, (bool IsIpg, string Name)> _pidInfoCache = new();
    private readonly Dictionary<IntPtr, (long OriginalExStyle, RECT OriginalRect, long CloakedAtTick)> _cloaked = new();
    private readonly ConcurrentDictionary<IntPtr, (long DismissedAtTick, bool RetriedClose)> _closingDismissed = new();
    private readonly HashSet<IntPtr> _dismissedWindows = [];
    private readonly HashSet<IntPtr> _knownPreexistingWindows = [];
    private readonly HashSet<IntPtr> _loggedCandidates = [];
    private readonly HashSet<IntPtr> _terminalWindows = [];
    private readonly object _terminalLock = new();
    private readonly Thread _hookThread;
    private SystemSoundsMuteScope? _audioScope;
    private IpgTerminalDialog? _lastTerminalDialog;
    private IntPtr _previousForeground;
    private uint _hookThreadId;
    private long _terminalSequence;
    private int _dismissedCount;
    private int _mutedSessionCount;
    private volatile bool _beepSuppressed;
    private volatile bool _stopping;
    private bool _disposed;

    internal int DismissedCount => Volatile.Read(ref _dismissedCount);
    internal int MutedSessionCount => Volatile.Read(ref _mutedSessionCount);
    internal bool BeepSuppressed => _beepSuppressed;
    internal long TerminalSequence { get { lock (_terminalLock) return _terminalSequence; } }

    internal IpgTerminalDialog? GetTerminalDialogAfter(long sequence)
    {
        lock (_terminalLock)
            return _lastTerminalDialog is { } dialog && dialog.Sequence > sequence ? dialog : null;
    }

    internal IpgPopupSuppressor(Stopwatch? sw = null, bool suppressUi = true)
    {
        _sw = sw ?? Stopwatch.StartNew();
        _suppressUi = suppressUi;
        _hookThread = new Thread(HookLoop)
        {
            IsBackground = true,
            Priority = ThreadPriority.Highest,
            Name = "IPG Silent Suppressor"
        };
        _hookThread.SetApartmentState(ApartmentState.STA);
        _hookThread.Start();
        _ready.Wait(1500);
    }

    internal void WaitForDismissalCount(int targetCount, int maxMilliseconds, CancellationToken token = default)
    {
        var until = Environment.TickCount64 + Math.Max(0, maxMilliseconds);
        while (DismissedCount < targetCount && Environment.TickCount64 < until && !token.IsCancellationRequested && !_stopping)
        {
            Thread.Sleep(15);
        }

        // Wait briefly for dismissed modal dialogs to actually finish closing so sdhelper2.exe is ready
        // for the next file in batch decryption.
        var closeUntil = Math.Min(until + 250, Environment.TickCount64 + 350);
        while (HasOpenDismissedWindow() && Environment.TickCount64 < closeUntil && !token.IsCancellationRequested && !_stopping)
        {
            Thread.Sleep(15);
        }
    }

    internal bool HasVisibleIpgDialog()
    {
        if (_stopping || _disposed) return false;
        var found = false;
        try
        {
            EnumWindows((hwnd, _) =>
            {
                if (!IsWindowVisible(hwnd) || _closingDismissed.ContainsKey(hwnd)) return true;
                if (!string.Equals(ReadClassName(hwnd), "#32770", StringComparison.Ordinal)) return true;
                GetWindowThreadProcessId(hwnd, out var pid);
                var (isIpg, _) = GetProcessInfo(pid);
                if (!isIpg) return true;
                found = true;
                return false;
            }, IntPtr.Zero);
        }
        catch (Exception) { }
        return found;
    }

    private bool HasOpenDismissedWindow()
    {
        foreach (var hwnd in _closingDismissed.Keys)
        {
            if (IsWindow(hwnd) && IsWindowVisible(hwnd))
                return true;
        }
        return false;
    }

    private void HookLoop()
    {
        _hookThreadId = GetCurrentThreadId();
        PeekMessageW(out _, IntPtr.Zero, 0, 0, 0);

        using var audioScope = _suppressUi ? new SystemSoundsMuteScope(_sw) : null;
        _audioScope = audioScope;
        _mutedSessionCount = audioScope?.MutedSessionCount ?? 0;
        _beepSuppressed = audioScope?.BeepSuppressed ?? false;

        _previousForeground = GetForegroundWindow();
        PrewarmIpgProcessesAndWindows();

        WinEventDelegate callback = OnWinEvent;
        var createShowHook = SetWinEventHook(EventObjectCreate, EventObjectShow, IntPtr.Zero, callback, 0, 0, WinEventOutOfContext);
        var dialogHook = SetWinEventHook(EventSystemDialogStart, EventSystemDialogStart, IntPtr.Zero, callback, 0, 0, WinEventOutOfContext);
        var fgHook = SetWinEventHook(EventSystemForeground, EventSystemForeground, IntPtr.Zero, callback, 0, 0, WinEventOutOfContext);
        var timer = SetTimer(IntPtr.Zero, IntPtr.Zero, 40, IntPtr.Zero);
        IpgSilentTrace.WriteScoped(_sw, "Hook",
            $"Armed tid={_hookThreadId} preexisting={_knownPreexistingWindows.Count} hooks=(createShow={createShowHook != IntPtr.Zero}, dialog={dialogHook != IntPtr.Zero}, fg={fgHook != IntPtr.Zero}, timer={timer != IntPtr.Zero})");
        _ready.Set();

        try
        {
            while (!_stopping && GetMessageW(out var msg, IntPtr.Zero, 0, 0) > 0)
            {
                if (msg.message == WmTimer)
                    SweepAllWindows();
                TranslateMessage(ref msg);
                DispatchMessageW(ref msg);
            }
        }
        finally
        {
            if (timer != IntPtr.Zero) KillTimer(IntPtr.Zero, timer);
            if (fgHook != IntPtr.Zero) UnhookWinEvent(fgHook);
            if (dialogHook != IntPtr.Zero) UnhookWinEvent(dialogHook);
            if (createShowHook != IntPtr.Zero) UnhookWinEvent(createShowHook);
            UncloakAllRemaining();
            audioScope?.LogActiveAudioSnapshot("PreDispose");
            if (DismissedCount > 0 && audioScope is not null)
                audioScope.WaitUntilSystemSoundsQuiet(1600);
            _audioScope = null;
            GC.KeepAlive(callback);
        }
    }

    private void OnWinEvent(IntPtr hWinEventHook, uint eventType, IntPtr hwnd, int idObject, int idChild,
        uint dwEventThread, uint dwmsEventTime)
    {
        if (_stopping || hwnd == IntPtr.Zero || idObject != ObjidWindow || idChild != ChildidSelf) return;
        try
        {
            var eventName = eventType switch
            {
                EventObjectCreate => "CREATE",
                EventObjectShow => "SHOW",
                EventSystemDialogStart => "DIALOGSTART",
                EventSystemForeground => "FOREGROUND",
                _ => $"0x{eventType:X4}"
            };

            if (eventType == EventObjectCreate)
            {
                MaybeCloakOnCreate(hwnd, eventName);
            }
            else if (eventType is EventObjectShow or EventSystemDialogStart or EventSystemForeground)
            {
                MaybeCloakOnCreate(hwnd, eventName);
                InspectAndHandleWindow(hwnd, eventName);
            }
        }
        catch (Exception e)
        {
            IpgSilentTrace.WriteScoped(_sw, "HookErr", e.GetType().Name + ": " + e.Message);
        }
    }

    private void PrewarmIpgProcessesAndWindows()
    {
        try
        {
            foreach (var name in new[] { "sdhelper2", "osdhelper2", "SDGuarder64", "SDGuarder", "sdconsole", "osdconsole" })
            {
                var procs = Process.GetProcessesByName(name);
                try
                {
                    foreach (var p in procs)
                        _pidInfoCache[(uint)p.Id] = (true, p.ProcessName + ".exe");
                }
                finally { foreach (var p in procs) p.Dispose(); }
            }

            // Snapshot pre-existing hidden windows of IP-Guard helpers (e.g. SDHELPERMAINDLG, 扫描文件)
            // so the sweep timer never calls SendMessageTimeoutW on them and never stalls WinEvent delivery.
            EnumWindows((hwnd, _) =>
            {
                if (!IsWindowVisible(hwnd))
                {
                    GetWindowThreadProcessId(hwnd, out var pid);
                    if (_pidInfoCache.TryGetValue(pid, out var info) && info.IsIpg)
                        _knownPreexistingWindows.Add(hwnd);
                }
                return true;
            }, IntPtr.Zero);
        }
        catch (Exception) { }
    }

    private void MaybeCloakOnCreate(IntPtr hwnd, string sourceEvent)
    {
        if (!_suppressUi) return;
        if (!IsWindow(hwnd) || _cloaked.ContainsKey(hwnd) || _dismissedWindows.Contains(hwnd)) return;
        if (_knownPreexistingWindows.Contains(hwnd))
        {
            if (!IsWindowVisible(hwnd)) return;
            _knownPreexistingWindows.Remove(hwnd);
        }
        if (!IsLikelyIpgDialogCandidate(hwnd, out var pid, out var procName, out var className)) return;

        // Zero SendMessage calls before cloaking so the dialog is hidden before DWM renders its first frame.
        var wasVisible = IsWindowVisible(hwnd);
        GetWindowRect(hwnd, out var origRect);
        var origStyle = GetWindowLongPtr(hwnd, GwlExStyle).ToInt64();
        var cloakedStyle = (origStyle | WsExLayered | WsExToolWindow | WsExNoActivate) & ~WsExTopMost;
        SetLastError(0);
        var setStyleResult = SetWindowLongPtr(hwnd, GwlExStyle, new IntPtr(cloakedStyle));
        var setStyleErr = Marshal.GetLastWin32Error();
        var setAlphaOk = SetLayeredWindowAttributes(hwnd, 0, 0, LwaAlpha);
        var setAlphaErr = setAlphaOk ? 0 : Marshal.GetLastWin32Error();
        var emptyRgn = CreateRectRgn(0, 0, 0, 0);
        var rgnOk = emptyRgn != IntPtr.Zero && SetWindowRgn(hwnd, emptyRgn, false) != 0;
        if (!rgnOk && emptyRgn != IntPtr.Zero) DeleteObject(emptyRgn);
        var setPosOk = SetWindowPos(hwnd, HwndBottom, -32000, -32000, 0, 0, SwpNoSize | SwpNoActivate | SwpHideWindow);
        var setPosErr = setPosOk ? 0 : Marshal.GetLastWin32Error();
        _cloaked[hwnd] = (origStyle, origRect, Environment.TickCount64);

        IpgSilentTrace.WriteScoped(_sw, "Cloak",
            $"ev={sourceEvent} hwnd=0x{hwnd.ToInt64():X} pid={pid}({procName}) cls='{className}' " +
            $"wasVis={wasVisible} origEx=0x{origStyle:X} styleRes=0x{setStyleResult.ToInt64():X}(err={setStyleErr}) " +
            $"alphaOk={setAlphaOk}(err={setAlphaErr}) rgnOk={rgnOk} posOk={setPosOk}(err={setPosErr})");
    }

    private void SweepAllWindows()
    {
        // Prune destroyed HWNDs so Windows handle recycling cannot ignore newly created dialogs.
        _dismissedWindows.RemoveWhere(h => !IsWindow(h));
        _terminalWindows.RemoveWhere(h => !IsWindow(h));
        _loggedCandidates.RemoveWhere(h => !IsWindow(h));
        _knownPreexistingWindows.RemoveWhere(h => !IsWindow(h));

        var now = Environment.TickCount64;
        foreach (var pair in _closingDismissed.ToArray())
        {
            if (!IsWindow(pair.Key) || !IsWindowVisible(pair.Key))
            {
                _closingDismissed.TryRemove(pair.Key, out _);
            }
            else if (!pair.Value.RetriedClose && now - pair.Value.DismissedAtTick >= 120)
            {
                _closingDismissed[pair.Key] = (pair.Value.DismissedAtTick, true);
                PostMessageW(pair.Key, WmClose, IntPtr.Zero, IntPtr.Zero);
            }
        }

        // Only inspect already-cloaked windows and currently visible #32770 dialogs.
        // Never send cross-process WM_GETTEXT to invisible helper windows (avoids 200-300ms hook stalls).
        foreach (var cloakedHwnd in _cloaked.Keys.ToArray())
        {
            try { InspectAndHandleWindow(cloakedHwnd, "SWEEP_CLOAKED"); }
            catch (Exception) { }
        }

        EnumWindows((hwnd, _) =>
        {
            try
            {
                if (_dismissedWindows.Contains(hwnd) || _cloaked.ContainsKey(hwnd))
                    return true;
                if (!IsWindowVisible(hwnd))
                    return true;
                _knownPreexistingWindows.Remove(hwnd);
                if (!string.Equals(ReadClassName(hwnd), "#32770", StringComparison.Ordinal))
                    return true;
                MaybeCloakOnCreate(hwnd, "SWEEP");
                InspectAndHandleWindow(hwnd, "SWEEP");
            }
            catch (Exception) { }
            return true;
        }, IntPtr.Zero);

        now = Environment.TickCount64;
        foreach (var pair in _cloaked.ToArray())
        {
            if (!IsWindow(pair.Key))
            {
                _cloaked.Remove(pair.Key);
            }
            else if (now - pair.Value.CloakedAtTick > 650)
            {
                IpgSilentTrace.WriteScoped(_sw, "Uncloak", $"Timeout 650ms hwnd=0x{pair.Key.ToInt64():X} -> restoring visibility");
                UncloakWindow(pair.Key, pair.Value.OriginalExStyle, pair.Value.OriginalRect);
                _cloaked.Remove(pair.Key);
            }
        }
    }

    private void InspectAndHandleWindow(IntPtr hwnd, string sourceEvent)
    {
        if (!IsWindow(hwnd) || _dismissedWindows.Contains(hwnd)) return;
        if (_knownPreexistingWindows.Contains(hwnd))
        {
            if (!IsWindowVisible(hwnd)) return;
            _knownPreexistingWindows.Remove(hwnd);
        }

        var className = ReadClassName(hwnd);
        if (!string.Equals(className, "#32770", StringComparison.Ordinal)) return;

        GetWindowThreadProcessId(hwnd, out var pid);
        var (isIpgProc, procName) = GetProcessInfo(pid);
        var isCloaked = _cloaked.TryGetValue(hwnd, out var cloakInfo);
        if (!isCloaked && !isIpgProc)
        {
            var quickTitle = ReadWindowText(hwnd);
            if (!IsCandidateTitle(quickTitle)) return;
        }
        var title = ReadWindowText(hwnd);
        if (!isCloaked && !isIpgProc && !IsCandidateTitle(title)) return;

        var childTexts = new List<string>();
        IntPtr okButton = IntPtr.Zero;

        EnumChildWindows(hwnd, (child, _) =>
        {
            var text = ReadWindowText(child);
            if (text.Length > 0) childTexts.Add(text);

            var childClass = ReadClassName(child);
            if (okButton == IntPtr.Zero && childClass.Contains("Button", StringComparison.OrdinalIgnoreCase))
            {
                var clean = text.Replace("&", "", StringComparison.Ordinal).Trim();
                if (clean.Equals("确定", StringComparison.Ordinal) ||
                    clean.Equals("確定", StringComparison.Ordinal) ||
                    clean.Equals("OK", StringComparison.OrdinalIgnoreCase) ||
                    GetDlgCtrlID(child) == 1)
                {
                    okButton = child;
                }
            }
            return true;
        }, IntPtr.Zero);

        var isVisible = IsWindowVisible(hwnd);
        var matched = MatchesCompletionDialog(className, title, childTexts);
        var terminalKind = ClassifyTerminalDialog(className, title, childTexts);

        if ((isIpgProc || isCloaked || matched) && _loggedCandidates.Add(hwnd))
        {
            var preview = string.Join(" | ", childTexts.Select(t => IpgSilentTrace.Truncate(t, 40)));
            IpgSilentTrace.WriteScoped(_sw, "InspectWin",
                $"ev={sourceEvent} hwnd=0x{hwnd.ToInt64():X} pid={pid}({procName}) isIpg={isIpgProc} vis={isVisible} cloaked={isCloaked} " +
                $"cls='{className}' title='{IpgSilentTrace.Truncate(title, 40)}' okBtn=0x{okButton.ToInt64():X} matched={matched} kids=[{preview}]");
        }

        if (terminalKind != IpgTerminalDialogKind.None && _terminalWindows.Add(hwnd))
        {
            var content = string.Join(" | ", childTexts.Where(t => !IsButtonLabelOnly(t)));
            IpgTerminalDialog dialog;
            lock (_terminalLock)
            {
                dialog = new IpgTerminalDialog(++_terminalSequence, terminalKind, title, IpgSilentTrace.Truncate(content, 500));
                _lastTerminalDialog = dialog;
            }
            IpgSilentTrace.WriteScoped(_sw, "Terminal",
                $"seq={dialog.Sequence} kind={dialog.Kind} title='{IpgSilentTrace.Truncate(title, 40)}' text='{IpgSilentTrace.Truncate(dialog.Text, 120)}'");
        }

        if (_suppressUi && terminalKind != IpgTerminalDialogKind.None)
        {
            if (!isCloaked)
            {
                var origStyle = GetWindowLongPtr(hwnd, GwlExStyle).ToInt64();
                SetWindowLongPtr(hwnd, GwlExStyle, new IntPtr((origStyle | WsExLayered | WsExToolWindow | WsExNoActivate) & ~WsExTopMost));
                SetLayeredWindowAttributes(hwnd, 0, 0, LwaAlpha);
                var emptyRgn = CreateRectRgn(0, 0, 0, 0);
                if (emptyRgn != IntPtr.Zero && SetWindowRgn(hwnd, emptyRgn, false) == 0) DeleteObject(emptyRgn);
                SetWindowPos(hwnd, HwndBottom, -32000, -32000, 0, 0, SwpNoSize | SwpNoActivate | SwpHideWindow);
            }
            var hideOk = ShowWindow(hwnd, SwHide);
            bool post1, post2;
            int err1 = 0, err2 = 0;
            if (okButton != IntPtr.Zero)
            {
                post1 = PostMessageW(okButton, BmClick, IntPtr.Zero, IntPtr.Zero);
                if (!post1) err1 = Marshal.GetLastWin32Error();
                post2 = PostMessageW(hwnd, WmCommand, (IntPtr)1, okButton);
                if (!post2) err2 = Marshal.GetLastWin32Error();
            }
            else
            {
                post1 = PostMessageW(hwnd, WmCommand, (IntPtr)1, IntPtr.Zero);
                if (!post1) err1 = Marshal.GetLastWin32Error();
                post2 = PostMessageW(hwnd, WmClose, IntPtr.Zero, IntPtr.Zero);
                if (!post2) err2 = Marshal.GetLastWin32Error();
            }
            if (_previousForeground != IntPtr.Zero && _previousForeground != hwnd && IsWindow(_previousForeground) && GetForegroundWindow() == hwnd)
                SetForegroundWindow(_previousForeground);
            _cloaked.Remove(hwnd);
            _dismissedWindows.Add(hwnd);
            _closingDismissed[hwnd] = (Environment.TickCount64, false);
            var total = Interlocked.Increment(ref _dismissedCount);
            IpgSilentTrace.WriteScoped(_sw, "Dismiss",
                $"ev={sourceEvent} hwnd=0x{hwnd.ToInt64():X} pid={pid}({procName}) wasVis={isVisible} wasCloaked={isCloaked} kind={terminalKind} " +
                $"hideOk={hideOk} post1={post1}(err={err1}) post2={post2}(err={err2}) totalDismissed={total}");
            _audioScope?.LogActiveAudioSnapshot("OnDismiss");
            return;
        }

        if (isCloaked && childTexts.Any(t => !IsButtonLabelOnly(t)))
        {
            var preview = string.Join(" | ", childTexts.Select(t => IpgSilentTrace.Truncate(t, 40)));
            IpgSilentTrace.WriteScoped(_sw, "Uncloak",
                $"Non-terminal dialog hwnd=0x{hwnd.ToInt64():X} title='{IpgSilentTrace.Truncate(title, 40)}' kids=[{preview}] -> restoring");
            UncloakWindow(hwnd, cloakInfo.OriginalExStyle, cloakInfo.OriginalRect);
            _cloaked.Remove(hwnd);
        }
    }

    internal static IpgTerminalDialogKind ClassifyTerminalDialog(string className, string title, IEnumerable<string> childTexts)
    {
        if (className.StartsWith("WindowsForms10.", StringComparison.OrdinalIgnoreCase)) return IpgTerminalDialogKind.None;
        var texts = childTexts.Select(t => t.Trim()).Where(t => t.Length > 0).ToArray();
        if (texts.Any(t => t.Contains("没有合法的文件", StringComparison.Ordinal) ||
            t.Contains("没有需要解密", StringComparison.Ordinal) ||
            t.Contains("No valid file", StringComparison.OrdinalIgnoreCase)))
            return IpgTerminalDialogKind.NoValidFile;

        if (texts.Any(t => t.Contains("失败", StringComparison.Ordinal) ||
            t.Contains("错误", StringComparison.Ordinal) ||
            t.Contains("无法", StringComparison.Ordinal) ||
            t.Contains("占用", StringComparison.Ordinal) ||
            t.Contains("权限", StringComparison.Ordinal) ||
            t.Contains("fail", StringComparison.OrdinalIgnoreCase) ||
            t.Contains("error", StringComparison.OrdinalIgnoreCase)))
            return IpgTerminalDialogKind.Failure;

        return MatchesCompletionDialog(className, title, texts)
            ? IpgTerminalDialogKind.Success
            : IpgTerminalDialogKind.None;
    }

    private bool IsLikelyIpgDialogCandidate(IntPtr hwnd, out uint pid, out string procName, out string className)
    {
        className = ReadClassName(hwnd);
        pid = 0;
        procName = "";
        // Only standard Win32 dialogs (#32770) can be IP-Guard completion popups;
        // skipping Button/Static/IME/Tooltip/Adapter windows keeps CREATE handling under 0.05ms.
        if (!string.Equals(className, "#32770", StringComparison.Ordinal)) return false;

        GetWindowThreadProcessId(hwnd, out pid);
        var info = GetProcessInfo(pid);
        procName = info.Name;
        if (info.IsIpg) return true;

        var title = ReadWindowText(hwnd);
        return IsCandidateTitle(title);
    }

    private (bool IsIpg, string Name) GetProcessInfo(uint pid) => _pidInfoCache.GetOrAdd(pid, static id =>
    {
        if (id == 0) return (false, "Idle");
        try
        {
            using var handle = OpenProcess(0x1000 /* PROCESS_QUERY_LIMITED_INFORMATION */, false, id);
            if (handle.IsInvalid) return (false, $"OpenErr:{Marshal.GetLastWin32Error()}");
            var sb = new StringBuilder(512);
            var size = sb.Capacity;
            if (!QueryFullProcessImageNameW(handle, 0, sb, ref size)) return (false, $"QueryErr:{Marshal.GetLastWin32Error()}");
            var name = Path.GetFileName(sb.ToString(0, size));
            return (IsIpgHelperProcessName(name), name);
        }
        catch (Exception e) { return (false, e.GetType().Name); }
    });

    internal static bool IsIpgHelperProcessName(string? fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName)) return false;
        return fileName.Equals("sdhelper2.exe", StringComparison.OrdinalIgnoreCase) ||
            fileName.Equals("osdhelper2.exe", StringComparison.OrdinalIgnoreCase) ||
            fileName.Equals("sdguarder64.exe", StringComparison.OrdinalIgnoreCase) ||
            fileName.Equals("sdguarder.exe", StringComparison.OrdinalIgnoreCase) ||
            fileName.Equals("sdconsole.exe", StringComparison.OrdinalIgnoreCase) ||
            fileName.Equals("osdconsole.exe", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsButtonLabelOnly(string text)
    {
        var clean = text.Replace("&", "", StringComparison.Ordinal).Trim();
        return clean.Length == 0 ||
            clean.Equals("确定", StringComparison.Ordinal) ||
            clean.Equals("確定", StringComparison.Ordinal) ||
            clean.Equals("取消", StringComparison.Ordinal) ||
            clean.Equals("OK", StringComparison.OrdinalIgnoreCase) ||
            clean.Equals("Cancel", StringComparison.OrdinalIgnoreCase);
    }

    private static void UncloakWindow(IntPtr hwnd, long originalExStyle, RECT originalRect)
    {
        if (!IsWindow(hwnd)) return;
        SetWindowRgn(hwnd, IntPtr.Zero, true);
        SetLayeredWindowAttributes(hwnd, 0, 255, LwaAlpha);
        SetWindowLongPtr(hwnd, GwlExStyle, new IntPtr(originalExStyle));
        if (originalRect.Right > originalRect.Left && originalRect.Bottom > originalRect.Top)
            SetWindowPos(hwnd, IntPtr.Zero, originalRect.Left, originalRect.Top, 0, 0, SwpNoSize | SwpNoZOrder | SwpNoActivate);
    }

    private void UncloakAllRemaining()
    {
        foreach (var pair in _cloaked)
            UncloakWindow(pair.Key, pair.Value.OriginalExStyle, pair.Value.OriginalRect);
        _cloaked.Clear();
    }

    private static bool IsCandidateTitle(string title)
    {
        var normalizedTitle = title.Trim();
        return normalizedTitle.Equals("信息", StringComparison.Ordinal) ||
            normalizedTitle.Equals("提示", StringComparison.Ordinal) ||
            normalizedTitle.Equals("訊息", StringComparison.Ordinal) ||
            normalizedTitle.Equals("Information", StringComparison.OrdinalIgnoreCase) ||
            normalizedTitle.Equals("Notice", StringComparison.OrdinalIgnoreCase) ||
            normalizedTitle.Equals("文档加密系统", StringComparison.Ordinal) ||
            normalizedTitle.Equals("Encrypted File System", StringComparison.OrdinalIgnoreCase) ||
            normalizedTitle.Contains("IP-guard", StringComparison.OrdinalIgnoreCase);
    }

    internal static bool MatchesCompletionDialog(string className, string title, IEnumerable<string> childTexts)
    {
        if (className.StartsWith("WindowsForms10.", StringComparison.OrdinalIgnoreCase)) return false;
        if (!IsCandidateTitle(title)) return false;

        foreach (var raw in childTexts)
        {
            var text = raw.Trim();
            if (text.Contains("失败", StringComparison.Ordinal) ||
                text.Contains("错误", StringComparison.Ordinal) ||
                text.Contains("无法", StringComparison.Ordinal) ||
                text.Contains("占用", StringComparison.Ordinal) ||
                text.Contains("权限", StringComparison.Ordinal) ||
                text.Contains("fail", StringComparison.OrdinalIgnoreCase) ||
                text.Contains("error", StringComparison.OrdinalIgnoreCase))
                continue;

            if (text.Contains("解密文件完成", StringComparison.Ordinal) ||
                text.Contains("解密檔案完成", StringComparison.Ordinal) ||
                text.Contains("解密成功", StringComparison.Ordinal) ||
                text.Contains("解密完成", StringComparison.Ordinal) ||
                text.Contains("Decrypt file complete", StringComparison.OrdinalIgnoreCase) ||
                text.Contains("Decryption complete", StringComparison.OrdinalIgnoreCase) ||
                text.Contains("Decrypt complete", StringComparison.OrdinalIgnoreCase) ||
                text.Contains("Decrypt succeeded", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }
        return false;
    }

    private static string ReadClassName(IntPtr hwnd)
    {
        var sb = new StringBuilder(64);
        var len = GetClassNameW(hwnd, sb, sb.Capacity);
        return len > 0 ? sb.ToString(0, len) : "";
    }

    private static string ReadWindowText(IntPtr hwnd)
    {
        var sb = new StringBuilder(256);
        if (SendMessageTimeoutW(hwnd, WmGetText, (UIntPtr)sb.Capacity, sb, SmtoAbortIfHung, 60, out var copied) != IntPtr.Zero && copied != IntPtr.Zero)
            return sb.ToString();
        return "";
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _stopping = true;
        if (_hookThreadId != 0) PostThreadMessageW(_hookThreadId, WmQuit, IntPtr.Zero, IntPtr.Zero);
        _hookThread.Join(2500);
        _ready.Dispose();
    }

    private delegate void WinEventDelegate(IntPtr hWinEventHook, uint eventType, IntPtr hwnd, int idObject, int idChild,
        uint dwEventThread, uint dwmsEventTime);
    private delegate bool EnumWindowsProc(IntPtr hwnd, IntPtr lParam);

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

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT
    {
        public int Left, Top, Right, Bottom;
    }

    [DllImport("kernel32.dll")]
    private static extern uint GetCurrentThreadId();

    [DllImport("kernel32.dll")]
    private static extern void SetLastError(uint dwErrCode);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern SafeProcessHandle OpenProcess(uint access, [MarshalAs(UnmanagedType.Bool)] bool inherit, uint pid);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool QueryFullProcessImageNameW(SafeProcessHandle process, uint flags, StringBuilder path, ref int size);

    [DllImport("user32.dll")]
    private static extern IntPtr SetWinEventHook(uint eventMin, uint eventMax, IntPtr hmodWinEventProc,
        WinEventDelegate lpfnWinEventProc, uint idProcess, uint idThread, uint dwFlags);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UnhookWinEvent(IntPtr hWinEventHook);

    [DllImport("user32.dll")]
    private static extern IntPtr SetTimer(IntPtr hWnd, IntPtr nIDEvent, uint uElapse, IntPtr lpTimerFunc);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool KillTimer(IntPtr hWnd, IntPtr uIDEvent);

    [DllImport("user32.dll")]
    private static extern int GetMessageW(out MSG lpMsg, IntPtr hWnd, uint wMsgFilterMin, uint wMsgFilterMax);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool PeekMessageW(out MSG lpMsg, IntPtr hWnd, uint wMsgFilterMin, uint wMsgFilterMax, uint wRemoveMsg);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool TranslateMessage(ref MSG lpMsg);

    [DllImport("user32.dll")]
    private static extern IntPtr DispatchMessageW(ref MSG lpMsg);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool PostThreadMessageW(uint idThread, uint msg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EnumChildWindows(IntPtr hwndParent, EnumWindowsProc lpEnumFunc, IntPtr lParam);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsWindow(IntPtr hwnd);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsWindowVisible(IntPtr hwnd);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint processId);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassNameW(IntPtr hwnd, StringBuilder lpClassName, int nMaxCount);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr SendMessageTimeoutW(IntPtr hwnd, uint msg, UIntPtr wParam, StringBuilder lParam,
        uint fuFlags, uint uTimeout, out IntPtr lpdwResult);

    [DllImport("user32.dll")]
    private static extern int GetDlgCtrlID(IntPtr hwndCtl);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ShowWindow(IntPtr hwnd, int nCmdShow);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetWindowRect(IntPtr hwnd, out RECT rect);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowPos(IntPtr hwnd, IntPtr hwndInsertAfter, int x, int y, int cx, int cy, uint flags);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW", SetLastError = true)]
    private static extern IntPtr GetWindowLongPtr(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW", SetLastError = true)]
    private static extern IntPtr SetWindowLongPtr(IntPtr hWnd, int nIndex, IntPtr dwNewLong);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetLayeredWindowAttributes(IntPtr hwnd, uint crKey, byte bAlpha, uint dwFlags);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool PostMessageW(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetForegroundWindow(IntPtr hwnd);

    [DllImport("user32.dll")]
    private static extern int SetWindowRgn(IntPtr hWnd, IntPtr hRgn, [MarshalAs(UnmanagedType.Bool)] bool bRedraw);

    [DllImport("gdi32.dll")]
    private static extern IntPtr CreateRectRgn(int x1, int y1, int x2, int y2);

    [DllImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DeleteObject(IntPtr hObject);
}

internal sealed class SystemSoundsMuteScope : IDisposable
{
    private const uint SpiGetBeep = 0x0001;
    private const uint SpiSetBeep = 0x0002;
    private const int AudioSessionStateActive = 1;

    private static readonly Guid ClsidMMDeviceEnumerator = new("BCDE0395-E52F-467C-8E3D-C4579291692E");
    private static readonly Guid IidAudioSessionManager2 = new("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F");

    private readonly Stopwatch _sw;
    private readonly List<(IAudioSessionControl2 Control, ISimpleAudioVolume Volume, bool PreviousMuted, string Label)> _muted = [];
    private readonly bool _changedBeep;
    private bool _disposed;

    internal int MutedSessionCount => _muted.Count;
    internal bool BeepSuppressed => _changedBeep;

    internal SystemSoundsMuteScope(Stopwatch? sw = null)
    {
        _sw = sw ?? Stopwatch.StartNew();
        try
        {
            var gotBeep = SystemParametersInfoGetBeep(SpiGetBeep, 0, out var beepEnabled, 0);
            if (gotBeep && beepEnabled)
            {
                var setOk = SystemParametersInfoSetBeep(SpiSetBeep, 0, IntPtr.Zero, 0);
                var err = setOk ? 0 : Marshal.GetLastWin32Error();
                _changedBeep = setOk;
                IpgSilentTrace.WriteScoped(_sw, "Audio", $"SPI_SETBEEP(FALSE) ok={setOk} err={err} (was={beepEnabled})");
            }
            else
            {
                IpgSilentTrace.WriteScoped(_sw, "Audio", $"SPI_GETBEEP got={gotBeep} enabled={beepEnabled}");
            }
        }
        catch (Exception e)
        {
            IpgSilentTrace.WriteScoped(_sw, "AudioErr", "SPI_SETBEEP: " + e.Message);
        }

        try
        {
            var type = Type.GetTypeFromCLSID(ClsidMMDeviceEnumerator, throwOnError: false);
            if (type is null) return;
            var enumerator = Activator.CreateInstance(type) as IMMDeviceEnumerator;
            if (enumerator is null) return;
            IMMDeviceCollection? collection = null;
            try
            {
                var hr = enumerator.EnumAudioEndpoints(0 /* eRender */, 1 /* DEVICE_STATE_ACTIVE */, out collection);
                if (hr == 0 && collection is not null)
                {
                    collection.GetCount(out var count);
                    IpgSilentTrace.WriteScoped(_sw, "Audio", $"Active render endpoints={count}");
                    for (uint i = 0; i < count; i++)
                    {
                        if (collection.Item(i, out var device) == 0 && device is not null)
                            MuteSystemSoundsOnDevice(i, device);
                    }
                }
                else
                {
                    IpgSilentTrace.WriteScoped(_sw, "AudioErr", $"EnumAudioEndpoints hr=0x{hr:X8}");
                }
            }
            finally
            {
                if (collection is not null && Marshal.IsComObject(collection)) Marshal.FinalReleaseComObject(collection);
                if (Marshal.IsComObject(enumerator)) Marshal.FinalReleaseComObject(enumerator);
            }
        }
        catch (Exception e) when (e is COMException or ExternalException or InvalidCastException)
        {
            IpgSilentTrace.WriteScoped(_sw, "AudioErr", e.GetType().Name + ": " + e.Message);
        }
    }

    internal void LogActiveAudioSnapshot(string phase)
    {
        try
        {
            var type = Type.GetTypeFromCLSID(ClsidMMDeviceEnumerator, throwOnError: false);
            if (type is null) return;
            var enumerator = Activator.CreateInstance(type) as IMMDeviceEnumerator;
            if (enumerator is null) return;
            IMMDeviceCollection? collection = null;
            try
            {
                if (enumerator.EnumAudioEndpoints(0, 1, out collection) != 0 || collection is null) return;
                collection.GetCount(out var count);
                var activeDescriptions = new List<string>();
                for (uint d = 0; d < count; d++)
                {
                    if (collection.Item(d, out var device) != 0 || device is null) continue;
                    object? managerObj = null;
                    IAudioSessionEnumerator? se = null;
                    try
                    {
                        var iid = IidAudioSessionManager2;
                        if (device.Activate(ref iid, 23, IntPtr.Zero, out managerObj) != 0 || managerObj is not IAudioSessionManager2 mgr) continue;
                        if (mgr.GetSessionEnumerator(out se) != 0 || se is null) continue;
                        se.GetCount(out var sc);
                        for (var i = 0; i < sc; i++)
                        {
                            if (se.GetSession(i, out var ctrl) != 0 || ctrl is null) continue;
                            try
                            {
                                ctrl.GetState(out var st);
                                var isSys = ctrl.IsSystemSoundsSession() == 0;
                                ctrl.GetProcessId(out var pid);
                                var muted = false;
                                if (ctrl is ISimpleAudioVolume vol) vol.GetMute(out muted);
                                var peak = 0f;
                                if (ctrl is IAudioMeterInformation meter) meter.GetPeakValue(out peak);
                                if (st == AudioSessionStateActive || peak > 0.0005f || isSys)
                                {
                                    var proc = isSys ? "SystemSounds" : SafeProcessName(pid);
                                    activeDescriptions.Add($"ep{d}[{i}]:{proc}(pid={pid},st={st},muted={muted},peak={peak:F3})");
                                }
                            }
                            finally { if (Marshal.IsComObject(ctrl)) Marshal.FinalReleaseComObject(ctrl); }
                        }
                    }
                    finally
                    {
                        if (se is not null && Marshal.IsComObject(se)) Marshal.FinalReleaseComObject(se);
                        if (managerObj is not null && Marshal.IsComObject(managerObj)) Marshal.FinalReleaseComObject(managerObj);
                        if (Marshal.IsComObject(device)) Marshal.FinalReleaseComObject(device);
                    }
                }
                IpgSilentTrace.WriteScoped(_sw, "AudioSnap", $"{phase}: {string.Join("; ", activeDescriptions)}");
            }
            finally
            {
                if (collection is not null && Marshal.IsComObject(collection)) Marshal.FinalReleaseComObject(collection);
                if (Marshal.IsComObject(enumerator)) Marshal.FinalReleaseComObject(enumerator);
            }
        }
        catch (Exception) { }
    }

    internal void WaitUntilSystemSoundsQuiet(int maxMilliseconds)
    {
        if (_muted.Count == 0) return;
        var until = Environment.TickCount64 + Math.Max(0, maxMilliseconds);
        Thread.Sleep(150);
        var polls = 0;
        while (Environment.TickCount64 < until)
        {
            polls++;
            var anyActive = false;
            foreach (var entry in _muted)
            {
                try
                {
                    if (entry.Control.GetState(out var state) == 0 && state == AudioSessionStateActive)
                    {
                        anyActive = true;
                        break;
                    }
                }
                catch (Exception) { }
            }
            if (!anyActive) break;
            Thread.Sleep(40);
        }
        IpgSilentTrace.WriteScoped(_sw, "Audio", $"WaitUntilQuiet done (polls={polls})");
    }

    private void MuteSystemSoundsOnDevice(uint endpointIndex, IMMDevice device)
    {
        object? managerObj = null;
        IAudioSessionEnumerator? sessionEnum = null;
        try
        {
            var iid = IidAudioSessionManager2;
            if (device.Activate(ref iid, 23 /* CLSCTX_ALL */, IntPtr.Zero, out managerObj) != 0 ||
                managerObj is not IAudioSessionManager2 manager)
                return;
            if (manager.GetSessionEnumerator(out sessionEnum) != 0 || sessionEnum is null) return;
            if (sessionEnum.GetCount(out var count) != 0) return;

            var ctx = Guid.Empty;
            for (var i = 0; i < count; i++)
            {
                if (sessionEnum.GetSession(i, out var ctrl) != 0 || ctrl is null) continue;
                var keepRef = false;
                try
                {
                    var isSystem = ctrl.IsSystemSoundsSession() == 0;
                    ctrl.GetProcessId(out var pid);
                    var procName = isSystem ? "SystemSounds" : SafeProcessName(pid);
                    var isIpgSession = !isSystem && pid != 0 && IpgPopupSuppressor.IsIpgHelperProcessName(procName + ".exe");

                    if ((isSystem || isIpgSession) && ctrl is ISimpleAudioVolume volume && volume.GetMute(out var wasMuted) == 0)
                    {
                        if (!wasMuted)
                        {
                            var hr = volume.SetMute(true, ref ctx);
                            volume.GetMute(out var afterMuted);
                            var label = $"ep{endpointIndex}[{i}]:{procName}(pid={pid})";
                            IpgSilentTrace.WriteScoped(_sw, "Audio",
                                $"Mute {label} hr=0x{hr:X8} before={wasMuted} after={afterMuted}");
                            _muted.Add((ctrl, volume, false, label));
                            keepRef = true;
                        }
                        else
                        {
                            IpgSilentTrace.WriteScoped(_sw, "Audio", $"Skip ep{endpointIndex}[{i}]:{procName} (already muted)");
                        }
                    }
                }
                finally
                {
                    if (!keepRef && Marshal.IsComObject(ctrl)) Marshal.FinalReleaseComObject(ctrl);
                }
            }
        }
        finally
        {
            if (sessionEnum is not null && Marshal.IsComObject(sessionEnum)) Marshal.FinalReleaseComObject(sessionEnum);
            if (managerObj is not null && Marshal.IsComObject(managerObj)) Marshal.FinalReleaseComObject(managerObj);
            if (Marshal.IsComObject(device)) Marshal.FinalReleaseComObject(device);
        }
    }

    private static string SafeProcessName(uint pid)
    {
        if (pid == 0) return "pid0";
        try
        {
            using var p = Process.GetProcessById((int)pid);
            return p.ProcessName;
        }
        catch (Exception) { return $"pid{pid}"; }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        var ctx = Guid.Empty;
        foreach (var (control, volume, previousMuted, label) in _muted)
        {
            try
            {
                var hr = volume.SetMute(previousMuted, ref ctx);
                IpgSilentTrace.WriteScoped(_sw, "Audio", $"Restore {label} -> {previousMuted} hr=0x{hr:X8}");
            }
            catch (Exception) { }
            finally
            {
                if (Marshal.IsComObject(control)) Marshal.FinalReleaseComObject(control);
            }
        }
        _muted.Clear();

        if (_changedBeep)
        {
            try
            {
                var ok = SystemParametersInfoSetBeep(SpiSetBeep, 1, IntPtr.Zero, 0);
                IpgSilentTrace.WriteScoped(_sw, "Audio", $"Restore SPI_SETBEEP(TRUE) ok={ok}");
            }
            catch (Exception) { }
        }
    }

    [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SystemParametersInfoGetBeep(uint uiAction, uint uiParam, [MarshalAs(UnmanagedType.Bool)] out bool pvParam, uint fWinIni);

    [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SystemParametersInfoSetBeep(uint uiAction, uint uiParam, IntPtr pvParam, uint fWinIni);

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceEnumerator
    {
        [PreserveSig] int EnumAudioEndpoints(int dataFlow, int dwStateMask, out IMMDeviceCollection ppDevices);
        [PreserveSig] int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice ppEndpoint);
    }

    [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceCollection
    {
        [PreserveSig] int GetCount(out uint pcDevices);
        [PreserveSig] int Item(uint nDevice, out IMMDevice ppDevice);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDevice
    {
        [PreserveSig] int Activate(ref Guid iid, int dwClsCtx, IntPtr pActivationParams, [MarshalAs(UnmanagedType.IUnknown)] out object ppInterface);
    }

    [ComImport, Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioSessionManager2
    {
        [PreserveSig] int GetAudioSessionControl(IntPtr audioSessionGuid, int streamFlags, out IntPtr sessionControl);
        [PreserveSig] int GetSimpleAudioVolume(IntPtr audioSessionGuid, int streamFlags, out IntPtr audioVolume);
        [PreserveSig] int GetSessionEnumerator(out IAudioSessionEnumerator sessionEnum);
    }

    [ComImport, Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioSessionEnumerator
    {
        [PreserveSig] int GetCount(out int sessionCount);
        [PreserveSig] int GetSession(int sessionIndex, out IAudioSessionControl2 session);
    }

    [ComImport, Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioSessionControl2
    {
        [PreserveSig] int GetState(out int retVal);
        [PreserveSig] int GetDisplayName([MarshalAs(UnmanagedType.LPWStr)] out string retVal);
        [PreserveSig] int SetDisplayName([MarshalAs(UnmanagedType.LPWStr)] string value, ref Guid eventContext);
        [PreserveSig] int GetIconPath([MarshalAs(UnmanagedType.LPWStr)] out string retVal);
        [PreserveSig] int SetIconPath([MarshalAs(UnmanagedType.LPWStr)] string value, ref Guid eventContext);
        [PreserveSig] int GetGroupingParam(out Guid retVal);
        [PreserveSig] int SetGroupingParam(ref Guid @override, ref Guid eventContext);
        [PreserveSig] int RegisterAudioSessionNotification(IntPtr newNotifications);
        [PreserveSig] int UnregisterAudioSessionNotification(IntPtr newNotifications);
        [PreserveSig] int GetSessionIdentifier([MarshalAs(UnmanagedType.LPWStr)] out string retVal);
        [PreserveSig] int GetSessionInstanceIdentifier([MarshalAs(UnmanagedType.LPWStr)] out string retVal);
        [PreserveSig] int GetProcessId(out uint retVal);
        [PreserveSig] int IsSystemSoundsSession();
        [PreserveSig] int SetDuckingPreference([MarshalAs(UnmanagedType.Bool)] bool optOut);
    }

    [ComImport, Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ISimpleAudioVolume
    {
        [PreserveSig] int SetMasterVolume(float level, ref Guid eventContext);
        [PreserveSig] int GetMasterVolume(out float level);
        [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool mute, ref Guid eventContext);
        [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool mute);
    }

    [ComImport, Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioMeterInformation
    {
        [PreserveSig] int GetPeakValue(out float peak);
    }
}
