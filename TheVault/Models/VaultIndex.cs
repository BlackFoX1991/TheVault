namespace TheVault.Models;

public sealed class VaultIndex
{
    public Dictionary<string, VfsNode> Nodes { get; set; } = new Dictionary<string, VfsNode>(StringComparer.Ordinal);

    public Dictionary<string, UserEntry> Users { get; set; } = new Dictionary<string, UserEntry>(StringComparer.OrdinalIgnoreCase);

    public List<JournalEntry> Journal { get; set; } = new List<JournalEntry>();
}
