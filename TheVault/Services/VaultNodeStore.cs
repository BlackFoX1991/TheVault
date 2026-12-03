namespace TheVault.Services;

/// <summary>
/// Segmented, lazily-loaded node index. Each directory's direct children are stored in their own
/// encrypted segment file (<c>segments/&lt;hash(dirPath)&gt;.seg</c>); a node lives in exactly one
/// segment - the one keyed by its <see cref="VfsNode.ParentPath"/>. Operations that touch a single
/// path or directory load only the relevant segment(s) instead of the whole index, and only changed
/// segments are written back. The public surface intentionally mirrors the slice of
/// <see cref="Dictionary{TKey,TValue}"/> the service used before, so call sites are unchanged.
/// </summary>
public sealed class VaultNodeStore
{
    private readonly string _vaultPath;
    private readonly byte[] _segmentKey;
    private readonly string _vaultId;

    // Expected per-segment content digests from the MAC-protected freshness manifest. When
    // verification is enabled, a loaded segment whose digest is absent or does not match is rejected
    // as a rollback/resurrection of an old segment file.
    private readonly IReadOnlyDictionary<string, string> _expectedDigests;
    private readonly bool _verifyDigests;

    // dirPath -> (childPath -> node) for segments that have been loaded into memory.
    private readonly Dictionary<string, Dictionary<string, VfsNode>> _cache = new(StringComparer.Ordinal);
    private readonly HashSet<string> _loaded = new(StringComparer.Ordinal);
    private bool _allLoaded;

    // Persisted total node count from the metadata (null for legacy vaults), plus the net number of
    // nodes added/removed through this store instance. baseline + delta is always the exact total -
    // every mutation goes through the indexer setter or Remove - so the count can be served without
    // loading (and decrypting) every segment. A null baseline forces a one-time full count.
    private readonly long? _baselineCount;
    private long _countDelta;

    public VaultNodeStore(string vaultPath, byte[] segmentKey, string vaultId, IReadOnlyDictionary<string, string>? expectedDigests = null, bool verifyDigests = false, long? baselineCount = null)
    {
        _vaultPath = vaultPath;
        _segmentKey = segmentKey;
        _vaultId = vaultId;
        _expectedDigests = expectedDigests ?? new Dictionary<string, string>(StringComparer.Ordinal);
        _verifyDigests = verifyDigests;
        _baselineCount = baselineCount;
    }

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
            // Load the directory's own child-listing segment so that, now emptied, it is deleted on save.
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

    // --- Persistence ------------------------------------------------------------------------

    /// <summary>
    /// Writes back every loaded segment. Nodes are frequently mutated in place after being fetched
    /// (e.g. ACL/KeySlot/ObjectName updates), which a per-field dirty flag would miss; persisting all
    /// segments that this operation touched is correct regardless of how they were changed. Read-only
    /// operations never call this (they do not save), so reads stay free of writes. An emptied segment
    /// (its directory or all its children were removed) is deleted.
    /// </summary>
    public async Task<SegmentSaveResult> SaveDirtyAsync(CancellationToken cancellationToken)
    {
        Dictionary<string, string> written = new(StringComparer.Ordinal);
        List<string> removed = new();
        foreach (string dirPath in _loaded.ToList())
        {
            string hash = HashDir(dirPath);
            string segmentPath = GetSegmentPath(dirPath);
            Dictionary<string, VfsNode> segment = _cache[dirPath];
            if (segment.Count == 0)
            {
                if (File.Exists(segmentPath))
                {
                    File.Delete(segmentPath);
                }

                removed.Add(hash);
                continue;
            }

            NodeSegment payload = new NodeSegment
            {
                DirPath = dirPath,
                Children = segment.Values.ToList()
            };
            byte[] plaintext = JsonSerializer.SerializeToUtf8Bytes(payload, JsonOptions.Compact);
            EncryptedPacket packet = CryptoService.EncryptPacket(_segmentKey, plaintext, BuildAad(hash));
            await AtomicFile.WriteAllTextAsync(segmentPath, JsonSerializer.Serialize(packet, JsonOptions.Compact), Encoding.UTF8, cancellationToken);
            written[hash] = CryptoService.PacketDigest(packet);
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

        Dictionary<string, VfsNode> segment = LoadSegmentFromDisk(dirPath, GetSegmentPath(dirPath));
        _cache[dirPath] = segment;
        _loaded.Add(dirPath);
        return segment;
    }

    private Dictionary<string, VfsNode> LoadSegmentFromDisk(string dirPath, string segmentPath)
    {
        Dictionary<string, VfsNode> segment = new(StringComparer.Ordinal);
        if (!File.Exists(segmentPath))
        {
            return segment;
        }

        NodeSegment payload = DecodeSegmentFile(segmentPath, HashDir(dirPath));
        foreach (VfsNode node in payload.Children)
        {
            segment[node.Path] = node;
        }

        return segment;
    }

    private void EnsureAllLoaded()
    {
        if (_allLoaded)
        {
            return;
        }

        string segmentsDirectory = Path.Combine(_vaultPath, "segments");
        if (Directory.Exists(segmentsDirectory))
        {
            foreach (string file in Directory.EnumerateFiles(segmentsDirectory, "*.seg"))
            {
                string hash = Path.GetFileNameWithoutExtension(file);
                NodeSegment payload = DecodeSegmentFile(file, hash);
                if (_loaded.Contains(payload.DirPath))
                {
                    continue; // keep already-loaded (possibly dirty) in-memory state
                }

                Dictionary<string, VfsNode> segment = new(StringComparer.Ordinal);
                foreach (VfsNode node in payload.Children)
                {
                    segment[node.Path] = node;
                }

                _cache[payload.DirPath] = segment;
                _loaded.Add(payload.DirPath);
            }
        }

        _allLoaded = true;
    }

    private NodeSegment DecodeSegmentFile(string segmentPath, string expectedHash)
    {
        EncryptedPacket packet = JsonSerializer.Deserialize<EncryptedPacket>(File.ReadAllText(segmentPath, Encoding.UTF8), JsonOptions.Compact)
            ?? throw new InvalidDataException("Invalid node segment packet: " + segmentPath);
        VerifySegmentDigest(expectedHash, packet, segmentPath);
        byte[] plaintext = CryptoService.DecryptPacket(_segmentKey, packet, BuildAad(expectedHash));
        return JsonSerializer.Deserialize<NodeSegment>(plaintext, JsonOptions.Compact)
            ?? throw new InvalidDataException("Invalid node segment content: " + segmentPath);
    }

    private void VerifySegmentDigest(string hash, EncryptedPacket packet, string segmentPath)
    {
        if (!_verifyDigests)
        {
            return;
        }

        if (!_expectedDigests.TryGetValue(hash, out string? expected))
        {
            throw new InvalidDataException(
                $"Node segment '{Path.GetFileName(segmentPath)}' is not listed in the freshness manifest (resurrected or injected). Run 'verify --repair' if this followed a crash.");
        }

        if (!string.Equals(expected, CryptoService.PacketDigest(packet), StringComparison.Ordinal))
        {
            throw new InvalidDataException(
                $"Node segment '{Path.GetFileName(segmentPath)}' does not match the freshness manifest (rolled back or tampered). Run 'verify --repair' if this followed a crash.");
        }
    }

    private string GetSegmentPath(string dirPath)
    {
        return Path.Combine(_vaultPath, "segments", HashDir(dirPath) + ".seg");
    }

    private static string HashDir(string dirPath)
    {
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(VfsPath.Normalize(dirPath)))).ToLowerInvariant();
    }

    private byte[] BuildAad(string hash)
    {
        return Encoding.UTF8.GetBytes("TheVault.Segment:" + _vaultId + ":" + hash);
    }

    /// <summary>Outcome of a save: digests of the segments written this round (keyed by segment hash)
    /// and the hashes of segments that were emptied/deleted. Feeds the metadata freshness manifest.</summary>
    public readonly record struct SegmentSaveResult(IReadOnlyDictionary<string, string> Written, IReadOnlyList<string> Removed);

    private sealed class NodeSegment
    {
        public string DirPath { get; set; } = string.Empty;

        public List<VfsNode> Children { get; set; } = new List<VfsNode>();
    }
}
