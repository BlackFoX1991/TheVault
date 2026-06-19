namespace TheVault.Models;

public sealed class VaultIndex
{
    /// <summary>
    /// Segmented node index. Not serialized into <c>index.enc</c> (nodes live in per-directory
    /// segment files); assigned after the index is loaded/created with the vault's crypto context.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public VaultNodeStore Nodes { get; set; } = null!;

    public Dictionary<string, UserEntry> Users { get; set; } = new Dictionary<string, UserEntry>(StringComparer.OrdinalIgnoreCase);
}
