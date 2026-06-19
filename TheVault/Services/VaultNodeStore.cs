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

    // dirPath -> (childPath -> node) for segments that have been loaded into memory.
    private readonly Dictionary<string, Dictionary<string, VfsNode>> _cache = new(StringComparer.Ordinal);
    private readonly HashSet<string> _loaded = new(StringComparer.Ordinal);
    private bool _allLoaded;

    public VaultNodeStore(string vaultPath, byte[] segmentKey, string vaultId)
    {
        _vaultPath = vaultPath;
        _segmentKey = segmentKey;
        _vaultId = vaultId;
    }

    // --- Dictionary-compatible point operations ---------------------------------------------

    public bool TryGetValue(string path, out VfsNode? node)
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
            GetSegment(VfsPath.ParentOf(path))[path] = value;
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

        if (node.Type == "dir" && !string.Equals(path, parent, StringComparison.Ordinal))
        {
            // Load the directory's own child-listing segment so that, now emptied, it is deleted on save.
            GetSegment(path);
        }

        return true;
    }

    public int Count => All().Count();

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
    public async Task SaveDirtyAsync(CancellationToken cancellationToken)
    {
        foreach (string dirPath in _loaded.ToList())
        {
            string segmentPath = GetSegmentPath(dirPath);
            Dictionary<string, VfsNode> segment = _cache[dirPath];
            if (segment.Count == 0)
            {
                if (File.Exists(segmentPath))
                {
                    File.Delete(segmentPath);
                }

                continue;
            }

            NodeSegment payload = new NodeSegment
            {
                DirPath = dirPath,
                Children = segment.Values.ToList()
            };
            byte[] plaintext = JsonSerializer.SerializeToUtf8Bytes(payload, JsonOptions.Compact);
            EncryptedPacket packet = CryptoService.EncryptAesGcm(_segmentKey, plaintext, BuildAad(HashDir(dirPath)));
            await AtomicFile.WriteAllTextAsync(segmentPath, JsonSerializer.Serialize(packet, JsonOptions.Compact), Encoding.UTF8, cancellationToken);
        }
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
        byte[] plaintext = CryptoService.DecryptAesGcm(_segmentKey, packet, BuildAad(expectedHash));
        return JsonSerializer.Deserialize<NodeSegment>(plaintext, JsonOptions.Compact)
            ?? throw new InvalidDataException("Invalid node segment content: " + segmentPath);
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

    private sealed class NodeSegment
    {
        public string DirPath { get; set; } = string.Empty;

        public List<VfsNode> Children { get; set; } = new List<VfsNode>();
    }
}
