namespace TheVault.Models;

/// <summary>
/// An earlier version of a file: its own encrypted object and file key. <see cref="KeySlots"/> is the set of
/// users who could read that version; it only ever shrinks (revoke, move), so a version never becomes
/// readable for someone who could not read it when it was current.
/// </summary>
public sealed class FileVersion
{
    public string ObjectName { get; set; } = string.Empty;

    public string ObjectBindingId { get; set; } = string.Empty;

    public long Size { get; set; }

    /// <summary>When this version was written (it was current from then on).</summary>
    public string ModifiedUtc { get; set; } = string.Empty;

    /// <summary>Who wrote this version, when known.</summary>
    public string? ModifiedBy { get; set; }

    /// <summary>The content statement of this version as it was current: fingerprint, the writer's
    /// signature and confirmations. <see cref="WrittenUtc"/> is the time the statement names.</summary>
    public string? WrittenUtc { get; set; }

    public string? ObjectSha256 { get; set; }

    public string? ContentSignature { get; set; }

    public List<ContentEndorsement>? ContentEndorsements { get; set; }

    public Dictionary<string, KeySlot> KeySlots { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}

/// <summary>The earlier versions of one file, oldest first. Keyed by the file's node id, so moving or
/// renaming the file does not touch it.</summary>
public sealed class FileHistory
{
    public string NodeId { get; set; } = string.Empty;

    public List<FileVersion> Versions { get; set; } = new();
}
