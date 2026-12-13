namespace TheVault.Models;

/// <summary>
/// How much history a vault keeps: the newest <see cref="MaxVersions"/> earlier versions per file, at most one
/// new version per <see cref="VersionIntervalMinutes"/> per file and user (rapid saves replace the newest
/// state instead of piling up versions), and deleted items for <see cref="TrashDays"/> days.
/// <see cref="MaxVersions"/> 0 keeps no versions; <see cref="TrashDays"/> 0 deletes immediately.
/// </summary>
public sealed record VaultRetentionPolicy(int MaxVersions, int VersionIntervalMinutes, int TrashDays)
{
    public const int VersionsLimit = 1000;
    public const int IntervalLimitMinutes = 1440;
    public const int TrashDaysLimit = 3650;

    public static VaultRetentionPolicy Default { get; } = new(10, 15, 30);

    public bool IsValid => MaxVersions is >= 0 and <= VersionsLimit && VersionIntervalMinutes is >= 0 and <= IntervalLimitMinutes
        && TrashDays is >= 0 and <= TrashDaysLimit;
}

/// <summary>The retention policy as stored in the index: set and signed by the vault owner.</summary>
public sealed class SignedRetentionPolicy
{
    public int MaxVersions { get; set; }

    public int VersionIntervalMinutes { get; set; }

    public int TrashDays { get; set; }

    public string SignedBy { get; set; } = string.Empty;

    public string SignatureBase64 { get; set; } = string.Empty;
}

public sealed record VaultRetentionStatus(VaultRetentionPolicy Policy, bool CanChange);
