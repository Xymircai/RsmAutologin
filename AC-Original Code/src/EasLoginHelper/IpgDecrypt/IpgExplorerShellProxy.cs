// SPDX-License-Identifier: MPL-2.0
using System.Reflection;
using System.Runtime.InteropServices;

namespace EasLoginHelper;

/// <summary>
/// Executes Shell FolderItem.Verbs() and FolderItemVerb.DoIt() out-of-process inside explorer.exe
/// via IShellWindows -> IShellBrowser -> IShellView -> IShellFolderView.Application (IShellDispatch).
/// This guarantees sdcontext64.dll executes inside explorer.exe's own process where tsafedoc64.dll
/// and Explorer's process identity are active, solving machines where IP-Guard suppresses context
/// menus in third-party processes.
/// </summary>
internal static class IpgExplorerShellProxy
{
    private static readonly Guid ShellWindowsClass = new("9BA05972-F6A8-11CF-A442-00A0C90A8F39");
    private static readonly Guid TopLevelBrowserService = new("4C96BE40-915C-11CF-99D3-00AA004AE837");
    private static readonly Guid DispatchInterface = new("00020400-0000-0000-C000-000000000046");

    private static readonly Guid[] OcularOverlayClsids =
    [
        new("5B328FFB-AEB9-4F8E-BD0A-9C39DFCAC7F7"), // 0OcularOverlayIcon
        new("566B7C0B-3009-472b-89E6-86C4876D7F39"), // 1OcularOverlayIcon
        new("908EF89B-EB3E-41A3-9189-205281F64A2E"), // 2OcularOverlayIcon
        new("30288C02-55C4-47FA-9582-183718C05C59")  // 8OcularOverlayIcon
    ];

    private static readonly string[] CanonicalDecryptVerbs =
    [
        "解密文件",
        "Decrypt file",
        "Decrypt file ",
        "解密檔案",
        "解密文档"
    ];

    internal static IpgDetailedInspection InspectFileViaExplorer(string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
            return new IpgDetailedInspection(new IpgFileInspection(filePath, IpgFileState.Missing, "文件不存在"), "explorer", 0, []);

        try
        {
            var verbNames = ReadExplorerVerbs(filePath);
            var snapshots = verbNames.Select((name, idx) => new IpgMenuItemSnapshot(name, "", false, (uint)idx, false)).ToArray();
            var overlayLocked = IsOcularOverlayLocked(filePath);
            var inspection = ClassifyExplorerVerbs(filePath, verbNames, overlayLocked);
            return new IpgDetailedInspection(inspection, "explorer", snapshots.Length, snapshots);
        }
        catch (Exception e) when (e is COMException or ExternalException or TargetInvocationException or InvalidOperationException or IOException or UnauthorizedAccessException)
        {
            var inner = e is TargetInvocationException tie && tie.InnerException is not null ? tie.InnerException : e;
            return new IpgDetailedInspection(
                new IpgFileInspection(filePath, IpgFileState.IpgNotInstalled, "资源管理器代理探测失败：" + inner.Message),
                "explorer", 0, [], inner.GetType().Name + ": " + inner.Message);
        }
    }

    internal static IpgFileInspection ClassifyExplorerVerbs(string filePath, IReadOnlyList<string> verbNames, bool overlayLocked)
    {
        var hasDecryptVerb = verbNames.Any(IsDecryptVerbName);
        if (hasDecryptVerb)
        {
            return overlayLocked
                ? new IpgFileInspection(filePath, IpgFileState.EncryptedCanDecrypt, "已加密（资源管理器经典菜单可解密）")
                : new IpgFileInspection(filePath, IpgFileState.ExplorerProxyReady, "已通过资源管理器经典菜单识别 IP-Guard");
        }

        if (overlayLocked)
        {
            // File clearly has IP-Guard's lock icon overlay; even if "解密文件" lives inside the
            // "文档加密系统" submenu (omitted by FolderItem.Verbs()), try canonical InvokeVerbEx in explorer.exe.
            return new IpgFileInspection(filePath, IpgFileState.ExplorerProxyReady, "检测到 IP-Guard 加密锁图标（资源管理器经典菜单待解密）");
        }

        if (verbNames.Any(IsAnyIpgVerbName))
        {
            // Explorer's classic menu exposes IP-Guard verbs (e.g. "申请解密" / "申请外发") and the file is not lock-overlaid.
            return new IpgFileInspection(filePath, IpgFileState.NotEncrypted, "未加密（资源管理器经典菜单确认）");
        }

        return new IpgFileInspection(filePath, IpgFileState.IpgNotInstalled, "资源管理器经典菜单中未检测到 IP-Guard");
    }

    internal static IpgFileDecryptResult DecryptFileViaExplorer(string filePath, CancellationToken token = default)
    {
        if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
            return new IpgFileDecryptResult(filePath, IpgDecryptOutcome.Missing, "文件不存在");

        try
        {
            var before = CaptureFileSnapshot(filePath);
            var wasOverlayLocked = IsOcularOverlayLocked(filePath);

            var invokeAttempt = InvokeExplorerDecryptVerb(filePath, allowCanonicalFallback: wasOverlayLocked);
            if (!invokeAttempt.Invoked)
            {
                if (wasOverlayLocked)
                    return new IpgFileDecryptResult(filePath, IpgDecryptOutcome.NoPermission, "文件已加密，但资源管理器经典菜单未开放直接解密（可能无解密授权或仅在子菜单中）");
                if (invokeAttempt.HasAnyIpgVerb)
                    return new IpgFileDecryptResult(filePath, IpgDecryptOutcome.AlreadyDecrypted, "无需解密（未加密）");
                return new IpgFileDecryptResult(filePath, IpgDecryptOutcome.IpgNotInstalled, "资源管理器中未找到 IP-Guard「解密文件」命令");
            }

            // Give explorer.exe + sdhelper2.exe a brief window to rewrite the file if it was encrypted.
            // On an unencrypted file, DoIt() is a ~3ms no-op and the file bytes/length/timestamp stay unchanged.
            int[] delaysMs = wasOverlayLocked ? [200, 300, 500, 700] : [120, 220];
            foreach (var delay in delaysMs)
            {
                if (token.IsCancellationRequested) break;
                Thread.Sleep(delay);
                var after = CaptureFileSnapshot(filePath);
                if (SnapshotChanged(before, after) || (wasOverlayLocked && !IsOcularOverlayLocked(filePath)))
                    return new IpgFileDecryptResult(filePath, IpgDecryptOutcome.Decrypted, "已通过资源管理器解密");
            }

            if (wasOverlayLocked)
                return new IpgFileDecryptResult(filePath, IpgDecryptOutcome.Unconfirmed, "已通过资源管理器触发解密，状态待确认");

            return new IpgFileDecryptResult(filePath, IpgDecryptOutcome.AlreadyDecrypted, "无需解密（未加密或已解密）");
        }
        catch (Exception e) when (e is COMException or ExternalException or TargetInvocationException or InvalidOperationException or IOException or UnauthorizedAccessException)
        {
            var inner = e is TargetInvocationException tie && tie.InnerException is not null ? tie.InnerException : e;
            return new IpgFileDecryptResult(filePath, IpgDecryptOutcome.Failed, "资源管理器解密失败：" + inner.Message);
        }
    }

    internal static bool IsDecryptVerbName(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return false;
        var text = raw.Replace("&", "", StringComparison.Ordinal).Trim();
        if (text.Contains("申请", StringComparison.Ordinal) ||
            text.Contains("申請", StringComparison.Ordinal) ||
            text.Contains("外发", StringComparison.Ordinal) ||
            text.Contains("外發", StringComparison.Ordinal) ||
            text.Contains("Request", StringComparison.OrdinalIgnoreCase))
            return false;
        return text.Equals("解密文件", StringComparison.Ordinal) ||
            text.Equals("解密檔案", StringComparison.Ordinal) ||
            text.Equals("解密文档", StringComparison.Ordinal) ||
            text.Equals("Decrypt file", StringComparison.OrdinalIgnoreCase);
    }

    internal static bool IsAnyIpgVerbName(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return false;
        if (IsDecryptVerbName(raw)) return true;
        var text = raw.Replace("&", "", StringComparison.Ordinal).Trim();
        return text.Equals("申请解密", StringComparison.Ordinal) ||
            text.Equals("申請解密", StringComparison.Ordinal) ||
            text.Equals("申请外发", StringComparison.Ordinal) ||
            text.Equals("申請外發", StringComparison.Ordinal) ||
            text.Equals("快速加密", StringComparison.Ordinal) ||
            text.Equals("生成外发文档", StringComparison.Ordinal) ||
            text.Equals("生成外發文檔", StringComparison.Ordinal) ||
            text.Equals("查看文档属性", StringComparison.Ordinal) ||
            text.Equals("查看文檔屬性", StringComparison.Ordinal) ||
            text.Equals("文档加密系统", StringComparison.Ordinal) ||
            text.Equals("文件加密系统", StringComparison.Ordinal) ||
            text.Equals("文檔加密系統", StringComparison.Ordinal) ||
            text.Equals("Request decryption", StringComparison.OrdinalIgnoreCase) ||
            text.Equals("Fast Encryption", StringComparison.OrdinalIgnoreCase) ||
            text.Equals("View file properties", StringComparison.OrdinalIgnoreCase) ||
            text.Equals("Encrypted File System", StringComparison.OrdinalIgnoreCase);
    }

    private static string[] ReadExplorerVerbs(string filePath)
    {
        var list = new List<string>();
        WithExplorerFolderItem(filePath, item =>
        {
            object? verbs = null;
            try
            {
                verbs = InvokeMethod(item, "Verbs");
                if (verbs is null) return;
                var count = Convert.ToInt32(GetProperty(verbs, "Count"));
                for (var i = 0; i < count; i++)
                {
                    object? verb = null;
                    try
                    {
                        verb = InvokeMethod(verbs, "Item", i);
                        if (verb is null) continue;
                        var name = Convert.ToString(GetProperty(verb, "Name")) ?? "";
                        if (name.Length > 0) list.Add(name);
                    }
                    finally { ReleaseCom(verb); }
                }
            }
            finally { ReleaseCom(verbs); }
        });
        return list.ToArray();
    }

    private static (bool Invoked, bool HasAnyIpgVerb) InvokeExplorerDecryptVerb(string filePath, bool allowCanonicalFallback)
    {
        var invoked = false;
        var hasAnyIpgVerb = false;
        WithExplorerFolderItem(filePath, item =>
        {
            object? verbs = null;
            try
            {
                verbs = InvokeMethod(item, "Verbs");
                if (verbs is not null)
                {
                    var count = Convert.ToInt32(GetProperty(verbs, "Count"));
                    for (var i = 0; i < count; i++)
                    {
                        object? verb = null;
                        try
                        {
                            verb = InvokeMethod(verbs, "Item", i);
                            if (verb is null) continue;
                            var name = Convert.ToString(GetProperty(verb, "Name")) ?? "";
                            if (IsAnyIpgVerbName(name)) hasAnyIpgVerb = true;
                            if (!IsDecryptVerbName(name)) continue;
                            InvokeMethod(verb, "DoIt");
                            invoked = true;
                            break;
                        }
                        finally { ReleaseCom(verb); }
                    }
                }
            }
            finally { ReleaseCom(verbs); }

            if (!invoked && allowCanonicalFallback)
            {
                foreach (var canonical in CanonicalDecryptVerbs)
                {
                    try
                    {
                        InvokeMethod(item, "InvokeVerbEx", canonical);
                        invoked = true;
                        break;
                    }
                    catch (Exception e) when (e is COMException or ExternalException or TargetInvocationException) { }
                }
            }
        });
        return (invoked, hasAnyIpgVerb);
    }

    private static void WithExplorerFolderItem(string filePath, Action<object> action)
    {
        var dir = Path.GetDirectoryName(filePath);
        var name = Path.GetFileName(filePath);
        if (string.IsNullOrEmpty(dir) || string.IsNullOrEmpty(name))
            throw new InvalidOperationException("文件路径无效。");

        object? windowsObj = null;
        object? desktopObj = null;
        object? browserObj = null;
        object? viewObj = null;
        object? desktopViewObj = null;
        object? shellObj = null;
        object? folderObj = null;
        object? itemObj = null;
        try
        {
            var classType = Type.GetTypeFromCLSID(ShellWindowsClass, throwOnError: true)!;
            windowsObj = Activator.CreateInstance(classType)!;
            var windows = (IShellWindows)windowsObj;
            object desktopLocation = 0; // CSIDL_DESKTOP
            object? rootLocation = null;
            const int shellDesktop = 8, needDispatch = 1;
            const uint background = 0;
            desktopObj = windows.FindWindowSW(ref desktopLocation, ref rootLocation, shellDesktop, out _, needDispatch)
                ?? throw new InvalidOperationException("没有找到当前 Windows 桌面。");
            var desktop = (IShellServiceProvider)desktopObj;
            var service = TopLevelBrowserService;
            var browserInterface = typeof(IShellBrowser).GUID;
            browserObj = desktop.QueryService(ref service, ref browserInterface);
            var browser = (IShellBrowser)browserObj;
            viewObj = browser.QueryActiveShellView();
            var shellView = (IShellView)viewObj;
            var dispatchInterface = DispatchInterface;
            desktopViewObj = shellView.GetItemObject(background, ref dispatchInterface);
            shellObj = GetProperty(desktopViewObj, "Application")
                ?? throw new InvalidOperationException("无法获取资源管理器 ShellDispatch。");

            folderObj = InvokeMethod(shellObj, "NameSpace", dir)
                ?? throw new InvalidOperationException("资源管理器无法打开目录：" + dir);
            itemObj = InvokeMethod(folderObj, "ParseName", name)
                ?? throw new InvalidOperationException("资源管理器无法定位文件：" + name);

            action(itemObj);
        }
        finally
        {
            ReleaseCom(itemObj);
            ReleaseCom(folderObj);
            ReleaseCom(shellObj);
            ReleaseCom(desktopViewObj);
            ReleaseCom(viewObj);
            ReleaseCom(browserObj);
            ReleaseCom(desktopObj);
            ReleaseCom(windowsObj);
        }
    }

    internal static bool IsOcularOverlayLocked(string filePath)
    {
        foreach (var clsid in OcularOverlayClsids)
        {
            object? obj = null;
            try
            {
                var type = Type.GetTypeFromCLSID(clsid, throwOnError: false);
                if (type is null) continue;
                obj = Activator.CreateInstance(type);
                if (obj is IShellIconOverlayIdentifier overlay && overlay.IsMemberOf(filePath, 0x20) == 0)
                    return true;
            }
            catch (Exception) { }
            finally { ReleaseCom(obj); }
        }
        return false;
    }

    private readonly record struct FileSnapshot(long Length, DateTime LastWriteUtc, byte[] Head);

    private static FileSnapshot CaptureFileSnapshot(string filePath)
    {
        try
        {
            var info = new FileInfo(filePath);
            var head = new byte[64];
            var read = 0;
            using (var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                read = fs.Read(head, 0, head.Length);
            }
            if (read < head.Length) Array.Resize(ref head, read);
            return new FileSnapshot(info.Length, info.LastWriteTimeUtc, head);
        }
        catch (Exception)
        {
            return new FileSnapshot(-1, DateTime.MinValue, []);
        }
    }

    private static bool SnapshotChanged(FileSnapshot before, FileSnapshot after)
    {
        if (before.Length < 0 || after.Length < 0) return false;
        if (before.Length != after.Length) return true;
        if (before.LastWriteUtc != after.LastWriteUtc) return true;
        return !before.Head.AsSpan().SequenceEqual(after.Head);
    }

    private static object? InvokeMethod(object target, string name, params object[] args) =>
        target.GetType().InvokeMember(name, BindingFlags.InvokeMethod, null, target, args);

    private static object? GetProperty(object target, string name) =>
        target.GetType().InvokeMember(name, BindingFlags.GetProperty, null, target, null);

    private static void ReleaseCom(object? obj)
    {
        if (obj is not null && Marshal.IsComObject(obj))
        {
            try { Marshal.ReleaseComObject(obj); } catch (Exception) { }
        }
    }

    [ComImport, Guid("85CB6900-4D95-11CF-960C-0080C7F4EE85")]
    [InterfaceType(ComInterfaceType.InterfaceIsIDispatch)]
    private interface IShellWindows
    {
        [return: MarshalAs(UnmanagedType.IDispatch)]
        object? FindWindowSW([MarshalAs(UnmanagedType.Struct)] ref object location,
            [MarshalAs(UnmanagedType.Struct)] ref object? root, int windowClass, out int windowHandle, int flags);
    }

    [ComImport, Guid("6D5140C1-7436-11CE-8034-00AA006009FA")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellServiceProvider
    {
        [return: MarshalAs(UnmanagedType.Interface)]
        object QueryService(ref Guid service, ref Guid interfaceId);
    }

    [ComImport, Guid("000214E2-0000-0000-C000-000000000046")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellBrowser
    {
        void _VtblGap1_12();
        IShellView QueryActiveShellView();
    }

    [ComImport, Guid("000214E3-0000-0000-C000-000000000046")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellView
    {
        void _VtblGap1_12();
        [return: MarshalAs(UnmanagedType.Interface)]
        object GetItemObject(uint aspect, ref Guid interfaceId);
    }

    [ComImport, Guid("0C6C4200-C589-11D0-999A-00C04FD655E1")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellIconOverlayIdentifier
    {
        [PreserveSig] int IsMemberOf([MarshalAs(UnmanagedType.LPWStr)] string pwszPath, uint dwAttrib);
        [PreserveSig] int GetOverlayInfo(IntPtr pwszIconFile, int cchMax, out int pIndex, out uint pdwFlags);
        [PreserveSig] int GetPriority(out int pPriority);
    }
}
