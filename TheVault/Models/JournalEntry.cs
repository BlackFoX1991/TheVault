namespace TheVault.Models;

public sealed class JournalEntry
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    public string TimeUtc { get; set; } = DateTimeOffset.UtcNow.ToString("O");

    public string Type { get; set; } = string.Empty;

    public string Path { get; set; } = string.Empty;

    public string ActorId { get; set; } = string.Empty;

    public string OperationJson { get; set; } = string.Empty;

    /// <summary>Zero-based position of this entry in the hash chain (chained journals only).</summary>
    public long Sequence { get; set; }

    /// <summary>Base64 SHA-256 of the previous entry's signed payload, linking this entry into the
    /// chain (the genesis value for the first entry). Empty for legacy, unchained journals.</summary>
    public string PrevHash { get; set; } = string.Empty;

    public string SignatureBase64 { get; set; } = string.Empty;
}
