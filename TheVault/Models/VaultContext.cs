namespace TheVault.Models;

public sealed class VaultContext : IDisposable
{
    public string VaultPath { get; }

    public VaultMetadata Metadata { get; }

    public VaultIndex Index { get; }

    public RSA ActorKey => Identity.Rsa ?? throw new InvalidOperationException("The actor uses a Post-Quantum key.");

    internal VaultIdentity Identity { get; }

    public string ActorId { get; }

    /// <summary>Full path to the actor's private key file. Used to locate the portable anti-rollback
    /// anchor that travels next to the key. Empty when not applicable.</summary>
    public string KeyPath { get; set; } = string.Empty;

    internal bool UseRollbackAnchor { get; init; } = true;

    internal bool StateCommitted { get; set; }

    /// <summary>The master key derived once from the vault password; reused for index
    /// encryption and (via HKDF) the metadata MAC so the expensive KDF runs only once.</summary>
    public byte[] VaultKey { get; }

    /// <summary>Journal entries produced during this operation, flushed to the append-only
    /// journal log after the index has been persisted.</summary>
    public List<JournalEntry> PendingJournal { get; } = new List<JournalEntry>();

    /// <summary>Objects that stop being referenced by this operation's commit (replaced content, purged trash,
    /// dropped versions). The commit records them in the metadata; the NEXT commit deletes them, so the state
    /// before this commit stays complete until this commit is surely on disk.</summary>
    internal HashSet<string> ObjectsToDeleteAfterCommit { get; } = new HashSet<string>(StringComparer.Ordinal);

    // The retention policy as checked for this context (its owner signature is verified once), and the
    // stored policy object it was computed from.
    private VaultRetentionPolicy? _retention;
    private SignedRetentionPolicy? _retentionSource;

    internal bool TryGetCachedRetention([NotNullWhen(true)] out VaultRetentionPolicy? policy)
    {
        policy = _retention;
        return policy is not null && ReferenceEquals(_retentionSource, Index.Retention);
    }

    internal void CacheRetention(VaultRetentionPolicy policy)
    {
        _retention = policy;
        _retentionSource = Index.Retention;
    }

    internal void InvalidateRetention()
    {
        _retention = null;
        _retentionSource = null;
    }

    // Signed rights: the public keys of signers (imported once per context) and the valid rights per folder,
    // derived from the folder grants. The folder rights hold while the node tree and the folder grants are
    // as they were: every change of either bumps the stamp they were computed at.
    internal Dictionary<string, VaultIdentity?> SignerKeys { get; } = new(StringComparer.OrdinalIgnoreCase);

    internal Dictionary<string, Dictionary<string, HashSet<string>>> FolderRights { get; } = new(StringComparer.Ordinal);

    internal (long Nodes, int Grants) FolderRightsStamp { get; set; } = (-1, -1);

    internal int GrantChanges { get; private set; }

    /// <summary>Call after changing a folder grant or a file's direct grant in place.</summary>
    internal void GrantsChanged() => GrantChanges++;

    public VaultContext(string vaultPath, VaultMetadata metadata, VaultIndex index, RSA actorKey, string actorId, byte[] vaultKey)
        : this(vaultPath, metadata, index, new VaultIdentity(actorKey), actorId, vaultKey)
    {
    }

    // Set when the identity is shared (credential cache): releases this context's lease instead of
    // disposing the identity.
    private readonly Action? _releaseIdentity;

    internal VaultContext(string vaultPath, VaultMetadata metadata, VaultIndex index, VaultIdentity identity, string actorId, byte[] vaultKey, Action? releaseIdentity = null)
    {
        VaultPath = vaultPath;
        Metadata = metadata;
        Index = index;
        Identity = identity;
        ActorId = actorId;
        VaultKey = vaultKey;
        _releaseIdentity = releaseIdentity;
    }

    public void Dispose()
    {
        if (_releaseIdentity is not null)
        {
            _releaseIdentity();
        }
        else
        {
            Identity.Dispose();
        }

        foreach (VaultIdentity? signer in SignerKeys.Values)
            signer?.Dispose();
        SignerKeys.Clear();
        CryptographicOperations.ZeroMemory(VaultKey);
    }
}
