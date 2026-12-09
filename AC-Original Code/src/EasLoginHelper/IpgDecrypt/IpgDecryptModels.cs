// SPDX-License-Identifier: MPL-2.0
namespace EasLoginHelper;

public static class IpgDecrypt
{
    public const string ModuleTitle = "IPG快捷解密";
}

public sealed class IpgTargetEntry
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Path { get; set; } = "";
    public bool IsDirectory { get; set; }
    public DateTime? LastScannedUtc { get; set; }
}

public sealed class IpgDecryptSettings
{
    public int SchemaVersion { get; set; } = 1;
    public bool FeatureUnlocked { get; set; }
    public List<IpgTargetEntry> Targets { get; set; } = [];
    public bool AutoDecryptEnabled { get; set; }
    public bool IncludeSubdirectories { get; set; } = true;
    public bool SilentDecrypt { get; set; }
}

public enum IpgFileState
{
    Unknown,
    Missing,
    NotEncrypted,
    EncryptedCanDecrypt,
    EncryptedNoPermission,
    ExplorerProxyReady,
    IpgNotInstalled,
    Error
}

public sealed record IpgMenuItemSnapshot(string Text, string Verb, bool Disabled, uint CommandOffset, bool IsSubMenu);

public sealed record IpgFileInspection(string Path, IpgFileState State, string Detail, uint? DecryptCommandOffset = null);

public sealed record IpgDetailedInspection(
    IpgFileInspection Inspection,
    string Source,
    int RawMenuCount,
    IpgMenuItemSnapshot[] MenuItems,
    string? Error = null);

public enum IpgDecryptOutcome
{
    Decrypted,
    AlreadyDecrypted,
    NoPermission,
    IpgNotInstalled,
    Missing,
    Unconfirmed,
    Failed
}

public sealed record IpgFileDecryptResult(string Path, IpgDecryptOutcome Outcome, string Detail);

public sealed record IpgFailedFileRecord(string Path, string Category, string Detail, DateTime RecordedUtc);

public sealed record IpgTargetStatus(Guid TargetId, string StatusText, int EncryptedCount, int NoPermissionCount,
    bool Missing, bool IpgMissing, int FailedCount = 0);

public sealed record IpgBatchSummary(int TotalFiles, int Decrypted, int AlreadyDecrypted, int NoPermission,
    int Unconfirmed, int Failed, bool IpgMissing, string SummaryText);

public sealed record IpgFileEnumerationResult(string[] Files, int SkippedHistoricalCount, bool IncrementalApplied);
