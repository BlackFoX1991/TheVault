namespace TheVault.Services;

/// <summary>
/// Keyed, encrypted records kept beside the node index (file histories, trash items). Each record is its
/// own file, loaded only when asked for. Like node segments in layout 2, a changed record is written under
/// a new name (<c>&lt;folder&gt;/&lt;hash(key)&gt;-&lt;digest tag&gt;.rec</c>), its digest goes into the state
/// manifest as <c>&lt;prefix&gt;&lt;key&gt;</c>, and only the metadata write commits it; superseded files
/// are collected afterwards. A record whose file does not match its manifest digest is refused.
/// </summary>
internal sealed class VaultRecordStore<T> where T : class
{
    private readonly string _vaultPath;
    private readonly string _folder;
    private readonly string _prefix;
    private readonly string _kind;
    private readonly string _vaultId;
    private readonly byte[] _key;
    private readonly Func<T, string> _keyOf;

    // key -> digest of the committed (or this session's written) record.
    private readonly Dictionary<string, string> _digests = new(StringComparer.Ordinal);
    // key -> record loaded or changed this session; null marks a removed record.
    private readonly Dictionary<string, T?> _cache = new(StringComparer.Ordinal);
    private readonly HashSet<string> _dirty = new(StringComparer.Ordinal);

    public VaultRecordStore(string vaultPath, string folder, string prefix, string kind, byte[] key, string vaultId,
        IReadOnlyDictionary<string, string> manifest, Func<T, string> keyOf)
    {
        _vaultPath = vaultPath;
        _folder = folder;
        _prefix = prefix;
        _kind = kind;
        _vaultId = vaultId;
        _key = key;
        _keyOf = keyOf;
        foreach ((string name, string digest) in manifest)
        {
            if (name.StartsWith(prefix, StringComparison.Ordinal))
            {
                _digests[name[prefix.Length..]] = digest;
            }
        }
    }

    /// <summary>Keys of all records that exist (committed or added this session, minus removed ones).</summary>
    public IEnumerable<string> Keys => _digests.Keys.Where(key => !_cache.TryGetValue(key, out T? value) || value is not null)
        .Concat(_cache.Where(entry => entry.Value is not null && !_digests.ContainsKey(entry.Key)).Select(entry => entry.Key))
        .ToList();

    public bool Contains(string key) => _cache.TryGetValue(key, out T? cached) ? cached is not null : _digests.ContainsKey(key);

    /// <summary>The record for <paramref name="key"/>, loaded and verified on first use; <c>null</c> if none.</summary>
    public T? Get(string key)
    {
        if (_cache.TryGetValue(key, out T? cached))
        {
            return cached;
        }
        if (!_digests.TryGetValue(key, out string? digest))
        {
            return null;
        }

        string path = FilePath(key, digest);
        if (!File.Exists(path))
        {
            throw new InvalidDataException(VaultNodeStore.ShadowStateDamaged($"{_kind} record '{Path.GetFileName(path)}' named by the state manifest is missing"));
        }
        EncryptedPacket packet = JsonSerializer.Deserialize<EncryptedPacket>(File.ReadAllText(path, Encoding.UTF8), JsonOptions.Compact)
            ?? throw new InvalidDataException($"Invalid {_kind} record packet: {path}");
        if (!string.Equals(CryptoService.PacketDigest(packet), digest, StringComparison.Ordinal))
        {
            throw new InvalidDataException(VaultNodeStore.ShadowStateDamaged($"{_kind} record '{Path.GetFileName(path)}' does not match the state manifest"));
        }
        byte[] plaintext = CryptoService.DecryptPacket(_key, packet, Aad(key));
        try
        {
            T record = JsonSerializer.Deserialize<T>(plaintext, JsonOptions.Compact) ?? throw new InvalidDataException($"Invalid {_kind} record: {path}");
            if (!string.Equals(_keyOf(record), key, StringComparison.Ordinal))
            {
                throw new InvalidDataException(VaultNodeStore.ShadowStateDamaged($"{_kind} record '{Path.GetFileName(path)}' belongs to another key"));
            }
            _cache[key] = record;
            return record;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plaintext);
        }
    }

    /// <summary>Stores <paramref name="record"/> under its key (written by the next <see cref="SaveAsync"/>).</summary>
    public void Set(T record)
    {
        string key = _keyOf(record);
        _cache[key] = record;
        _dirty.Add(key);
    }

    /// <summary>Marks a loaded record as changed.</summary>
    public void Touch(string key)
    {
        if (_cache.TryGetValue(key, out T? record) && record is not null)
        {
            _dirty.Add(key);
        }
    }

    public void Remove(string key)
    {
        if (!Contains(key))
        {
            return;
        }
        _cache[key] = null;
        _dirty.Add(key);
    }

    /// <summary>Every record, loading the ones not loaded yet.</summary>
    public IEnumerable<T> All() => Keys.Select(key => Get(key)!).ToList();

    /// <summary>Writes changed records as new files and drops removed ones from the manifest.</summary>
    public async Task SaveAsync(CancellationToken cancellationToken)
    {
        foreach (string key in _dirty.ToList())
        {
            T? record = _cache[key];
            if (record is null)
            {
                _digests.Remove(key);
                _cache.Remove(key);
                continue;
            }

            byte[] plaintext = JsonSerializer.SerializeToUtf8Bytes(record, JsonOptions.Compact);
            try
            {
                EncryptedPacket packet = CryptoService.EncryptJsonPacket(_key, plaintext, Aad(key));
                string digest = CryptoService.PacketDigest(packet);
                Directory.CreateDirectory(Path.Combine(_vaultPath, _folder));
                await AtomicFile.WriteAllTextAsync(FilePath(key, digest), JsonSerializer.Serialize(packet, JsonOptions.Compact), Encoding.UTF8, cancellationToken);
                _digests[key] = digest;
            }
            finally
            {
                CryptographicOperations.ZeroMemory(plaintext);
            }
        }
        _dirty.Clear();
    }

    /// <summary>The manifest entries (<c>&lt;prefix&gt;&lt;key&gt;</c> → digest) of the committed records.</summary>
    public IEnumerable<KeyValuePair<string, string>> ManifestEntries =>
        _digests.Select(entry => new KeyValuePair<string, string>(_prefix + entry.Key, entry.Value));

    /// <summary>A copy that writes every record again under <paramref name="newKey"/> (password change).</summary>
    public VaultRecordStore<T> CreateRekeyedCopy(byte[] newKey)
    {
        var copy = new VaultRecordStore<T>(_vaultPath, _folder, _prefix, _kind, newKey, _vaultId, new Dictionary<string, string>(), _keyOf);
        foreach (T record in All())
        {
            copy.Set(record);
        }
        return copy;
    }

    /// <summary>File names (in <see cref="Folder"/>) the given manifest refers to with this store's prefix.</summary>
    public static HashSet<string> LiveFileNames(IReadOnlyDictionary<string, string> manifest, string prefix) =>
        manifest.Where(entry => entry.Key.StartsWith(prefix, StringComparison.Ordinal))
            .Select(entry => FileName(entry.Key[prefix.Length..], entry.Value))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

    private static string FileName(string key, string digest) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(key)))[..32] + "-" + VaultNodeStore.DigestFileTag(digest) + ".rec";

    private string FilePath(string key, string digest) => Path.Combine(_vaultPath, _folder, FileName(key, digest));

    private byte[] Aad(string key) => Encoding.UTF8.GetBytes("TheVault.Record:" + _kind + ":" + _vaultId + ":" + key);
}
