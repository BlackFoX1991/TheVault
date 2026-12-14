namespace TheVault.Services;

/// <summary>
/// Segmented, lazily-loaded node index. Each directory's direct children are stored in their own
/// encrypted segment file; a node lives in exactly one segment - the one keyed by its
/// <see cref="VfsNode.ParentPath"/>. Operations that touch a single path or directory load only the
/// relevant segment(s) instead of the whole index, and only changed segments are written back. The
/// public surface intentionally mirrors the slice of <see cref="Dictionary{TKey,TValue}"/> the service
/// used before, so call sites are unchanged.
///
/// <para><b>Layout 1</b> (legacy, read-only here): <c>segments/&lt;hash(dirPath)&gt;.seg</c>, overwritten
/// in place. <b>Layout 2</b> (shadow paging): <c>segments/&lt;hash&gt;-&lt;digest tag&gt;.seg</c>. A changed
/// segment is written under a NEW name and the old file stays untouched until the metadata - the single
/// commit point - names the new one. Segments are found only through the MAC-protected manifest
/// (hash -&gt; packet digest), so files that are not listed are never read.</para>
/// </summary>
public sealed class VaultNodeStore
{
    private readonly string _vaultPath;
    private readonly byte[] _segmentKey;
    private readonly string _vaultId;

    // Layout 2: names come from the manifest; writes always go to new files.
    private bool _shadow;

    // Whether a loaded segment must match its manifest digest (always in layout 2; in layout 1 only once
    // the vault carries a manifest).
    private bool _verifyDigests;

    // Segment hash -> packet digest. Starts as the manifest of the loaded metadata (without "index") and
    // follows every segment this store writes or drops.
    private readonly Dictionary<string, string> _digests;

    // dirPath -> (childPath -> node) for segments that have been loaded into memory.
    private readonly Dictionary<string, Dictionary<string, VfsNode>> _cache = new(StringComparer.Ordinal);
    private readonly HashSet<string> _loaded = new(StringComparer.Ordinal);
    private readonly HashSet<string> _loadedHashes = new(StringComparer.Ordinal);

    // dirPath -> SHA-256 of the segment plaintext as it is on disk. A loaded segment whose serialization
    // still hashes to this value is unchanged and is not written again.
    private readonly Dictionary<string, byte[]> _persistedHashes = new(StringComparer.Ordinal);
    private bool _allLoaded;

    // Persisted total node count from the metadata (null for legacy vaults), plus the net number of
    // nodes added/removed through this store instance. baseline + delta is always the exact total -
    // every mutation goes through the indexer setter or Remove - so the count can be served without
    // loading (and decrypting) every segment. A null baseline forces a one-time full count.
    private readonly long? _baselineCount;
    private long _countDelta;

    public VaultNodeStore(string vaultPath, byte[] segmentKey, string vaultId, IReadOnlyDictionary<string, string>? expectedDigests = null,
        bool verifyDigests = false, long? baselineCount = null, bool shadowLayout = false)
    {
        _vaultPath = vaultPath;
        _segmentKey = segmentKey;
        _vaultId = vaultId;
        _digests = new Dictionary<string, string>(StringComparer.Ordinal);
        if (expectedDigests is not null)
        {
            foreach (KeyValuePair<string, string> entry in expectedDigests)
            {
                // "index" and record entries ("h:…", "t:…") are not node segments.
                if (entry.Key != IndexManifestKey && !entry.Key.Contains(':'))
                {
                    _digests[entry.Key] = entry.Value;
                }
            }
        }

        _shadow = shadowLayout;
        _verifyDigests = verifyDigests || shadowLayout;
        _baselineCount = baselineCount;
    }

    /// <summary>The manifest key of the encrypted index; every other key is a segment hash.</summary>
    internal const string IndexManifestKey = "index";

    /// <summary>Current segment digests (segment hash -> packet digest), including this store's writes.</summary>
    internal IReadOnlyDictionary<string, string> SegmentDigests => _digests;

    // --- Dictionary-compatible point operations ---------------------------------------------

    public bool TryGetValue(string path, [NotNullWhen(true)] out VfsNode? node)
    {
        Dictionary<string, VfsNode> segment = GetSegment(VfsPath.ParentOf(path));
        return segment.TryGetValue(path, out node);
    }

    public bool ContainsKey(string path)
    {
        return GetSegment(VfsPath.ParentOf(path)).ContainsKey(path);
    }

    public VfsNode this[string path]
    {
        get => TryGetValue(path, out VfsNode? node) ? node! : throw new KeyNotFoundException("Virtual path not found: " + path);
        set
        {
            Dictionary<string, VfsNode> segment = GetSegment(VfsPath.ParentOf(path));
            // Only a brand-new path changes the node count; overwriting an existing node does not.
            if (!segment.ContainsKey(path))
            {
                _countDelta++;
            }

            segment[path] = value;
        }
    }

    public bool Remove(string path)
    {
        string parent = VfsPath.ParentOf(path);
        Dictionary<string, VfsNode> segment = GetSegment(parent);
        if (!segment.TryGetValue(path, out VfsNode? node) || !segment.Remove(path))
        {
            return false;
        }

        _countDelta--;

        if (node.Type == "dir" && !string.Equals(path, parent, StringComparison.Ordinal))
        {
            // Load the directory's own child-listing segment so that, now emptied, it drops out of the
            // manifest on save.
            GetSegment(path);
        }

        return true;
    }

    /// <summary>
    /// Total node count. Served from the maintained counter (baseline + delta) without loading any
    /// segment when a baseline is known; falls back to a full enumeration only for legacy vaults that
    /// have no persisted count yet. Callers that need to force a full segment sweep (e.g. freshness
    /// verification) must enumerate explicitly via <see cref="All"/> rather than rely on this.
    /// </summary>
    public int Count => checked((int)GetMaintainedCount());

    /// <summary>
    /// The authoritative total node count to persist into the metadata. Equals baseline + delta when a
    /// baseline is known (no I/O); otherwise performs a one-time full enumeration to establish it.
    /// </summary>
    public long GetMaintainedCount()
    {
        return _baselineCount.HasValue
            ? _baselineCount.Value + _countDelta
            : All().LongCount();
    }

    // --- Bulk traversal (the enumeration seam) ----------------------------------------------

    public IEnumerable<VfsNode> Children(string dirPath)
    {
        return GetSegment(dirPath).Values
            .Where(n => !string.Equals(n.Path, dirPath, StringComparison.Ordinal))
            .ToList();
    }

    public IEnumerable<VfsNode> Subtree(string rootPath)
    {
        List<VfsNode> result = new List<VfsNode>();
        if (TryGetValue(rootPath, out VfsNode? root) && root is not null)
        {
            result.Add(root);
        }

        Stack<string> pending = new Stack<string>();
        pending.Push(rootPath);
        while (pending.Count > 0)
        {
            string dir = pending.Pop();
            foreach (VfsNode child in Children(dir))
            {
                result.Add(child);
                if (child.Type == "dir")
                {
                    pending.Push(child.Path);
                }
            }
        }

        return result;
    }

    public IEnumerable<VfsNode> All()
    {
        EnsureAllLoaded();
        return _cache.Values.SelectMany(segment => segment.Values).ToList();
    }

    public IEnumerable<string> AllPaths()
    {
        return All().Select(n => n.Path);
    }

    // --- Layout changes ---------------------------------------------------------------------

    /// <summary>
    /// Moves a layout-1 store to the shadow layout: every segment is loaded (and checked) under the old
    /// naming, then forgotten as "persisted", so the next save writes all of them under new names and
    /// <see cref="SegmentDigests"/> describes only the new files.
    /// </summary>
    internal void PrepareShadowRewrite()
    {
        EnsureAllLoaded();
        _shadow = true;
        _verifyDigests = true;
        _digests.Clear();
        _persistedHashes.Clear();
    }

    /// <summary>
    /// A copy of the complete node set bound to another segment key (password rotation). Nothing of the
    /// copy is persisted yet, so its first save writes every segment under the new key and new names.
    /// </summary>
    internal VaultNodeStore CreateRekeyedCopy(byte[] newSegmentKey)
    {
        EnsureAllLoaded();
        VaultNodeStore copy = new VaultNodeStore(_vaultPath, newSegmentKey, _vaultId, null, verifyDigests: true, GetMaintainedCount(), shadowLayout: true);
        foreach (KeyValuePair<string, Dictionary<string, VfsNode>> segment in _cache)
        {
            copy._cache[segment.Key] = segment.Value;
            copy._loaded.Add(segment.Key);
            copy._loadedHashes.Add(HashDir(segment.Key));
        }

        copy._allLoaded = true;
        return copy;
    }

    // --- Persistence ------------------------------------------------------------------------

    /// <summary>
    /// Writes every loaded segment whose content changed, each under a new file name (shadow layout).
    /// Nodes are frequently mutated in place after being fetched (ACL/KeySlot/ObjectName updates), so a
    /// change is detected by re-serializing the segment and comparing it with what is on disk. An emptied
    /// segment is dropped from the manifest; its old file, like every superseded file, is left for the
    /// garbage collection that runs after the metadata commit.
    /// </summary>
    public async Task<SegmentSaveResult> SaveDirtyAsync(CancellationToken cancellationToken)
    {
        if (!_shadow)
        {
            throw new InvalidOperationException("Layout-1 node segments are read-only; the vault must move to the shadow layout first.");
        }

        Dictionary<string, string> written = new(StringComparer.Ordinal);
        List<string> removed = new();
        foreach (string dirPath in _loaded.ToList())
        {
            string hash = HashDir(dirPath);
            Dictionary<string, VfsNode> segment = _cache[dirPath];
            if (segment.Count == 0)
            {
                _persistedHashes.Remove(dirPath);
                if (_digests.Remove(hash))
                {
                    removed.Add(hash);
                }

                continue;
            }

            NodeSegment payload = new NodeSegment
            {
                DirPath = dirPath,
                Children = segment.Values.ToList()
            };
            byte[] plaintext = JsonSerializer.SerializeToUtf8Bytes(payload, JsonOptions.Compact);
            try
            {
                byte[] plaintextHash = SHA256.HashData(plaintext);
                if (_digests.ContainsKey(hash)
                    && _persistedHashes.TryGetValue(dirPath, out byte[]? persisted)
                    && CryptographicOperations.FixedTimeEquals(persisted, plaintextHash))
                {
                    continue; // unchanged: the file named in the manifest stays valid
                }

                EncryptedPacket packet = CryptoService.EncryptJsonPacket(_segmentKey, plaintext, BuildAad(hash));
                string digest = CryptoService.PacketDigest(packet);
                await AtomicFile.WriteAllTextAsync(GetShadowSegmentPath(hash, digest), JsonSerializer.Serialize(packet, JsonOptions.Compact), Encoding.UTF8, cancellationToken);
                _digests[hash] = digest;
                _persistedHashes[dirPath] = plaintextHash;
                written[hash] = digest;
            }
            finally
            {
                CryptographicOperations.ZeroMemory(plaintext);
            }
        }

        return new SegmentSaveResult(written, removed);
    }

    // --- Internals --------------------------------------------------------------------------

    private Dictionary<string, VfsNode> GetSegment(string dirPath)
    {
        if (_cache.TryGetValue(dirPath, out Dictionary<string, VfsNode>? cached))
        {
            return cached;
        }

        string hash = HashDir(dirPath);
        Dictionary<string, VfsNode> segment = new(StringComparer.Ordinal);
        string? segmentPath = LocateSegmentFile(hash);
        if (segmentPath is not null)
        {
            (NodeSegment payload, byte[] plaintextHash) = DecodeSegmentFile(segmentPath, hash);
            foreach (VfsNode node in payload.Children)
            {
                segment[node.Path] = node;
            }

            _persistedHashes[dirPath] = plaintextHash;
        }

        _cache[dirPath] = segment;
        _loaded.Add(dirPath);
        _loadedHashes.Add(hash);
        return segment;
    }

    /// <summary>The file holding segment <paramref name="hash"/>, or <c>null</c> when it is empty.</summary>
    private string? LocateSegmentFile(string hash)
    {
        if (_shadow)
        {
            if (!_digests.TryGetValue(hash, out string? digest))
            {
                return null; // not in the manifest: the directory has no children
            }

            string path = GetShadowSegmentPath(hash, digest);
            if (!File.Exists(path))
            {
                throw new InvalidDataException(
                    ShadowStateDamaged($"Node segment '{Path.GetFileName(path)}' named by the state manifest is missing"));
            }

            return path;
        }

        string legacyPath = Path.Combine(_vaultPath, "segments", hash + ".seg");
        return File.Exists(legacyPath) ? legacyPath : null;
    }

    private void EnsureAllLoaded()
    {
        if (_allLoaded)
        {
            return;
        }

        if (_shadow)
        {
            foreach (KeyValuePair<string, string> entry in _digests.ToList())
            {
                if (_loadedHashes.Contains(entry.Key))
                {
                    continue; // keep already-loaded (possibly modified) in-memory state
                }

                string path = LocateSegmentFile(entry.Key)!;
                (NodeSegment payload, byte[] plaintextHash) = DecodeSegmentFile(path, entry.Key);
                if (!string.Equals(HashDir(payload.DirPath), entry.Key, StringComparison.Ordinal))
                {
                    throw new InvalidDataException(ShadowStateDamaged($"Node segment '{Path.GetFileName(path)}' belongs to another directory"));
                }

                AddLoadedSegment(payload, plaintextHash);
            }
        }
        else
        {
            string segmentsDirectory = Path.Combine(_vaultPath, "segments");
            if (Directory.Exists(segmentsDirectory))
            {
                foreach (string file in Directory.EnumerateFiles(segmentsDirectory, "*.seg"))
                {
                    string hash = Path.GetFileNameWithoutExtension(file);
                    if (!IsLegacySegmentHash(hash))
                    {
                        continue; // not a layout-1 segment name
                    }

                    (NodeSegment payload, byte[] plaintextHash) = DecodeSegmentFile(file, hash);
                    if (_loaded.Contains(payload.DirPath))
                    {
                        continue; // keep already-loaded (possibly modified) in-memory state
                    }

                    AddLoadedSegment(payload, plaintextHash);
                }
            }
        }

        _allLoaded = true;
    }

    private void AddLoadedSegment(NodeSegment payload, byte[] plaintextHash)
    {
        Dictionary<string, VfsNode> segment = new(StringComparer.Ordinal);
        foreach (VfsNode node in payload.Children)
        {
            segment[node.Path] = node;
        }

        _cache[payload.DirPath] = segment;
        _loaded.Add(payload.DirPath);
        _loadedHashes.Add(HashDir(payload.DirPath));
        _persistedHashes[payload.DirPath] = plaintextHash;
    }

    private (NodeSegment Payload, byte[] PlaintextHash) DecodeSegmentFile(string segmentPath, string expectedHash)
    {
        EncryptedPacket packet = JsonSerializer.Deserialize<EncryptedPacket>(File.ReadAllText(segmentPath, Encoding.UTF8), JsonOptions.Compact)
            ?? throw new InvalidDataException("Invalid node segment packet: " + segmentPath);
        VerifySegmentDigest(expectedHash, packet, segmentPath);
        byte[] plaintext = CryptoService.DecryptPacket(_segmentKey, packet, BuildAad(expectedHash));
        try
        {
            NodeSegment payload = JsonSerializer.Deserialize<NodeSegment>(plaintext, JsonOptions.Compact)
                ?? throw new InvalidDataException("Invalid node segment content: " + segmentPath);
            // Hash the document without its padding: that is what the writer compares against.
            return (payload, SHA256.HashData(plaintext.AsSpan(0, SizePadding.JsonLength(plaintext))));
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plaintext);
        }
    }

    private void VerifySegmentDigest(string hash, EncryptedPacket packet, string segmentPath)
    {
        if (!_verifyDigests)
        {
            return;
        }

        string name = Path.GetFileName(segmentPath);
        if (!_digests.TryGetValue(hash, out string? expected))
        {
            throw new InvalidDataException(_shadow
                ? ShadowStateDamaged($"Node segment '{name}' is not listed in the state manifest")
                : $"Node segment '{name}' is not listed in the freshness manifest (resurrected or injected). Run 'verify --repair' if this followed a crash.");
        }

        if (!string.Equals(expected, CryptoService.PacketDigest(packet), StringComparison.Ordinal))
        {
            throw new InvalidDataException(_shadow
                ? ShadowStateDamaged($"Node segment '{name}' does not match the state manifest")
                : $"Node segment '{name}' does not match the freshness manifest (rolled back or tampered). Run 'verify --repair' if this followed a crash.");
        }
    }

    private string GetShadowSegmentPath(string hash, string digest)
    {
        return Path.Combine(_vaultPath, "segments", ShadowSegmentFileName(hash, digest));
    }

    /// <summary>File name of a layout-2 segment: its directory hash plus a tag of its packet digest.</summary>
    internal static string ShadowSegmentFileName(string hash, string digest)
    {
        return hash + "-" + DigestFileTag(digest) + ".seg";
    }

    /// <summary>
    /// 32 lowercase hex characters derived from a packet digest. File names only need to differ between
    /// versions; integrity comes from comparing the full digest after reading.
    /// </summary>
    internal static string DigestFileTag(string digest)
    {
        byte[] bytes = Convert.FromBase64String(digest);
        return Convert.ToHexString(bytes, 0, 16).ToLowerInvariant();
    }

    /// <summary>Message for a layout-2 state file that does not match the manifest. Unlike layout 1, no
    /// crash can cause this (files are never overwritten), so there is nothing to repair.</summary>
    internal static string ShadowStateDamaged(string what)
    {
        return what + ": the vault was tampered with or its storage is damaged. Restore the vault folder from a backup.";
    }

    internal static bool IsLegacySegmentHash(string name)
    {
        return name.Length == 64 && name.All(char.IsAsciiHexDigitLower);
    }

    internal static string HashDir(string dirPath)
    {
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(VfsPath.Normalize(dirPath)))).ToLowerInvariant();
    }

    private byte[] BuildAad(string hash)
    {
        return Encoding.UTF8.GetBytes("TheVault.Segment:" + _vaultId + ":" + hash);
    }

    /// <summary>Outcome of a save: digests of the segments written this round (keyed by segment hash)
    /// and the hashes of segments that were emptied. <see cref="SegmentDigests"/> already reflects both.</summary>
    public readonly record struct SegmentSaveResult(IReadOnlyDictionary<string, string> Written, IReadOnlyList<string> Removed);

    private sealed class NodeSegment
    {
        public string DirPath { get; set; } = string.Empty;

        public List<VfsNode> Children { get; set; } = new List<VfsNode>();
    }
}
