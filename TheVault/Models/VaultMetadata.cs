using System.Text.Json.Serialization;

namespace TheVault.Models;

public sealed class VaultMetadata
{
    private const int LegacyPostQuantumVersion = 4;
    internal const int RsaGcmSivVersion = 5;
    internal const int PostQuantumGcmSivVersion = 6;

    /// <summary>Layout 2 (shadow paging, RSA): state files are never overwritten; this metadata is the
    /// single commit point. Older readers reject it on purpose.</summary>
    internal const int RsaShadowVersion = 7;

    /// <summary>Layout 2 (shadow paging) of a Post-Quantum vault.</summary>
    internal const int PostQuantumShadowVersion = 8;

    /// <summary>Layout 2 with records beside the index (file histories, trash). Older readers would take
    /// those manifest entries for node segments, so they must reject it.</summary>
    internal const int RsaRecordsVersion = 9;

    /// <summary>Layout 2 with records, Post-Quantum.</summary>
    internal const int PostQuantumRecordsVersion = 10;

    /// <summary>The first v0.12 format (RSA): file objects may use format v5 (size hidden and padded), which
    /// older readers cannot decrypt, so they must reject the vault.</summary>
    internal const int RsaPaddedObjectsVersion = 11;

    /// <summary>The first v0.12 format of a Post-Quantum vault.</summary>
    internal const int PostQuantumPaddedObjectsVersion = 12;

    /// <summary>Layout 2 whose segment file names are keyed (HMAC of the folder path), so they reveal no
    /// folder path. Older readers would look segments up under the unkeyed names and see empty folders,
    /// so they must reject the vault.</summary>
    internal const int RsaKeyedSegmentsVersion = 13;

    /// <summary>Keyed segment names, Post-Quantum.</summary>
    internal const int PostQuantumKeyedSegmentsVersion = 14;

    /// <summary>What every write of this version produces (RSA).</summary>
    internal const int RsaCurrentVersion = RsaKeyedSegmentsVersion;

    /// <summary>What every write of this version produces (Post-Quantum).</summary>
    internal const int PostQuantumCurrentVersion = PostQuantumKeyedSegmentsVersion;

    internal const int MaxSupportedVersion = PostQuantumCurrentVersion;

    internal static VaultCryptoProfile GetCryptoProfile(int version) =>
        version is LegacyPostQuantumVersion or PostQuantumGcmSivVersion or PostQuantumShadowVersion or PostQuantumRecordsVersion
            or PostQuantumPaddedObjectsVersion or PostQuantumKeyedSegmentsVersion
            ? VaultCryptoProfile.PostQuantum : VaultCryptoProfile.Rsa;

    /// <summary>Manifest key prefixes of the record stores.</summary>
    internal const string HistoryManifestPrefix = "h:";
    internal const string TrashManifestPrefix = "t:";

    internal static bool IsShadowLayoutVersion(int version) => version >= RsaShadowVersion;

    /// <summary>Whether the vault uses layout 2 (shadow paging).</summary>
    [JsonIgnore]
    internal bool IsShadowLayout => IsShadowLayoutVersion(Version);

    internal static bool IsKeyedSegmentsVersion(int version) => version >= RsaKeyedSegmentsVersion;

    /// <summary>Whether segment file names are keyed (layout 2 from format 13/14 on).</summary>
    [JsonIgnore]
    internal bool HasKeyedSegmentNames => IsKeyedSegmentsVersion(Version);

    // --- Bootstrap (plaintext): needed before the vault key can be derived, or to find the vault ---

    public string Format { get; set; } = "TheVault";

    public int Version { get; set; } = 3;

    [JsonIgnore]
    internal VaultCryptoProfile CryptoProfile => GetCryptoProfile(Version);

    public string VaultId { get; set; } = Guid.NewGuid().ToString("N");

    public string IndexFile { get; set; } = "index.enc";

    public KdfInfo Kdf { get; set; } = new KdfInfo();

    /// <summary>
    /// Confidential metadata (owner public key, name, counters, freshness manifest, journal anchor, ...)
    /// encrypted with AES-GCM under the vault key (AAD bound to <see cref="VaultId"/>). Keeping these out
    /// of the plaintext means the on-disk <c>vault.json</c> no longer leaks them. Populated in memory after
    /// the metadata MAC is verified; written by re-encrypting on save. The whole packet is additionally
    /// covered by <see cref="MetadataMacBase64"/>.
    /// </summary>
    public EncryptedPacket? EncryptedMeta { get; set; }

    /// <summary>
    /// HMAC-SHA256 over the canonical metadata (this field excluded), keyed by a value derived from the
    /// vault password. Authenticates the plaintext bootstrap fields and the encrypted-metadata packet
    /// against offline tampering. Excluded from the MAC computation itself.
    /// </summary>
    public string? MetadataMacBase64 { get; set; }

    // --- Confidential (never serialized in cleartext; carried inside EncryptedMeta) -----------------

    [JsonIgnore]
    public string CreatedUtc { get; set; } = DateTimeOffset.UtcNow.ToString("O");

    /// <summary>Optional friendly vault name; used as the <c>VAULT_KEYS</c> subfolder for external keys.</summary>
    [JsonIgnore]
    public string? Name { get; set; }

    [JsonIgnore]
    public string OwnerId { get; set; } = string.Empty;

    [JsonIgnore]
    public string OwnerPublicPem { get; set; } = string.Empty;

    /// <summary>
    /// Whether file payloads are compressed before encryption. Compression-before-encryption can leak
    /// information about plaintext via ciphertext length, so it is OFF by default; enabled vault-wide at
    /// init via <c>--compress</c>.
    /// </summary>
    [JsonIgnore]
    public bool ContentCompression { get; set; }

    /// <summary>Monotonic counter incremented on every successful state write (freshness generation).</summary>
    [JsonIgnore]
    public long Generation { get; set; }

    /// <summary>
    /// Freshness manifest: maps each authenticated state file to a digest of its encrypted content
    /// (<c>"index"</c> plus one entry per node segment hash). Makes rolling an individual file back to an
    /// older valid version detectable. Empty marks a vault without freshness checking.
    /// </summary>
    [JsonIgnore]
    public Dictionary<string, string> StateDigests { get; set; } = new Dictionary<string, string>(StringComparer.Ordinal);

    /// <summary>Journal entry count at the last write; with <see cref="JournalHeadHash"/> it anchors the
    /// journal hash chain (silent truncation detection). <c>null</c> marks a legacy unchained journal.</summary>
    [JsonIgnore]
    public long? JournalCount { get; set; }

    /// <summary>Base64 SHA-256 of the journal chain head (or the genesis value when empty). <c>null</c> for
    /// legacy journals.</summary>
    [JsonIgnore]
    public string? JournalHeadHash { get; set; }

    /// <summary>
    /// Total number of VFS nodes, maintained incrementally on every state write so summary screens can
    /// report it without loading (and decrypting) every node segment. <c>null</c> for vaults written
    /// before this field existed; such a vault backfills the value on its next save.
    /// </summary>
    [JsonIgnore]
    public long? NodeCount { get; set; }

    /// <summary>Layout 2: the journal file (relative, '/' separated). A password rotation writes the
    /// journal to a new file, so it can change. <c>null</c> means the default <c>journal/journal.log</c>.</summary>
    [JsonIgnore]
    public string? JournalFile { get; set; }

    /// <summary>Layout 2: committed length of the journal in bytes. Bytes beyond it belong to an
    /// operation that never committed. <c>null</c> in layout 1.</summary>
    [JsonIgnore]
    public long? JournalLength { get; set; }

    /// <summary>Set when the vault was restored from a backup; shown when a user's anti-rollback anchor
    /// reports the older state the restore went back to.</summary>
    [JsonIgnore]
    public VaultRestoreInfo? LastRestore { get; set; }

    /// <summary>
    /// Random secret (Base64) that keys the MAC of every user's anti-rollback anchor. Unlike the vault key
    /// it survives a password rotation, so the anchors of the other members stay valid. Created on the
    /// first write of a vault that has none.
    /// </summary>
    [JsonIgnore]
    public string? AnchorSecret { get; set; }

    /// <summary>
    /// Identifies the line of states this vault belongs to. A restore from a backup starts a new line, so
    /// the restored copy and the original (if it stays in use) keep separate anti-rollback anchors instead
    /// of reporting each other as rollbacks. <c>null</c> for the original line.
    /// </summary>
    [JsonIgnore]
    public string? Lineage { get; set; }

    /// <summary>Clock of the machine that wrote the last commit (UTC, round-trip format). Used to keep a
    /// machine whose clock is wrong from expiring trash items early.</summary>
    [JsonIgnore]
    public string? LastCommitUtc { get; set; }

    /// <summary>
    /// File objects the last commit stopped referencing. They are deleted by the NEXT commit, so the state
    /// before the last commit stays complete while the last commit's metadata may not be durable yet (or a
    /// sync service has not delivered it everywhere).
    /// </summary>
    [JsonIgnore]
    public List<string>? PendingObjectDeletes { get; set; }

    /// <summary>
    /// Rights and contents are signed and the signatures are enforced: grants that do not verify are
    /// ignored, content that does not verify is not handed out. Set for new vaults and by
    /// <c>sign-permissions</c>; the anchor next to each key pins it, so turning it off is noticed.
    /// </summary>
    [JsonIgnore]
    public bool PermissionsSigned { get; set; }
}

/// <summary>Which backup a vault was restored from, when and by whom.</summary>
public sealed class VaultRestoreInfo
{
    public string BackupId { get; set; } = string.Empty;

    public string BackupUtc { get; set; } = string.Empty;

    public string RestoredUtc { get; set; } = string.Empty;

    public string RestoredBy { get; set; } = string.Empty;

    public string? RestoredByName { get; set; }

    /// <summary>The generation of the state the backup holds (before the restore commit); <c>null</c> in
    /// records written before v0.12.</summary>
    public long? SourceGeneration { get; set; }

    /// <summary>The line of states (<see cref="VaultMetadata.Lineage"/>) the backed-up state belonged to;
    /// <c>null</c> for an original vault. Members whose anchor saw a newer state of that line are told about
    /// the restore once.</summary>
    public string? SourceLineage { get; set; }
}
