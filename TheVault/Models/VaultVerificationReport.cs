namespace TheVault.Models;

/// <summary>What a verify or repair run did.</summary>
public enum VaultVerificationOutcome
{
    /// <summary>Read-only check: state, journal and file contents were verified.</summary>
    Verified,

    /// <summary>Layout-1 repair: the freshness manifest was recomputed from the files on disk
    /// (the current on-disk state was accepted as valid).</summary>
    ManifestRebuilt,

    /// <summary>Layout-2 repair: the committed state was verified against the manifest (nothing was
    /// re-blessed) and leftovers of interrupted operations were removed.</summary>
    Cleaned
}

/// <summary>
/// Structured result of <c>verify</c> / <c>verify --repair</c>, so callers do not have to parse the
/// English status lines (which are still available in <see cref="Messages"/>).
/// </summary>
public sealed record VaultVerificationReport
{
    public required VaultVerificationOutcome Outcome { get; init; }

    /// <summary>State generation the run saw (after the repair, for <see cref="VaultVerificationOutcome.ManifestRebuilt"/>).</summary>
    public long Generation { get; init; }

    /// <summary>True when the index and every node segment were checked against the freshness manifest.</summary>
    public bool StateManifestChecked { get; init; }

    /// <summary>Nodes enumerated and checked (Verified).</summary>
    public int NodeCount { get; init; }

    /// <summary>Journal entries whose hash chain and signatures were verified (Verified).</summary>
    public int JournalEntries { get; init; }

    /// <summary>Files whose content was decrypted and authenticated (Verified).</summary>
    public int FilesAuthenticated { get; init; }

    /// <summary>Files only checked for presence because the actor has no read permission (Verified).</summary>
    public int FilesPresenceOnly { get; init; }

    /// <summary>Earlier file versions whose objects were checked (Verified).</summary>
    public int VersionsChecked { get; init; }

    /// <summary>Earlier versions the actor can read, decrypted and authenticated (Verified).</summary>
    public int VersionsAuthenticated { get; init; }

    /// <summary>Trash items whose record and objects were checked (Verified).</summary>
    public int TrashItems { get; init; }

    /// <summary>The vault enforces signed rights and contents (Verified).</summary>
    public bool PermissionsSigned { get; init; }

    /// <summary>Grants no valid signature backs: they are ignored (Verified, signed vaults).</summary>
    public int RejectedGrants { get; init; }

    /// <summary>Files whose current content no valid signature covers: it is not handed out (Verified, signed vaults).</summary>
    public int RejectedContent { get; init; }

    /// <summary>Earlier versions no valid signature covers (Verified, signed vaults).</summary>
    public int RejectedVersions { get; init; }

    /// <summary>Segments re-blessed into the manifest (ManifestRebuilt).</summary>
    public int SegmentCount { get; init; }

    /// <summary>Unreferenced state and temp files deleted (Cleaned).</summary>
    public int RemovedStateFiles { get; init; }

    /// <summary>File objects no node references that were deleted (Cleaned).</summary>
    public int RemovedObjects { get; init; }

    /// <summary>Security warnings raised during the run, without the "WARNING: " prefix.</summary>
    public IReadOnlyList<string> Warnings { get; init; } = [];

    /// <summary>The status lines the run printed (filled in by the API).</summary>
    public IReadOnlyList<string> Messages { get; init; } = [];

    /// <summary>True when every file's content was authenticated (no presence-only checks).</summary>
    public bool IsComplete => FilesPresenceOnly == 0;
}
