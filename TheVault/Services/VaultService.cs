namespace TheVault.Services;

public sealed partial class VaultService : IDisposable
{
    // Optional per-session cache of the vault key and the decrypted private key (see VaultCredentialCache).
    private readonly VaultCredentialCache? _credentials;

    public VaultService()
    {
    }

    /// <summary>
    /// With <paramref name="cacheCredentials"/>, the vault key and the decrypted private key are derived
    /// once and reused by later calls of this instance until it is disposed (an API client or a REPL
    /// session). Without it, every call derives them anew.
    /// </summary>
    public VaultService(bool cacheCredentials)
    {
        _credentials = cacheCredentials ? new VaultCredentialCache() : null;
    }

    /// <summary>Zeroes the cached vault key and releases the cached private key.</summary>
    public void Dispose()
    {
        _credentials?.Dispose();
    }

    private static readonly string[] AllRights = new string[7] { "read", "write", "create", "delete", "list", "admin", "owner" };

    public void Init(CommandLine cli)
    {
        InitAsync(cli).GetAwaiter().GetResult();
    }

    public void Info(CommandLine cli)
    {
        InfoAsync(cli).GetAwaiter().GetResult();
    }

    public async Task InfoAsync(CommandLine cli, CancellationToken cancellationToken = default)
    {
        string vaultPath = FullPath(cli.Need("path"));
        await using IAsyncDisposable access = await AcquireVaultReadAsync(vaultPath, cancellationToken);
        VaultMetadata vaultMetadata = await LoadMetadataAsync(vaultPath, cancellationToken);
        VaultOutput.Write("Format: " + vaultMetadata.Format);
        VaultOutput.Write("Version: " + vaultMetadata.Version);
        VaultOutput.Write("Crypto profile: " + vaultMetadata.CryptoProfile);
        VaultOutput.Write("VaultId: " + vaultMetadata.VaultId);
        VaultOutput.Write("IndexFile: " + vaultMetadata.IndexFile);
        VaultOutput.Write("KDF: " + vaultMetadata.Kdf.Algorithm + ", iterations=" + vaultMetadata.Kdf.Iterations);
        string? text = cli.Get("pass");
        if (!string.IsNullOrWhiteSpace(text))
        {
            byte[] vaultKey = CryptoService.DeriveKey(text, vaultMetadata.Kdf);
            try
            {
                // Verifying the MAC also decrypts the confidential fields (owner, name, created, ...).
                VerifyMetadataMac(vaultMetadata, vaultKey);
                VaultOutput.Write("CreatedUtc: " + vaultMetadata.CreatedUtc);
                VaultOutput.Write("OwnerId: " + vaultMetadata.OwnerId);
                VaultOutput.Write("Signed rights: " + (vaultMetadata.PermissionsSigned
                    ? "enforced"
                    : "not enforced (the owner turns them on with 'sign-permissions')"));
                if (!string.IsNullOrWhiteSpace(vaultMetadata.Name))
                {
                    VaultOutput.Write("Name: " + vaultMetadata.Name);
                }

                VaultIndex vaultIndex = await LoadIndexAsync(vaultPath, vaultMetadata, vaultKey, cancellationToken);
                VaultOutput.Write("Nodes: " + vaultIndex.Nodes.Count);
                VaultOutput.Write("Users: " + vaultIndex.Users.Count);
                VaultOutput.Write("Journal entries: " + await CountJournalEntriesAsync(vaultPath, vaultKey, vaultMetadata, cancellationToken));
            }
            finally
            {
                CryptographicOperations.ZeroMemory(vaultKey);
            }
        }
    }

    public void MakeDirectory(CommandLine cli, VaultExecutionOptions? options = null)
    {
        MakeDirectoryAsync(cli, options).GetAwaiter().GetResult();
    }

    /// <summary>Imports 'src' into 'vpath'; returns the vault path it was imported to.</summary>
    public string ImportFile(CommandLine cli, VaultExecutionOptions? options = null)
    {
        return ImportFileAsync(cli, options).GetAwaiter().GetResult();
    }

    public void WriteFile(CommandLine cli, VaultExecutionOptions? options = null)
    {
        WriteFileAsync(cli, options).GetAwaiter().GetResult();
    }

    public void WriteFileBytes(CommandLine cli, byte[] content, VaultExecutionOptions? options = null)
    {
        WriteFileBytesAsync(cli, content, options).GetAwaiter().GetResult();
    }

    public byte[] ReadFileBytes(CommandLine cli)
    {
        return ReadFileBytesAsync(cli).GetAwaiter().GetResult();
    }

    public void Cat(CommandLine cli)
    {
        VaultOutput.Write(Encoding.UTF8.GetString(ReadFileBytes(cli)));
    }

    public void ExportFile(CommandLine cli, VaultExecutionOptions? options = null)
    {
        ExportFileAsync(cli, options).GetAwaiter().GetResult();
    }

    public void Copy(CommandLine cli, VaultExecutionOptions? options = null)
    {
        CopyAsync(cli, options).GetAwaiter().GetResult();
    }

    public void Move(CommandLine cli, VaultExecutionOptions? options = null)
    {
        MoveAsync(cli, options).GetAwaiter().GetResult();
    }

    public void Delete(CommandLine cli, VaultExecutionOptions? options = null)
    {
        DeleteAsync(cli, options).GetAwaiter().GetResult();
    }

    public void List(CommandLine cli)
    {
        ListAsync(cli).GetAwaiter().GetResult();
    }

    public async Task ListAsync(CommandLine cli, CancellationToken cancellationToken = default)
    {
        await using IAsyncDisposable access = await AcquireReadAccessAsync(cli, cancellationToken);
        using VaultContext vaultContext = await LoadContextAsync(cli, cancellationToken);
        string path = VfsPath.Normalize(cli.Get("vpath", "/"));
        EnsureDirectory(vaultContext.Index, path);
        EnsureRight(vaultContext, path, "list");
        foreach (VfsNode item in (from n in EnumerateChildren(vaultContext.Index, path)
                                  orderby n.Type
                                  select n).ThenBy<VfsNode, string>((VfsNode n) => n.Name, StringComparer.OrdinalIgnoreCase).ToList())
        {
            VaultContentStatus? status = ContentStatusForView(vaultContext, item);
            VaultOutput.Write(((item.Type == "dir") ? "<DIR>" : item.Size.ToString().PadLeft(8)) + "  " + item.Name
                + (status is VaultContentStatus.Invalid or VaultContentStatus.Unsigned ? "  [unverified]" : string.Empty));
        }
    }

    public void Tree(CommandLine cli)
    {
        TreeAsync(cli).GetAwaiter().GetResult();
    }

    public async Task TreeAsync(CommandLine cli, CancellationToken cancellationToken = default)
    {
        await using IAsyncDisposable access = await AcquireReadAccessAsync(cli, cancellationToken);
        using VaultContext vaultContext = await LoadContextAsync(cli, cancellationToken);
        string path = VfsPath.Normalize(cli.Get("vpath", "/"));
        EnsureDirectory(vaultContext.Index, path);
        EnsureRight(vaultContext, path, "list");
        PrintTree(vaultContext, path, "");
    }

    public bool CanEnterDirectory(CommandLine cli, string vpath)
    {
        return CanEnterDirectoryAsync(cli, vpath).GetAwaiter().GetResult();
    }

    public void Grant(CommandLine cli)
    {
        GrantAsync(cli).GetAwaiter().GetResult();
    }

    public void Revoke(CommandLine cli)
    {
        RevokeAsync(cli).GetAwaiter().GetResult();
    }

    public void Users(CommandLine cli)
    {
        UsersAsync(cli).GetAwaiter().GetResult();
    }

    public async Task UsersAsync(CommandLine cli, CancellationToken cancellationToken = default)
    {
        await using IAsyncDisposable access = await AcquireReadAccessAsync(cli, cancellationToken);
        using VaultContext vaultContext = await LoadContextAsync(cli, cancellationToken);
        foreach (UserEntry item in vaultContext.Index.Users.Values.OrderBy<UserEntry, string>((UserEntry u) => u.Name, StringComparer.OrdinalIgnoreCase))
        {
            VaultOutput.Write(item.Name + "  " + item.Id);
        }
    }

    public void ProtectKey(CommandLine cli)
    {
        ProtectKeyAsync(cli).GetAwaiter().GetResult();
    }

    public void KeyGen(CommandLine cli)
    {
        KeyGenAsync(cli).GetAwaiter().GetResult();
    }

    public void ExportPublicKey(CommandLine cli)
    {
        ExportPublicKeyAsync(cli).GetAwaiter().GetResult();
    }

    public VaultSessionInfo GetSessionInfo(CommandLine cli)
    {
        return GetSessionInfoAsync(cli).GetAwaiter().GetResult();
    }

    public VaultOverview GetOverview(CommandLine cli)
    {
        return GetOverviewAsync(cli).GetAwaiter().GetResult();
    }

    public string GetPreferredStartDirectory(CommandLine cli)
    {
        return GetPreferredStartDirectoryAsync(cli).GetAwaiter().GetResult();
    }

    public VaultDirectoryView BrowseDirectory(CommandLine cli)
    {
        return BrowseDirectoryAsync(cli).GetAwaiter().GetResult();
    }

    public VaultNodeDetails GetNodeDetails(CommandLine cli)
    {
        return GetNodeDetailsAsync(cli).GetAwaiter().GetResult();
    }

    public List<VaultUserView> GetUsersView(CommandLine cli)
    {
        return GetUsersViewAsync(cli).GetAwaiter().GetResult();
    }

    public VaultFileContent ReadFileContent(CommandLine cli)
    {
        return ReadFileContentAsync(cli).GetAwaiter().GetResult();
    }

    private static void CreateDirectoryNode(VaultContext ctx, string path, string? journalType)
    {
        if (path == "/")
        {
            throw new InvalidOperationException("Root already exists.");
        }
        VfsPath.ValidateNewName(path);
        EnsureDestinationAvailable(ctx, path);
        VfsNode folder = new VfsNode
        {
            Type = "dir",
            Name = VfsPath.NameOf(path),
            Path = path,
            ParentPath = VfsPath.ParentOf(path),
            Acl = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase) { [ctx.ActorId] = AllRights.ToList() }
        };
        // The creator's rights on his folder rest on the creator rule (he may create in the parent).
        AssignCreatedNodeId(ctx, folder);
        SignFolderGrant(ctx, folder, ctx.ActorId, creator: true);
        ctx.Index.Nodes[path] = folder;
        if (!string.IsNullOrWhiteSpace(journalType))
        {
            AddJournal(ctx, journalType, path, new
            {
                type = journalType,
                path = path
            });
        }
    }

    private static string ResolveImportDestination(VaultIndex index, string requestedVpath, string sourcePath)
    {
        if (!index.Nodes.TryGetValue(requestedVpath, out VfsNode? value))
        {
            return requestedVpath;
        }
        if (value.Type != "dir")
        {
            throw new InvalidOperationException("Virtual path already exists: " + requestedVpath);
        }
        return VfsPath.Normalize(requestedVpath + "/" + GetImportSourceName(sourcePath));
    }

    private static string GetImportSourceName(string sourcePath)
    {
        string fileName = Path.GetFileName(Path.TrimEndingDirectorySeparator(sourcePath));
        if (!string.IsNullOrWhiteSpace(fileName))
        {
            return fileName;
        }
        throw new InvalidOperationException("The source path must point to a file or directory, not a filesystem root.");
    }

    private static byte[] GetFileKeyForActor(VaultContext ctx, VfsNode node)
    {
        if (!node.KeySlots.TryGetValue(ctx.ActorId, out KeySlot? value))
        {
            throw new UnauthorizedAccessException("No encrypted file key slot exists for the current private key.");
        }
        return ctx.Identity.UnwrapFileKey(value);
    }

    /// <summary>
    /// Slots for a newly created <paramref name="file"/> (its id already assigned): the creator (with a
    /// signed creator grant) and the owner directly, then everyone with read/write through the folder grants
    /// above it as inherited (which also replaces the creator's or owner's slot when they are part of that
    /// chain, as before origins existed).
    /// </summary>
    private static Dictionary<string, KeySlot> BuildInitialFileKeySlots(VaultContext ctx, VfsNode file, byte[] fileKey)
    {
        Dictionary<string, KeySlot> dictionary = new Dictionary<string, KeySlot>(StringComparer.OrdinalIgnoreCase);
        UpsertFileKeySlot(ctx.Metadata.CryptoProfile, dictionary, ctx.ActorId, ResolvePublicPem(ctx, ctx.ActorId), AllRights, fileKey, KeySlotOrigin.Direct);
        if (!IsOwner(ctx, ctx.ActorId))
            dictionary[ctx.ActorId].Grant = SignGrant(ctx, file, ctx.ActorId, AllRights, creator: true);
        UpsertFileKeySlot(ctx.Metadata.CryptoProfile, dictionary, ctx.Metadata.OwnerId, ResolvePublicPem(ctx, ctx.Metadata.OwnerId), AllRights, fileKey, KeySlotOrigin.Direct);
        foreach (KeyValuePair<string, List<string>> item in InheritedFileRights(ctx, file.Path))
        {
            string publicPem = ResolvePublicPem(ctx, item.Key);
            UpsertFileKeySlot(ctx.Metadata.CryptoProfile, dictionary, item.Key, publicPem, item.Value, fileKey, KeySlotOrigin.Inherited);
        }
        return dictionary;
    }

    private static bool IsOwner(VaultContext ctx, string userId) =>
        userId.Equals(ctx.Metadata.OwnerId, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Gives every slot written before origins existed an origin, judged against the CURRENT folder ACLs
    /// (call this before changing ACLs or moving): a user who has read/write through the folders above
    /// the file is treated as inherited, anyone else as a direct grant.
    /// </summary>
    private static void ResolveLegacySlotOrigins(VaultContext ctx, IEnumerable<VfsNode> files)
    {
        foreach (VfsNode file in files)
        {
            foreach ((string userId, KeySlot slot) in file.KeySlots)
            {
                if (slot.Origin is null)
                {
                    slot.Origin = RequiresFileKey(GetInheritedDirectoryRightsForUser(ctx.Index, file.Path, userId))
                        ? KeySlotOrigin.Inherited
                        : KeySlotOrigin.Direct;
                }
            }
        }
    }

    /// <summary>
    /// Brings a file's inherited slots in line with the folder ACLs above its current path: inherited
    /// slots of users who no longer inherit read/write are removed, rights of the rest are updated, and
    /// (when <paramref name="addMissing"/>) users who newly inherit access receive a slot. Direct slots and
    /// the owner's slot are never touched. Adding a slot needs the file key, i.e. a slot of the acting
    /// user; without one the whole operation is refused. Legacy slots must be resolved first
    /// (<see cref="ResolveLegacySlotOrigins"/>).
    /// </summary>
    private static void RecomputeInheritedSlots(VaultContext ctx, VfsNode file, bool addMissing, string? addOnlyUser = null)
    {
        Dictionary<string, List<string>> desired = InheritedFileRights(ctx, file.Path);
        bool changed = false;
        foreach ((string userId, KeySlot slot) in file.KeySlots.ToList())
        {
            if (IsOwner(ctx, userId) || slot.Origin != KeySlotOrigin.Inherited)
            {
                continue;
            }

            if (desired.TryGetValue(userId, out List<string>? rights))
            {
                if (!slot.Rights.ToHashSet(StringComparer.OrdinalIgnoreCase).SetEquals(rights))
                {
                    slot.Rights = rights;
                    changed = true;
                }
            }
            else
            {
                file.KeySlots.Remove(userId);
                changed = true;
            }
        }

        if (addMissing)
        {
            byte[]? fileKey = null;
            try
            {
                foreach ((string userId, List<string> rights) in desired)
                {
                    if (file.KeySlots.ContainsKey(userId)
                        || (addOnlyUser is not null && !userId.Equals(addOnlyUser, StringComparison.OrdinalIgnoreCase)))
                    {
                        continue;
                    }

                    if (fileKey is null)
                    {
                        if (!file.KeySlots.ContainsKey(ctx.ActorId))
                        {
                            throw new UnauthorizedAccessException(
                                $"'{file.Path}' would have to be shared with users of its new location, but your key cannot decrypt it. " +
                                "Ask someone with read access to the file to do this.");
                        }

                        fileKey = GetFileKeyForActor(ctx, file);
                    }

                    UpsertFileKeySlot(ctx.Metadata.CryptoProfile, file.KeySlots, userId, ResolvePublicPem(ctx, userId), rights, fileKey, KeySlotOrigin.Inherited);
                    changed = true;
                }
            }
            finally
            {
                if (fileKey is not null)
                {
                    CryptographicOperations.ZeroMemory(fileKey);
                }
            }
        }

        if (changed)
        {
            file.ModifiedUtc = UtcNow.ToString("O");
            // Whoever lost the current file also loses its earlier versions.
            ConstrainVersionSlots(ctx, file);
        }
    }

    /// <summary>Recomputes the inherited slots of every file at or below <paramref name="path"/>.</summary>
    private static void RecomputeInheritedSlotsInSubtree(VaultContext ctx, string path, bool addMissing, string? addOnlyUser = null)
    {
        foreach (VfsNode file in EnumerateSubtree(ctx.Index, path).Where(n => n.Type == "file").ToList())
        {
            RecomputeInheritedSlots(ctx, file, addMissing, addOnlyUser);
        }
    }

    /// <summary>
    /// Re-encrypts nothing but replaces the file key: wraps <paramref name="newFileKey"/> for every current
    /// slot holder (keeping rights, origin and grant). Used on every content write, so a user whose slot was
    /// removed cannot decrypt later versions even with a copy of the old wrapped key. In a vault that
    /// enforces signatures, slots that no valid grant backs (forged ones) get no new key.
    /// </summary>
    private static Dictionary<string, KeySlot> RewrapSlotsWithNewKey(VaultContext ctx, VfsNode file, byte[] newFileKey)
    {
        Dictionary<string, KeySlot> slots = new(StringComparer.OrdinalIgnoreCase);
        foreach ((string userId, KeySlot slot) in file.KeySlots)
        {
            if (!IsSlotBacked(ctx, file, userId))
                continue;
            using VaultIdentity recipient = VaultIdentity.ImportPublicKey(ResolvePublicPem(ctx, userId));
            EnsureProfile(recipient, ctx.Metadata.CryptoProfile);
            KeySlot fresh = recipient.WrapFileKey(newFileKey, NormalizeRights(slot.Rights));
            fresh.Origin = slot.Origin;
            fresh.Grant = slot.Grant;
            slots[userId] = fresh;
        }

        if (!slots.ContainsKey(ctx.Metadata.OwnerId))
        {
            UpsertFileKeySlot(ctx.Metadata.CryptoProfile, slots, ctx.Metadata.OwnerId, ResolvePublicPem(ctx, ctx.Metadata.OwnerId), AllRights, newFileKey, KeySlotOrigin.Direct);
        }

        return slots;
    }

    private static Dictionary<string, List<string>> CollectInheritedDirectoryRights(VaultIndex index, string path)
    {
        Dictionary<string, HashSet<string>> dictionary = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
        string text = VfsPath.ParentOf(path);
        while (true)
        {
            if (index.Nodes.TryGetValue(text, out VfsNode? value) && value?.Type == "dir")
            {
                foreach (KeyValuePair<string, List<string>> item in value.Acl)
                {
                    MergeRights(dictionary, item.Key, item.Value);
                }
            }
            if (text == "/")
            {
                break;
            }
            text = VfsPath.ParentOf(text);
        }
        return dictionary.Where((KeyValuePair<string, HashSet<string>> pair) => RequiresFileKey(pair.Value)).ToDictionary<KeyValuePair<string, HashSet<string>>, string, List<string>>((KeyValuePair<string, HashSet<string>> pair) => pair.Key, (KeyValuePair<string, HashSet<string>> pair) => NormalizeRights(pair.Value), StringComparer.OrdinalIgnoreCase);
    }

    private static List<string> GetInheritedDirectoryRightsForUser(VaultIndex index, string path, string userId)
    {
        HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        string text = VfsPath.ParentOf(path);
        while (true)
        {
            if (index.Nodes.TryGetValue(text, out VfsNode? value) && value?.Type == "dir" && value.Acl.TryGetValue(userId, out List<string>? value2))
            {
                foreach (string item in value2)
                {
                    hashSet.Add(item.Trim().ToLowerInvariant());
                }
            }
            if (text == "/")
            {
                break;
            }
            text = VfsPath.ParentOf(text);
        }
        return NormalizeRights(hashSet);
    }

    private static void MergeRights(Dictionary<string, HashSet<string>> merged, string userId, IEnumerable<string> rights)
    {
        if (!merged.TryGetValue(userId, out HashSet<string>? value))
        {
            value = (merged[userId] = new HashSet<string>(StringComparer.OrdinalIgnoreCase));
        }
        foreach (string right in rights)
        {
            string text = right.Trim().ToLowerInvariant();
            if (text.Length != 0)
            {
                value.Add(text);
            }
        }
    }

    /// <summary>
    /// The copy of a folder: a new folder created by the copying user (who gets every right on it, as with
    /// mkdir) with the grants of the source. The copier signs them anew; in a vault that enforces signatures
    /// only grants that are valid on the source are copied, so a copy never turns a forged grant into a
    /// signed one.
    /// </summary>
    private static VfsNode CloneDirectoryNode(VaultContext ctx, VfsNode sourceNode, string destinationPath)
    {
        Dictionary<string, List<string>> acl = CloneAcl(sourceNode.Acl);
        if (ctx.Metadata.PermissionsSigned)
        {
            // What the grants are worth on the source, so a creator grant does not become a full one.
            Dictionary<string, List<string>> effective = EffectiveGrants(ctx, sourceNode);
            foreach (string user in acl.Keys.ToList())
            {
                if (IsOwner(ctx, user))
                    continue;
                if (effective.TryGetValue(user, out List<string>? rights) && rights.Count > 0)
                    acl[user] = rights.ToList();
                else
                    acl.Remove(user);
            }
        }
        acl[ctx.ActorId] = AllRights.ToList();
        VfsNode folder = new VfsNode
        {
            Type = "dir",
            Name = VfsPath.NameOf(destinationPath),
            Path = destinationPath,
            ParentPath = VfsPath.ParentOf(destinationPath),
            Acl = acl
        };
        AssignCreatedNodeId(ctx, folder);
        foreach (string user in acl.Keys.ToList())
        {
            if (!IsOwner(ctx, user))
                SignFolderGrant(ctx, folder, user, creator: user.Equals(ctx.ActorId, StringComparison.OrdinalIgnoreCase));
        }
        return folder;
    }

    private static Dictionary<string, List<string>> CloneAcl(IReadOnlyDictionary<string, List<string>> source)
    {
        return source.ToDictionary<KeyValuePair<string, List<string>>, string, List<string>>((KeyValuePair<string, List<string>> pair) => pair.Key, (KeyValuePair<string, List<string>> pair) => new List<string>(pair.Value), StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>A new entry may go to <paramref name="destinationPath"/>: valid new name, free (also in another
    /// upper/lower case, except for <paramref name="movingFrom"/> itself), an existing parent folder and the
    /// create right there.</summary>
    private static void EnsureDestinationAvailable(VaultContext ctx, string destinationPath, string? movingFrom = null)
    {
        if (destinationPath == "/")
        {
            throw new InvalidOperationException("The virtual root cannot be used as a destination.");
        }
        VfsPath.ValidateNewName(destinationPath);
        if (ctx.Index.Nodes.ContainsKey(destinationPath))
        {
            throw new InvalidOperationException("Virtual path already exists: " + destinationPath);
        }
        string path = VfsPath.ParentOf(destinationPath);
        EnsureDirectory(ctx.Index, path);
        EnsureNoCaseTwin(ctx.Index, destinationPath, movingFrom);
        EnsureRight(ctx, path, "create");
    }

    /// <summary>
    /// Another entry of the same folder whose name differs from <paramref name="path"/>'s only in upper and
    /// lower case. Such twins cannot both exist on Windows (export, workspaces), so new ones are refused.
    /// </summary>
    private static string? FindCaseTwin(VaultIndex index, string path) => index.Nodes.FindCaseTwin(path);

    private static void EnsureNoCaseTwin(VaultIndex index, string path, string? movingFrom = null)
    {
        if (FindCaseTwin(index, path) is { } twin && !string.Equals(twin, movingFrom, StringComparison.Ordinal))
        {
            throw new InvalidOperationException($"{twin} already exists; names in one folder must differ in more than upper and lower case: {path}");
        }
    }

    private static void EnsurePathMutationAllowed(string sourcePath, string destinationPath, string action)
    {
        if (sourcePath == "/")
        {
            throw new InvalidOperationException("The virtual root cannot be used with " + action + ".");
        }
        if (sourcePath == destinationPath)
        {
            throw new InvalidOperationException("Source and destination are identical.");
        }
    }

    private static VfsNode GetExistingNode(VaultIndex index, string path)
    {
        if (!index.Nodes.TryGetValue(path, out VfsNode? value))
        {
            throw new InvalidOperationException("Virtual path not found: " + path);
        }
        return value;
    }

    private static List<VfsNode> GetSubtreeSnapshot(VaultIndex index, string rootPath)
    {
        return (from n in EnumerateSubtree(index, rootPath)
                orderby PathDepth(n.Path)
                select n).ThenBy<VfsNode, string>((VfsNode n) => n.Path, StringComparer.Ordinal).ToList();
    }

    // --- Node enumeration seam ---------------------------------------------------------------
    // All bulk traversal of the node index goes through these helpers. Point access
    // (TryGetValue/ContainsKey/indexer/Remove/Count) stays on index.Nodes directly. This is the
    // single seam a future segmented/lazy node store plugs into without touching call sites.

    private static IEnumerable<VfsNode> EnumerateChildren(VaultIndex index, string parentPath)
    {
        return index.Nodes.Children(parentPath);
    }

    private static IEnumerable<VfsNode> EnumerateSubtree(VaultIndex index, string rootPath)
    {
        return index.Nodes.Subtree(rootPath);
    }

    private static IEnumerable<VfsNode> EnumerateAll(VaultIndex index)
    {
        return index.Nodes.All();
    }

    private static VaultNodeStore CreateNodeStore(string vaultPath, byte[] vaultKey, VaultMetadata metadata)
    {
        byte[] segmentKey = DeriveSegmentKey(vaultKey, metadata.VaultId);
        byte[]? nameKey = metadata.HasKeyedSegmentNames ? DeriveSegmentNameKey(vaultKey, metadata.VaultId) : null;
        return new VaultNodeStore(vaultPath, segmentKey, metadata.VaultId, metadata.StateDigests, IsStateManifestEnabled(metadata), metadata.NodeCount,
            metadata.IsShadowLayout, nameKey);
    }

    internal const string HistoryFolder = "history";
    internal const string TrashFolder = "trash";

    /// <summary>Attaches the history and trash record stores of the committed manifest to <paramref name="index"/>.</summary>
    private static void AttachRecordStores(VaultIndex index, string vaultPath, byte[] vaultKey, VaultMetadata metadata)
    {
        byte[] recordKey = DeriveRecordKey(vaultKey, metadata.VaultId);
        index.History = new VaultRecordStore<FileHistory>(vaultPath, HistoryFolder, VaultMetadata.HistoryManifestPrefix, "history",
            recordKey, metadata.VaultId, metadata.StateDigests, history => history.NodeId);
        index.TrashItems = new VaultRecordStore<TrashItem>(vaultPath, TrashFolder, VaultMetadata.TrashManifestPrefix, "trash",
            recordKey, metadata.VaultId, metadata.StateDigests, item => item.Id);
    }

    private static byte[] DeriveRecordKey(byte[] vaultKey, string vaultId)
    {
        return CryptoService.DeriveSubKey(vaultKey, "TheVault.RecordKey:v1:" + vaultId);
    }

    /// <summary>Test seam for retention decisions (version interval, trash expiry); flows with the async call.</summary>
    internal static readonly AsyncLocal<TimeProvider?> ClockOverride = new();

    internal static DateTimeOffset UtcNow => (ClockOverride.Value ?? TimeProvider.System).GetUtcNow();

    private static byte[] DeriveSegmentKey(byte[] vaultKey, string vaultId)
    {
        return CryptoService.DeriveSubKey(vaultKey, "TheVault.SegmentKey:v1:" + vaultId);
    }

    /// <summary>Key of the HMAC that names the segment files (format 13/14 on).</summary>
    internal static byte[] DeriveSegmentNameKey(byte[] vaultKey, string vaultId)
    {
        return CryptoService.DeriveSubKey(vaultKey, "TheVault.SegmentName:v1:" + vaultId);
    }

    /// <summary>Switches the metadata to the current layout (layout 2, keyed segment names), keeping the
    /// crypto profile. The caller must write every segment under the keyed names in the same commit.</summary>
    private static void SetCurrentLayout(VaultMetadata metadata)
    {
        metadata.Version = metadata.CryptoProfile == VaultCryptoProfile.PostQuantum
            ? VaultMetadata.PostQuantumCurrentVersion
            : VaultMetadata.RsaCurrentVersion;
    }

    private static VaultJournalStore.Location GetJournalLocation(VaultMetadata metadata)
    {
        return new VaultJournalStore.Location(metadata.JournalFile ?? VaultJournalStore.DefaultJournalFile, metadata.JournalLength);
    }

    // --- Freshness manifest (#2: rollback detection) ----------------------------------------
    // A vault is manifest-protected once its metadata carries digests; legacy vaults (empty map)
    // skip all freshness checking so they keep loading unchanged.

    private static bool IsStateManifestEnabled(VaultMetadata metadata)
    {
        return metadata.StateDigests.Count > 0;
    }

    // AES-GCM with random 96-bit nonces stays safe up to ~2^32 encryptions per key. The state generation
    // counter is a conservative proxy for how many times the vault-derived keys have been reused; warn
    // (periodically) well before the bound so the user can re-key (rotate password) or start fresh.
    private const long NonceBoundWarnThreshold = 1L << 30;

    private static void WarnIfNearNonceBound(VaultMetadata metadata)
    {
        if (metadata.Generation >= NonceBoundWarnThreshold && metadata.Generation % NonceBoundWarnThreshold == 0)
        {
            VaultOutput.Warn(
                $"This vault has reached {metadata.Generation} state generations. AES-GCM random nonces stay safe up to ~2^32 encryptions per key; " +
                "rotate the vault password (re-keys all state) or start a fresh vault well before that bound.");
        }
    }

    private static void VerifyIndexDigest(VaultMetadata metadata, EncryptedPacket indexPacket)
    {
        if (!IsStateManifestEnabled(metadata))
        {
            return;
        }

        if (!metadata.StateDigests.TryGetValue(VaultNodeStore.IndexManifestKey, out string? expected)
            || !string.Equals(expected, CryptoService.PacketDigest(indexPacket), StringComparison.Ordinal))
        {
            throw new InvalidDataException(metadata.IsShadowLayout
                ? VaultNodeStore.ShadowStateDamaged("Encrypted index does not match the state manifest")
                : "Encrypted index does not match the freshness manifest (rolled back or tampered). Run 'verify --repair' if this followed a crash.");
        }
    }

    private static string RebasePath(string sourcePath, string sourceRoot, string destinationRoot)
    {
        if (string.Equals(sourcePath, sourceRoot, StringComparison.Ordinal))
        {
            return destinationRoot;
        }
        int length = sourceRoot.Length;
        return VfsPath.Normalize(destinationRoot + sourcePath.Substring(length, sourcePath.Length - length));
    }

    private static int PathDepth(string path)
    {
        return path.Count((char ch) => ch == '/');
    }

    /// <summary>Deletes the file object <paramref name="objectName"/>. A name that is not an object file name
    /// (anyone with the vault password can write the metadata, e.g. "..\\vault.json" or an absolute path) is
    /// ignored, so it can never delete a file outside the objects folder.</summary>
    private static void DeleteObjectIfPresent(string vaultPath, string? objectName)
    {
        if (!string.IsNullOrWhiteSpace(objectName) && VaultObjectStorageService.IsObjectFileName(objectName))
        {
            string path = Path.Combine(vaultPath, "objects", objectName);
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
    }

    /// <summary>
    /// A user id is the SHA-256 of the user's public key. Everyone holding the vault password can
    /// rewrite the (vault-key encrypted) user table, so a stored key is only trusted if it still hashes
    /// to the id it is filed under; otherwise an insider could swap in their own key and receive the
    /// wrapped file keys meant for someone else, or forge journal signatures in another user's name.
    /// </summary>
    internal static void ValidateUserBinding(string userId, string publicPem)
    {
        if (!string.Equals(CryptoService.Sha256Hex(publicPem), userId, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException($"Vault user table tampered: the public key stored for user '{userId}' does not match the user id.");
        }
    }

    /// <summary>Checks every entry of the user table on load (see <see cref="ValidateUserBinding"/>).</summary>
    private static void ValidateUserTable(VaultIndex index)
    {
        foreach ((string key, UserEntry user) in index.Users)
        {
            if (!string.Equals(key, user.Id, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidDataException($"Vault user table tampered: entry '{key}' carries the id '{user.Id}'.");
            }

            if (!string.IsNullOrWhiteSpace(user.PublicPem))
            {
                ValidateUserBinding(key, user.PublicPem);
            }
        }
    }

    private static string ResolvePublicPem(VaultContext ctx, string userId)
    {
        if (ctx.Index.Users.TryGetValue(userId, out UserEntry? value) && !string.IsNullOrWhiteSpace(value.PublicPem))
        {
            ValidateUserBinding(userId, value.PublicPem);
            return value.PublicPem;
        }
        if (userId.Equals(ctx.Metadata.OwnerId, StringComparison.OrdinalIgnoreCase))
        {
            ValidateUserBinding(userId, ctx.Metadata.OwnerPublicPem);
            return ctx.Metadata.OwnerPublicPem;
        }
        if (userId.Equals(ctx.ActorId, StringComparison.OrdinalIgnoreCase))
        {
            return ctx.Identity.ExportPublicKey();
        }
        throw new InvalidOperationException("Public key for user " + userId + " is not available.");
    }

    private static string ResolveUserName(VaultIndex index, VaultMetadata metadata, string userId)
    {
        if (index.Users.TryGetValue(userId, out UserEntry? value) && !string.IsNullOrWhiteSpace(value.Name))
        {
            return value.Name;
        }
        if (userId.Equals(metadata.OwnerId, StringComparison.OrdinalIgnoreCase))
        {
            return "owner";
        }
        return userId;
    }

    private static List<VaultPermissionView> BuildDirectPermissionViews(VaultContext ctx, VfsNode node)
    {
        VaultIndex index = ctx.Index;
        VaultMetadata metadata = ctx.Metadata;
        // Which grants hold and what they are worth (signed vaults: a creator grant only its delete right);
        // the owner's always holds.
        Dictionary<string, List<string>>? effective = metadata.PermissionsSigned ? EffectiveGrants(ctx, node) : null;
        VaultPermissionView View(string userId, IEnumerable<string> rights)
        {
            GrantSignature? grant = GrantOf(node, userId);
            bool owner = IsOwner(ctx, userId);
            List<string>? worth = owner ? null : effective?.GetValueOrDefault(userId);
            return new VaultPermissionView(userId, ResolveUserName(index, metadata, userId), NormalizeRights(worth ?? rights), "Direct")
            {
                GrantedBy = grant?.By,
                GrantedByName = grant is null ? null : ResolveUserName(index, metadata, grant.By),
                CreatorGrant = grant?.Creator == true,
                IsValid = effective is null || owner || worth is not null
            };
        }

        if (node.Type == "file")
        {
            // Only grants made on the file itself; inherited slots are listed via the folder ACLs.
            return (from pair in node.KeySlots.OrderBy<KeyValuePair<string, KeySlot>, string>((KeyValuePair<string, KeySlot> pair) => ResolveUserName(index, metadata, pair.Key), StringComparer.OrdinalIgnoreCase)
                    where IsDirectSlot(index, node, pair.Key, pair.Value)
                    select View(pair.Key, pair.Value.Rights)).ToList();
        }
        return (from pair in node.Acl.OrderBy<KeyValuePair<string, List<string>>, string>((KeyValuePair<string, List<string>> pair) => ResolveUserName(index, metadata, pair.Key), StringComparer.OrdinalIgnoreCase)
                select View(pair.Key, pair.Value)).ToList();
    }

    /// <summary>Whether a slot is a direct grant; legacy slots are judged like <see cref="ResolveLegacySlotOrigins"/>.</summary>
    private static bool IsDirectSlot(VaultIndex index, VfsNode file, string userId, KeySlot slot) =>
        slot.Origin is null
            ? !RequiresFileKey(GetInheritedDirectoryRightsForUser(index, file.Path, userId))
            : slot.Origin == KeySlotOrigin.Direct;

    /// <summary>The rights inherited from the folders above <paramref name="path"/>; in a vault with signed rights
    /// only those valid grants back.</summary>
    private static List<VaultPermissionView> BuildInheritedPermissionViews(VaultContext ctx, string path)
    {
        VaultIndex index = ctx.Index;
        VaultMetadata metadata = ctx.Metadata;
        if (metadata.PermissionsSigned)
        {
            return (from pair in ValidRightsAt(ctx, VfsPath.ParentOf(path)).OrderBy(pair => ResolveUserName(index, metadata, pair.Key), StringComparer.OrdinalIgnoreCase)
                    where pair.Value.Count > 0
                    select new VaultPermissionView(pair.Key, ResolveUserName(index, metadata, pair.Key), NormalizeRights(pair.Value), "Inherited")).ToList();
        }

        string text = VfsPath.ParentOf(path);
        Dictionary<string, HashSet<string>> dictionary = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
        while (true)
        {
            if (index.Nodes.TryGetValue(text, out VfsNode? value) && value?.Type == "dir")
            {
                foreach (KeyValuePair<string, List<string>> item in value.Acl)
                {
                    MergeRights(dictionary, item.Key, item.Value);
                }
            }
            if (text == "/")
            {
                break;
            }
            text = VfsPath.ParentOf(text);
        }
        return (from pair in dictionary.OrderBy<KeyValuePair<string, HashSet<string>>, string>((KeyValuePair<string, HashSet<string>> pair) => ResolveUserName(index, metadata, pair.Key), StringComparer.OrdinalIgnoreCase)
                select new VaultPermissionView(pair.Key, ResolveUserName(index, metadata, pair.Key), NormalizeRights(pair.Value), "Inherited")).ToList();
    }

    private static void UpsertFileKeySlot(VaultCryptoProfile profile, Dictionary<string, KeySlot> keySlots, string userId, string publicPem, IEnumerable<string> rights, byte[] fileKey, string origin)
    {
        List<string> normalizedRights = NormalizeRights(rights);
        if (RequiresFileKey(normalizedRights))
        {
            using VaultIdentity recipient = VaultIdentity.ImportPublicKey(publicPem);
            EnsureProfile(recipient, profile);
            KeySlot slot = recipient.WrapFileKey(fileKey, normalizedRights);
            slot.Origin = origin;
            keySlots[userId] = slot;
        }
    }

    private static void EnsureProfile(VaultIdentity identity, VaultCryptoProfile profile)
    {
        if (identity.Profile != profile)
        {
            throw new InvalidDataException($"The key uses {identity.Profile}. The vault requires {profile}.");
        }
    }

    private static void EnsureRight(VaultContext ctx, string path, string right)
    {
        if (HasRight(ctx, path, right))
        {
            return;
        }
        throw new UnauthorizedAccessException($"Missing right '{right}' on {path} for key {ctx.ActorId}.");
    }

    private static bool HasRight(VaultContext ctx, string path, string right)
    {
        path = VfsPath.Normalize(path);
        if (ctx.ActorId.Equals(ctx.Metadata.OwnerId, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }
        if (ctx.Metadata.PermissionsSigned)
        {
            return HasValidRight(ctx, path, ctx.ActorId, right);
        }
        if (ctx.Index.Nodes.TryGetValue(path, out VfsNode? value) && value is not null)
        {
            if (value.Type == "file" && value.KeySlots.TryGetValue(ctx.ActorId, out KeySlot? value2) && value2 is not null && ContainsRight(value2.Rights, right))
            {
                return true;
            }
            if (value.Type == "dir" && value.Acl.TryGetValue(ctx.ActorId, out List<string>? value3) && value3 is not null && ContainsRight(value3, right))
            {
                return true;
            }
        }
        string text = path;
        while (text != "/")
        {
            text = VfsPath.ParentOf(text);
            if (ctx.Index.Nodes.TryGetValue(text, out VfsNode? value4) && value4?.Type == "dir" && value4.Acl.TryGetValue(ctx.ActorId, out List<string>? value5) && value5 is not null && ContainsRight(value5, right))
            {
                return true;
            }
        }
        return false;
    }

    private static bool ContainsRight(IEnumerable<string> rights, string needed)
    {
        HashSet<string> hashSet = rights.Select((string r) => r.Trim().ToLowerInvariant()).ToHashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (hashSet.Contains("owner") || hashSet.Contains("admin"))
        {
            return true;
        }
        if (needed == "create" && hashSet.Contains("write"))
        {
            return true;
        }
        if (needed == "list" && hashSet.Contains("read"))
        {
            return true;
        }
        return hashSet.Contains(needed);
    }

    private static bool RequiresFileKey(IEnumerable<string> rights)
    {
        if (!ContainsRight(rights, "read"))
        {
            return ContainsRight(rights, "write");
        }
        return true;
    }

    private static List<string> NormalizeRights(IEnumerable<string> rights)
    {
        return (from r in rights
                select r.Trim().ToLowerInvariant() into r
                where r.Length != 0
                select r).Distinct<string>(StringComparer.OrdinalIgnoreCase).ToList();
    }

    private static List<string> ParseRights(string? text)
    {
        text = string.IsNullOrWhiteSpace(text) ? "read" : text;
        List<string> list = (from r in text.Split(new char[4] { ',', ';', '|', ' ' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                             select r.ToLowerInvariant()).Distinct<string>(StringComparer.OrdinalIgnoreCase).ToList();
        if (list.Count == 0)
        {
            list.Add("read");
        }
        HashSet<string> hashSet = AllRights.ToHashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string item in list)
        {
            if (!hashSet.Contains(item))
            {
                throw new ArgumentException("Unknown right: " + item);
            }
        }
        return list;
    }

    private static void EnsureDirectory(VaultIndex index, string path)
    {
        path = VfsPath.Normalize(path);
        if (!index.Nodes.TryGetValue(path, out VfsNode? value) || value?.Type != "dir")
        {
            throw new InvalidOperationException("Virtual directory not found: " + path);
        }
    }

    private static void PrintTree(VaultContext ctx, string path, string indent)
    {
        VfsNode vfsNode = ctx.Index.Nodes[path];
        VaultOutput.Write(indent + ((vfsNode.Type == "dir") ? "[D] " : "[F] ") + vfsNode.Name);
        if (vfsNode.Type != "dir")
        {
            return;
        }
        foreach (VfsNode item in (from n in EnumerateChildren(ctx.Index, path)
                                  orderby n.Type == "dir" descending
                                  select n).ThenBy<VfsNode, string>((VfsNode n) => n.Name, StringComparer.OrdinalIgnoreCase).ToList())
        {
            if ((!(item.Type == "dir") || HasRight(ctx, item.Path, "list")) && (!(item.Type == "file") || HasRight(ctx, item.Path, "read")))
            {
                PrintTree(ctx, item.Path, indent + "  ");
            }
        }
    }

    /// <summary>
    /// Verifies the signature of every journal entry against the public key of the actor
    /// that produced it. A mismatch (or a missing/unknown actor key) means the journal was tampered
    /// with. Returns the number of verified entries. Runs on demand (verify command), not per load.
    /// </summary>
    private static int VerifyJournalIntegrity(IReadOnlyList<JournalEntry> journal, VaultIndex index, VaultMetadata metadata)
    {
        bool chained = IsChainedJournal(metadata);
        if (chained)
        {
            // Structural chain + anchor check first, so reordering/truncation is reported even before
            // the (more expensive) per-entry signature verification.
            ValidateJournalChain(journal, metadata);
        }

        Dictionary<string, VaultIdentity> importedKeys = new(StringComparer.Ordinal);
        try
        {
            foreach (JournalEntry entry in journal)
            {
                string? publicPem = ResolveJournalActorPublicPem(index, metadata, entry.ActorId);
                if (string.IsNullOrWhiteSpace(publicPem))
                {
                    throw new InvalidDataException(
                        $"Vault journal integrity check failed: no public key available for actor '{entry.ActorId}' (entry {entry.Id}).");
                }

                if (!importedKeys.TryGetValue(publicPem, out VaultIdentity? identity))
                {
                    identity = VaultIdentity.ImportPublicKey(publicPem);
                    importedKeys[publicPem] = identity;
                    EnsureProfile(identity, metadata.CryptoProfile);
                }

                string signedMessage = chained ? BuildJournalSigningPayload(metadata.VaultId, entry) : entry.OperationJson;
                if (!identity.Verify(signedMessage, entry.SignatureBase64))
                {
                    throw new InvalidDataException(
                        $"Vault journal integrity check failed: invalid signature on entry {entry.Id} ('{entry.Type}' {entry.Path}).");
                }
            }

            return journal.Count;
        }
        finally
        {
            foreach (VaultIdentity identity in importedKeys.Values)
            {
                identity.Dispose();
            }
        }
    }

    private static string? ResolveJournalActorPublicPem(VaultIndex index, VaultMetadata metadata, string actorId)
    {
        if (index.Users.TryGetValue(actorId, out UserEntry? user) && !string.IsNullOrWhiteSpace(user.PublicPem))
        {
            ValidateUserBinding(actorId, user.PublicPem);
            return user.PublicPem;
        }

        if (actorId.Equals(metadata.OwnerId, StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(metadata.OwnerPublicPem))
        {
            ValidateUserBinding(actorId, metadata.OwnerPublicPem);
            return metadata.OwnerPublicPem;
        }

        return null;
    }

    /// <summary>A chained journal's count is anchored in the metadata (no read); only legacy unchained
    /// journals are counted record by record.</summary>
    private static async Task<int> CountJournalEntriesAsync(string vaultPath, byte[] vaultKey, VaultMetadata metadata, CancellationToken cancellationToken)
    {
        if (metadata.JournalCount is long anchored)
        {
            return checked((int)anchored);
        }

        byte[] journalKey = CryptoService.DeriveSubKey(vaultKey, VaultJournalStore.GetJournalKeyInfo(metadata.VaultId));
        try
        {
            return await VaultJournalStore.CountAsync(vaultPath, GetJournalLocation(metadata), journalKey, metadata.VaultId, cancellationToken);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(journalKey);
        }
    }

    public void Verify(CommandLine cli)
    {
        VerifyAsync(cli).GetAwaiter().GetResult();
    }

    private static void AddJournal(VaultContext ctx, string type, string path, object operation)
    {
        // Signing is deferred to the flush: a chained journal signs over the entry's sequence number
        // and previous-hash, which are only known once the current chain head has been read.
        ctx.PendingJournal.Add(new JournalEntry
        {
            Type = type,
            Path = path,
            ActorId = ctx.ActorId,
            OperationJson = JsonSerializer.Serialize(operation, JsonOptions.Compact)
        });
    }

    // --- Journal hash chaining --------------------------------------------------------------
    // A chained journal links every entry to its predecessor via PrevHash and anchors the chain
    // head (count + hash) in the MAC-protected metadata. That makes truncation, reordering and
    // duplication of the encrypted audit log detectable. Legacy journals (metadata.JournalCount is
    // null) keep the original signatures-over-operationJson behavior.

    private static bool IsChainedJournal(VaultMetadata metadata)
    {
        return metadata.JournalCount.HasValue;
    }

    private static string JournalGenesisHash(string vaultId)
    {
        return CryptoService.Sha256Base64(Encoding.UTF8.GetBytes("TheVault.JournalGenesis:v1:" + vaultId));
    }

    /// <summary>Canonical, signed representation of a chained entry. Binds the entry to its chain
    /// position, predecessor, vault and actor so none of those can be altered without resigning.</summary>
    private static string BuildJournalSigningPayload(string vaultId, JournalEntry entry)
    {
        return JsonSerializer.Serialize(new
        {
            v = vaultId,
            seq = entry.Sequence,
            prev = entry.PrevHash,
            actor = entry.ActorId,
            type = entry.Type,
            path = entry.Path,
            time = entry.TimeUtc,
            op = entry.OperationJson
        }, JsonOptions.Compact);
    }

    private static string ComputeJournalEntryHash(string vaultId, JournalEntry entry)
    {
        return CryptoService.Sha256Base64(Encoding.UTF8.GetBytes(BuildJournalSigningPayload(vaultId, entry)));
    }

    /// <summary>
    /// Walks the chain for structural integrity (dense sequence numbers and matching PrevHash links)
    /// and verifies it against the MAC-protected anchor: the prefix up to <c>JournalCount</c> must
    /// hash to <c>JournalHeadHash</c>, and the log must not be shorter than the anchor (truncation).
    /// Trailing entries beyond the anchor are tolerated so a crash between appending and persisting
    /// the anchor self-heals on the next write. Returns the full chain head (count, hash).
    /// </summary>
    private static (long Count, string HeadHash) ValidateJournalChain(IReadOnlyList<JournalEntry> entries, VaultMetadata metadata)
    {
        string vaultId = metadata.VaultId;
        string genesis = JournalGenesisHash(vaultId);
        long anchorCount = metadata.JournalCount ?? 0;
        string anchorHead = metadata.JournalHeadHash ?? genesis;

        string runningHash = genesis;
        string? headAtAnchor = anchorCount == 0 ? genesis : null;
        for (int i = 0; i < entries.Count; i++)
        {
            JournalEntry entry = entries[i];
            if (entry.Sequence != i)
            {
                throw new InvalidDataException($"Vault journal chain is broken: entry at position {i} has sequence {entry.Sequence}.");
            }

            if (!string.Equals(entry.PrevHash, runningHash, StringComparison.Ordinal))
            {
                throw new InvalidDataException($"Vault journal chain is broken at entry {entry.Sequence} (previous-hash mismatch; reordered or tampered).");
            }

            runningHash = ComputeJournalEntryHash(vaultId, entry);
            if (i + 1 == anchorCount)
            {
                headAtAnchor = runningHash;
            }
        }

        if (entries.Count < anchorCount)
        {
            throw new InvalidDataException($"Vault journal was truncated: {entries.Count} entries present but the anchor records {anchorCount}.");
        }

        if (!string.Equals(headAtAnchor, anchorHead, StringComparison.Ordinal))
        {
            throw new InvalidDataException("Vault journal does not match its metadata anchor (truncated or tampered).");
        }

        return (entries.Count, runningHash);
    }

    private static VaultContext OpenContext(string vaultPath, string keyPath, VaultMetadata metadata, VaultIndex index, VaultIdentity identity, byte[] vaultKey,
        Action? releaseIdentity, bool useRollbackAnchor)
    {
        EnsureProfile(identity, metadata.CryptoProfile);
        string publicKey = identity.ExportPublicKey();
        string actorId = CryptoService.Sha256Hex(publicKey);
        if (!index.Users.ContainsKey(actorId))
        {
            index.Users[actorId] = new UserEntry
            {
                Id = actorId,
                Name = Path.GetFileNameWithoutExtension(keyPath),
                PublicPem = publicKey
            };
        }

        return new VaultContext(vaultPath, metadata, index, identity, actorId, vaultKey, releaseIdentity)
        {
            KeyPath = keyPath,
            UseRollbackAnchor = useRollbackAnchor
        };
    }

    private static void ValidateMetadataFormat(VaultMetadata metadata)
    {
        if (!string.Equals(metadata.Format, "TheVault", StringComparison.Ordinal))
        {
            throw new InvalidDataException("Unsupported vault format.");
        }

        if (metadata.Version is < 1 or > VaultMetadata.MaxSupportedVersion)
        {
            throw new InvalidDataException($"Unsupported vault version: {metadata.Version}");
        }

        if (!IsValidIndexFileName(metadata.IndexFile))
        {
            throw new InvalidDataException("Invalid index file name in the vault metadata.");
        }
    }

    /// <summary>The layout-1 name or a layout-2 <c>index-&lt;tag&gt;.enc</c>; never a path.</summary>
    internal static bool IsValidIndexFileName(string? name)
    {
        if (name == LegacyIndexFileName)
        {
            return true;
        }

        return name is { Length: 6 + 32 + 4 }
            && name.StartsWith("index-", StringComparison.Ordinal)
            && name.EndsWith(".enc", StringComparison.Ordinal)
            && name.AsSpan(6, 32).ToString().All(char.IsAsciiHexDigitLower);
    }

    private const string LegacyIndexFileName = "index.enc";

    private static byte[] DeriveMetadataMacKey(byte[] vaultKey, string vaultId)
    {
        return CryptoService.DeriveSubKey(vaultKey, "TheVault.MetadataMac:v1:" + vaultId);
    }

    /// <summary>Computes and stamps the metadata integrity MAC. Must run on every metadata write.</summary>
    private static void StampMetadataMac(VaultMetadata metadata, byte[] vaultKey)
    {
        bool postQuantum = metadata.CryptoProfile == VaultCryptoProfile.PostQuantum;
        // A layout-2 vault written by this version may hold v5 objects, which older readers cannot
        // decrypt: it gets at least the padded-objects version, so they refuse it instead of failing on a
        // file. Keyed segment names are kept apart: only a commit that rewrote every segment under the
        // keyed names (WriteStateAsync) moves a vault to 13/14.
        metadata.Version = metadata.IsShadowLayout
            ? metadata.HasKeyedSegmentNames
                ? (postQuantum ? VaultMetadata.PostQuantumCurrentVersion : VaultMetadata.RsaCurrentVersion)
                : (postQuantum ? VaultMetadata.PostQuantumPaddedObjectsVersion : VaultMetadata.RsaPaddedObjectsVersion)
            : (postQuantum ? VaultMetadata.PostQuantumGcmSivVersion : VaultMetadata.RsaGcmSivVersion);
        // The anchor secret outlives password rotations; a vault that has none gets one now.
        metadata.AnchorSecret ??= Convert.ToBase64String(CryptoService.RandomBytes(32));
        // Pack the confidential fields into the encrypted blob before they are authenticated by the MAC.
        EncryptConfidentialMetadata(metadata, vaultKey);
        metadata.MetadataMacBase64 = null;
        byte[] canonical = JsonSerializer.SerializeToUtf8Bytes(metadata, JsonOptions.Pretty);
        byte[] macKey = DeriveMetadataMacKey(vaultKey, metadata.VaultId);
        try
        {
            metadata.MetadataMacBase64 = CryptoService.ComputeMac(macKey, canonical);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(macKey);
        }
    }

    private static void VerifyMetadataMac(VaultMetadata metadata, byte[] vaultKey)
    {
        string? stored = metadata.MetadataMacBase64;
        if (string.IsNullOrEmpty(stored))
        {
            throw new InvalidDataException("Vault metadata is missing its integrity MAC (tampered or pre-MAC vault.json).");
        }

        metadata.MetadataMacBase64 = null;
        byte[] canonical = JsonSerializer.SerializeToUtf8Bytes(metadata, JsonOptions.Pretty);
        metadata.MetadataMacBase64 = stored;

        byte[] macKey = DeriveMetadataMacKey(vaultKey, metadata.VaultId);
        string computed;
        try
        {
            computed = CryptoService.ComputeMac(macKey, canonical);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(macKey);
        }

        if (!CryptoService.FixedTimeEqualsBase64(computed, stored))
        {
            throw new InvalidDataException("Vault metadata integrity check failed (wrong password or tampered vault.json).");
        }

        // MAC is valid: now reveal the confidential fields into the in-memory metadata.
        DecryptConfidentialMetadata(metadata, vaultKey);
        if (!string.IsNullOrWhiteSpace(metadata.OwnerPublicPem))
        {
            ValidateUserBinding(metadata.OwnerId, metadata.OwnerPublicPem);
        }
    }

    /// <summary>The confidential metadata fields carried inside <see cref="VaultMetadata.EncryptedMeta"/>.</summary>
    private sealed class ConfidentialMetadata
    {
        public string CreatedUtc { get; set; } = string.Empty;
        public string? Name { get; set; }
        public string OwnerId { get; set; } = string.Empty;
        public string OwnerPublicPem { get; set; } = string.Empty;
        public bool ContentCompression { get; set; }
        public long Generation { get; set; }
        public Dictionary<string, string> StateDigests { get; set; } = new Dictionary<string, string>(StringComparer.Ordinal);
        public long? JournalCount { get; set; }
        public string? JournalHeadHash { get; set; }
        public long? NodeCount { get; set; }
        public string? JournalFile { get; set; }
        public long? JournalLength { get; set; }
        public VaultRestoreInfo? LastRestore { get; set; }
        public string? AnchorSecret { get; set; }
        public string? Lineage { get; set; }
        public string? LastCommitUtc { get; set; }
        public List<string>? PendingObjectDeletes { get; set; }
        public bool PermissionsSigned { get; set; }
    }

    private static byte[] MetadataAad(string vaultId)
    {
        return Encoding.UTF8.GetBytes("TheVault.Meta:" + vaultId);
    }

    private static void EncryptConfidentialMetadata(VaultMetadata metadata, byte[] vaultKey)
    {
        ConfidentialMetadata dto = new ConfidentialMetadata
        {
            CreatedUtc = metadata.CreatedUtc,
            Name = metadata.Name,
            OwnerId = metadata.OwnerId,
            OwnerPublicPem = metadata.OwnerPublicPem,
            ContentCompression = metadata.ContentCompression,
            Generation = metadata.Generation,
            StateDigests = metadata.StateDigests,
            JournalCount = metadata.JournalCount,
            JournalHeadHash = metadata.JournalHeadHash,
            NodeCount = metadata.NodeCount,
            JournalFile = metadata.JournalFile,
            JournalLength = metadata.JournalLength,
            LastRestore = metadata.LastRestore,
            AnchorSecret = metadata.AnchorSecret,
            Lineage = metadata.Lineage,
            LastCommitUtc = metadata.LastCommitUtc,
            PendingObjectDeletes = metadata.PendingObjectDeletes is { Count: > 0 } pending ? pending : null,
            PermissionsSigned = metadata.PermissionsSigned
        };

        byte[] plaintext = JsonSerializer.SerializeToUtf8Bytes(dto, JsonOptions.Compact);
        try
        {
            metadata.EncryptedMeta = CryptoService.EncryptJsonPacket(vaultKey, plaintext, MetadataAad(metadata.VaultId));
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plaintext);
        }
    }

    internal static void DecryptConfidentialMetadata(VaultMetadata metadata, byte[] vaultKey)
    {
        if (metadata.EncryptedMeta is null)
        {
            return;
        }

        byte[] plaintext = CryptoService.DecryptPacket(vaultKey, metadata.EncryptedMeta, MetadataAad(metadata.VaultId));
        ConfidentialMetadata dto;
        try
        {
            dto = JsonSerializer.Deserialize<ConfidentialMetadata>(plaintext, JsonOptions.Compact)
                ?? throw new InvalidDataException("Invalid encrypted metadata.");
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plaintext);
        }

        metadata.CreatedUtc = dto.CreatedUtc;
        metadata.Name = dto.Name;
        metadata.OwnerId = dto.OwnerId;
        metadata.OwnerPublicPem = dto.OwnerPublicPem;
        metadata.ContentCompression = dto.ContentCompression;
        metadata.Generation = dto.Generation;
        metadata.StateDigests = dto.StateDigests ?? new Dictionary<string, string>(StringComparer.Ordinal);
        metadata.JournalCount = dto.JournalCount;
        metadata.JournalHeadHash = dto.JournalHeadHash;
        metadata.NodeCount = dto.NodeCount;
        metadata.JournalFile = dto.JournalFile;
        metadata.JournalLength = dto.JournalLength;
        metadata.LastRestore = dto.LastRestore;
        metadata.AnchorSecret = dto.AnchorSecret;
        metadata.Lineage = dto.Lineage;
        metadata.LastCommitUtc = dto.LastCommitUtc;
        metadata.PendingObjectDeletes = dto.PendingObjectDeletes;
        metadata.PermissionsSigned = dto.PermissionsSigned;
    }

    private static string NewObjectName()
    {
        return VaultObjectStorageService.CreateObjectName();
    }

    private static string DescribeContentCompression(VaultMetadata metadata)
    {
        if (!metadata.ContentCompression)
        {
            return "Disabled";
        }

        return metadata.Version >= 2
            ? "LZMA2 (adaptive)"
            : "None";
    }

    internal static void ReportProgress(
        VaultExecutionOptions? options,
        string status,
        string? currentItem,
        long completedUnits,
        long totalUnits,
        string unitName = "items",
        bool isIndeterminate = false)
    {
        options?.CancellationToken.ThrowIfCancellationRequested();
        options?.Progress?.Report(new VaultOperationProgress(status, currentItem, completedUnits, totalUnits, unitName, isIndeterminate));
    }

    private sealed class OperationProgressTracker
    {
        private readonly VaultExecutionOptions? _options;
        private long _completedUnits;

        public OperationProgressTracker(VaultExecutionOptions? options, long totalUnits, string unitName)
        {
            _options = options;
            TotalUnits = Math.Max(totalUnits, 1);
            UnitName = unitName;
        }

        public long TotalUnits { get; }

        public string UnitName { get; }

        public void Report(string status, string? currentItem)
        {
            ReportProgress(_options, status, currentItem, _completedUnits, TotalUnits, UnitName);
        }

        public void Advance(string status, string? currentItem)
        {
            _completedUnits = Math.Min(_completedUnits + 1, TotalUnits);
            ReportProgress(_options, status, currentItem, _completedUnits, TotalUnits, UnitName);
        }
    }

    private static string? NormalizeOptionalName(string? value)
    {
        return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }

    /// <summary>Applies optional Argon2 hardening overrides (<c>--argon-memory</c> KiB,
    /// <c>--argon-iterations</c>, <c>--argon-parallelism</c>) onto a freshly created KDF. The values are
    /// persisted in the vault metadata, so opening stays reproducible and portable.</summary>
    private static void ApplyKdfOverrides(KdfInfo kdf, CommandLine cli)
    {
        if (int.TryParse(cli.Get("argon-memory"), out int memoryKiB) && memoryKiB >= 8)
        {
            kdf.MemoryKiB = memoryKiB;
        }

        if (int.TryParse(cli.Get("argon-iterations"), out int iterations) && iterations >= 1)
        {
            kdf.Iterations = iterations;
        }

        if (int.TryParse(cli.Get("argon-parallelism"), out int parallelism) && parallelism >= 1)
        {
            kdf.Parallelism = parallelism;
        }
    }

    private static string GetKeyPath(CommandLine cli, string vaultPath)
    {
        string defaultPath = Path.Combine(vaultPath, "keys", "owner.key.json");
        return cli.Get("key", defaultPath) ?? defaultPath;
    }

    private static string FullPath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            throw new ArgumentException("Path must not be empty.", nameof(path));
        }
        return Path.GetFullPath(Environment.ExpandEnvironmentVariables(path));
    }
}


