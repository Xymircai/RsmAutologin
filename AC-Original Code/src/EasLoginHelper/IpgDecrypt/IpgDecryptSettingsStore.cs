// SPDX-License-Identifier: MPL-2.0
using System.Text.Json;

namespace EasLoginHelper;

public sealed class IpgDecryptSettingsStore
{
    private const int MaxTargets = 200;
    public string FilePath { get; }
    public IpgDecryptSettings Current { get; private set; }

    public IpgDecryptSettingsStore(string? filePath = null)
    {
        FilePath = filePath ?? Path.Combine(SettingsStore.DataDirectory, "ipg-decrypt.json");
        Current = new IpgDecryptSettings();
        if (!File.Exists(FilePath)) return;
        try
        {
            var loaded = JsonSerializer.Deserialize<IpgDecryptSettings>(File.ReadAllText(FilePath), SettingsStore.JsonOptions);
            if (loaded is null) return;
            Normalize(loaded);
            Current = loaded;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            Current = new IpgDecryptSettings();
        }
    }

    public static IpgDecryptSettingsStore ForSettings(SettingsStore settings)
    {
        var standard = Path.Combine(SettingsStore.DataDirectory, "settings.json");
        return new IpgDecryptSettingsStore(string.Equals(settings.FilePath, standard, StringComparison.OrdinalIgnoreCase)
            ? Path.Combine(SettingsStore.DataDirectory, "ipg-decrypt.json")
            : settings.FilePath + ".ipg-decrypt.json");
    }

    public void Update(Action<IpgDecryptSettings> change)
    {
        var next = JsonSerializer.Deserialize<IpgDecryptSettings>(
            JsonSerializer.Serialize(Current, SettingsStore.JsonOptions), SettingsStore.JsonOptions)!;
        change(next);
        Normalize(next);
        SettingsStore.WriteAtomically(FilePath, next);
        Current = next;
    }

    public int AddTargets(IEnumerable<(string Path, bool IsDirectory)> candidates) =>
        AddTargetsAndReturn(candidates).Count;

    public List<IpgTargetEntry> AddTargetsAndReturn(IEnumerable<(string Path, bool IsDirectory)> candidates)
    {
        var added = new List<IpgTargetEntry>();
        Update(settings =>
        {
            var existing = new HashSet<string>(settings.Targets.Select(t => t.Path), StringComparer.OrdinalIgnoreCase);
            foreach (var (rawPath, isDirectory) in candidates)
            {
                if (settings.Targets.Count >= MaxTargets) break;
                if (!isDirectory) continue;
                var normalized = NormalizePath(rawPath);
                if (normalized.Length == 0 || !existing.Add(normalized)) continue;
                var entry = new IpgTargetEntry
                {
                    Id = Guid.NewGuid(),
                    Path = normalized,
                    IsDirectory = true,
                    LastScannedUtc = null
                };
                settings.Targets.Add(entry);
                added.Add(entry);
            }
        });
        return added;
    }

    public void UpdateTargetWatermark(Guid id, DateTime? lastScannedUtc)
    {
        Update(settings =>
        {
            var target = settings.Targets.Find(t => t.Id == id);
            if (target is not null) target.LastScannedUtc = lastScannedUtc;
        });
    }

    public void ResetAllWatermarks()
    {
        Update(settings =>
        {
            foreach (var target in settings.Targets) target.LastScannedUtc = null;
        });
    }

    public int RemoveTargets(IEnumerable<Guid> ids)
    {
        var set = ids.ToHashSet();
        if (set.Count == 0) return 0;
        var removed = 0;
        Update(settings => removed = settings.Targets.RemoveAll(t => set.Contains(t.Id)));
        return removed;
    }

    public static string NormalizePath(string? rawPath)
    {
        if (string.IsNullOrWhiteSpace(rawPath)) return "";
        var trimmed = rawPath.Trim().Trim('"');
        if (trimmed.Length == 0) return "";
        try
        {
            var full = Path.GetFullPath(trimmed);
            var root = Path.GetPathRoot(full);
            if (root is not null && string.Equals(full, root, StringComparison.OrdinalIgnoreCase))
                return full;
            return full.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        }
        catch (Exception e) when (e is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return "";
        }
    }

    private static void Normalize(IpgDecryptSettings settings)
    {
        settings.SchemaVersion = 1;
        settings.Targets ??= [];
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var clean = new List<IpgTargetEntry>();
        foreach (var item in settings.Targets)
        {
            if (item is null || clean.Count >= MaxTargets) continue;
            if (!item.IsDirectory) continue;
            var path = NormalizePath(item.Path);
            if (path.Length == 0 || !seen.Add(path)) continue;
            if (File.Exists(path) && !Directory.Exists(path)) continue;
            clean.Add(new IpgTargetEntry
            {
                Id = item.Id == Guid.Empty ? Guid.NewGuid() : item.Id,
                Path = path,
                IsDirectory = true,
                LastScannedUtc = item.LastScannedUtc?.Kind == DateTimeKind.Unspecified
                    ? DateTime.SpecifyKind(item.LastScannedUtc.Value, DateTimeKind.Utc)
                    : item.LastScannedUtc?.ToUniversalTime()
            });
        }
        settings.Targets = clean;
    }
}
