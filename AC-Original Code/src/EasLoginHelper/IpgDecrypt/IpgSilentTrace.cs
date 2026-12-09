// SPDX-License-Identifier: MPL-2.0
using System.Diagnostics;
using System.Text;

namespace EasLoginHelper;

internal static class IpgSilentTrace
{
    private const long MaxLogBytes = 2 * 1024 * 1024;
    private static readonly object FileLock = new();

    internal static string LogFilePath => Path.Combine(SettingsStore.DataDirectory, "ipg-silent-trace.log");

    internal static void Write(string message)
    {
        try
        {
            var path = LogFilePath;
            var dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

            var line = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}] {message}{Environment.NewLine}";
            lock (FileLock)
            {
                if (File.Exists(path) && new FileInfo(path).Length > MaxLogBytes)
                {
                    var backup = path + ".old";
                    File.Move(path, backup, true);
                }
                File.AppendAllText(path, line, Encoding.UTF8);
            }
        }
        catch (Exception) { }
    }

    internal static void WriteScoped(Stopwatch? sw, string category, string message)
    {
        var elapsed = sw is null ? "" : $"+{sw.ElapsedMilliseconds,5}ms ";
        Write($"{elapsed}[{category}] {message}");
    }

    internal static string SafeExtension(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return "(empty)";
        var ext = Path.GetExtension(path);
        return string.IsNullOrEmpty(ext) ? "(no-ext)" : ext.ToLowerInvariant();
    }

    internal static string Truncate(string? value, int maxLength = 80)
    {
        if (string.IsNullOrEmpty(value)) return "";
        var clean = value.Replace("\r", " ", StringComparison.Ordinal).Replace("\n", " ", StringComparison.Ordinal).Trim();
        return clean.Length <= maxLength ? clean : clean[..maxLength] + "...";
    }
}
