namespace TheVault.Models;

public sealed class VaultContext : IDisposable
{
    public string VaultPath { get; }

    public VaultMetadata Metadata { get; }

    public VaultIndex Index { get; }

    public RSA ActorKey { get; }

    public string ActorId { get; }

    public string VaultPassword { get; }

    public VaultContext(string vaultPath, VaultMetadata metadata, VaultIndex index, RSA actorKey, string actorId, string vaultPassword)
    {
        VaultPath = vaultPath;
        Metadata = metadata;
        Index = index;
        ActorKey = actorKey;
        ActorId = actorId;
        VaultPassword = vaultPassword;
    }

    public void Dispose()
    {
        ActorKey.Dispose();
    }
}
