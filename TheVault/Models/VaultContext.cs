namespace TheVault.Models;

public sealed class VaultContext : IDisposable
{
    public string VaultPath { get; }

    public VaultMetadata Metadata { get; }

    public VaultIndex Index { get; }

    public RSA ActorKey { get; }

    public string ActorId { get; }

    public string VaultPassword { get; }

    /// <summary>The master key derived once from the vault password; reused for index
    /// encryption and (via HKDF) the metadata MAC so the expensive KDF runs only once.</summary>
    public byte[] VaultKey { get; }

    /// <summary>Journal entries produced during this operation, flushed to the append-only
    /// journal log after the index has been persisted.</summary>
    public List<JournalEntry> PendingJournal { get; } = new List<JournalEntry>();

    public VaultContext(string vaultPath, VaultMetadata metadata, VaultIndex index, RSA actorKey, string actorId, string vaultPassword, byte[] vaultKey)
    {
        VaultPath = vaultPath;
        Metadata = metadata;
        Index = index;
        ActorKey = actorKey;
        ActorId = actorId;
        VaultPassword = vaultPassword;
        VaultKey = vaultKey;
    }

    public void Dispose()
    {
        ActorKey.Dispose();
        CryptographicOperations.ZeroMemory(VaultKey);
    }
}
