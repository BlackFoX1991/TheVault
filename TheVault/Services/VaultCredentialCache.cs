namespace TheVault.Services;

/// <summary>
/// Per-session cache of the two expensive derivations every operation needs: the vault key (Argon2 over
/// the vault password) and the decrypted private key (Argon2 over the key password). One cache belongs to
/// one <see cref="VaultService"/> - an API client or a REPL session - and lives until that is disposed.
///
/// <para>Entries are keyed by an HMAC (random per-cache secret) over everything that determines the
/// result: vault path, password and the KDF parameters incl. salt for the vault key; key path, password
/// and a hash of the key file for the identity. A password rotation or a changed key file therefore never
/// hits a stale entry. A vault key is cached only after the metadata MAC confirmed it.</para>
///
/// <para>Contexts receive a copy of the vault key (which they zero) and a reference-counted lease on the
/// identity, so disposing the cache while an operation still runs frees the identity only when that
/// operation's context is disposed.</para>
/// </summary>
internal sealed class VaultCredentialCache : IDisposable
{
    private readonly byte[] _secret = RandomNumberGenerator.GetBytes(32);
    private readonly SemaphoreSlim _identityGate = new(1, 1);
    private readonly object _gate = new();
    private string? _vaultKeyTag;
    private byte[]? _vaultKey;
    private string? _identityTag;
    private SharedIdentity? _identity;
    private bool _disposed;

    /// <summary>A copy of the cached vault key for these inputs, or <c>null</c> on a miss.</summary>
    public byte[]? TryGetVaultKey(string vaultPath, string password, KdfInfo kdf)
    {
        string tag = VaultKeyTag(vaultPath, password, kdf);
        lock (_gate)
        {
            return !_disposed && _vaultKey is not null && _vaultKeyTag == tag ? (byte[])_vaultKey.Clone() : null;
        }
    }

    /// <summary>Caches a copy of <paramref name="vaultKey"/>; call only after the metadata MAC verified it.</summary>
    public void StoreVaultKey(string vaultPath, string password, KdfInfo kdf, byte[] vaultKey)
    {
        string tag = VaultKeyTag(vaultPath, password, kdf);
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            ClearVaultKey();
            _vaultKey = (byte[])vaultKey.Clone();
            _vaultKeyTag = tag;
        }
    }

    /// <summary>Forgets the vault key (e.g. when it no longer verifies).</summary>
    public void EvictVaultKey()
    {
        lock (_gate)
        {
            ClearVaultKey();
        }
    }

    /// <summary>
    /// The identity in <paramref name="keyPath"/>, loaded once per key file content and password. The
    /// returned release action must be called when the caller is done with the identity.
    /// </summary>
    public async Task<(VaultIdentity Identity, Action Release)> GetIdentityAsync(string keyPath, string password, bool allowRawPem, CancellationToken cancellationToken)
    {
        byte[] fileBytes = await File.ReadAllBytesAsync(keyPath, cancellationToken);
        string tag = Tag("identity", keyPath, password, allowRawPem ? "raw" : "container", Convert.ToHexString(SHA256.HashData(fileBytes)));
        await _identityGate.WaitAsync(cancellationToken);
        try
        {
            lock (_gate)
            {
                ObjectDisposedException.ThrowIf(_disposed, this);
                if (_identity is not null && _identityTag == tag)
                {
                    return (_identity.Identity, _identity.Lease());
                }
            }

            // Decode like File.ReadAllText: a UTF-8 byte order mark is not part of the text.
            ReadOnlySpan<byte> content = fileBytes.AsSpan();
            if (content.StartsWith(Encoding.UTF8.Preamble))
            {
                content = content[Encoding.UTF8.Preamble.Length..];
            }

            VaultIdentity loaded = VaultIdentity.LoadFromText(Encoding.UTF8.GetString(content), password, allowRawPem, keyPath);
            lock (_gate)
            {
                if (_disposed)
                {
                    loaded.Dispose();
                    throw new ObjectDisposedException(nameof(VaultCredentialCache));
                }

                _identity?.Release();
                _identity = new SharedIdentity(loaded);
                _identityTag = tag;
                return (loaded, _identity.Lease());
            }
        }
        finally
        {
            _identityGate.Release();
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            ClearVaultKey();
            _identity?.Release();
            _identity = null;
            _identityTag = null;
            CryptographicOperations.ZeroMemory(_secret);
        }
    }

    private void ClearVaultKey()
    {
        if (_vaultKey is not null)
        {
            CryptographicOperations.ZeroMemory(_vaultKey);
        }

        _vaultKey = null;
        _vaultKeyTag = null;
    }

    private string VaultKeyTag(string vaultPath, string password, KdfInfo kdf)
    {
        return Tag("vault", vaultPath, password, JsonSerializer.Serialize(kdf, JsonOptions.Compact));
    }

    private string Tag(params string[] parts)
    {
        using IncrementalHash hmac = IncrementalHash.CreateHMAC(HashAlgorithmName.SHA256, _secret);
        foreach (string part in parts)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(part);
            hmac.AppendData(BitConverter.GetBytes(bytes.Length));
            hmac.AppendData(bytes);
        }

        return Convert.ToHexString(hmac.GetHashAndReset());
    }

    /// <summary>An identity shared by the cache and the contexts using it; disposed with the last lease.</summary>
    private sealed class SharedIdentity
    {
        private int _references = 1; // the cache's own reference

        public SharedIdentity(VaultIdentity identity)
        {
            Identity = identity;
        }

        public VaultIdentity Identity { get; }

        public Action Lease()
        {
            Interlocked.Increment(ref _references);
            int released = 0;
            return () =>
            {
                if (Interlocked.Exchange(ref released, 1) == 0)
                {
                    Release();
                }
            };
        }

        public void Release()
        {
            if (Interlocked.Decrement(ref _references) == 0)
            {
                Identity.Dispose();
            }
        }
    }
}
