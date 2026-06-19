// TheVault, Version=1.0.0.0, Culture=neutral, PublicKeyToken=null
// TheVault.CommandLine
namespace TheVault.Services;

public sealed partial class VaultService
{
    private const int CurrentVaultVersion = 3;
    private static readonly string[] AllRights = new string[7] { "read", "write", "create", "delete", "list", "admin", "owner" };

    public void Init(CommandLine cli)
    {
        InitAsync(cli).GetAwaiter().GetResult();
    }

    public void Info(CommandLine cli)
    {
        string vaultPath = FullPath(cli.Need("path"));
        VaultMetadata vaultMetadata = LoadMetadata(vaultPath);
        VaultOutput.Write("Format: " + vaultMetadata.Format);
        VaultOutput.Write("Version: " + vaultMetadata.Version);
        VaultOutput.Write("VaultId: " + vaultMetadata.VaultId);
        VaultOutput.Write("CreatedUtc: " + vaultMetadata.CreatedUtc);
        VaultOutput.Write("OwnerId: " + vaultMetadata.OwnerId);
        VaultOutput.Write("IndexFile: " + vaultMetadata.IndexFile);
        VaultOutput.Write("KDF: " + vaultMetadata.Kdf.Algorithm + ", iterations=" + vaultMetadata.Kdf.Iterations);
        string? text = cli.Get("pass");
        if (!string.IsNullOrWhiteSpace(text))
        {
            byte[] vaultKey = CryptoService.DeriveKey(text, vaultMetadata.Kdf);
            try
            {
                VerifyMetadataMac(vaultMetadata, vaultKey);
                VaultIndex vaultIndex = LoadIndex(vaultPath, vaultMetadata, vaultKey);
                VaultOutput.Write("Nodes: " + vaultIndex.Nodes.Count);
                VaultOutput.Write("Users: " + vaultIndex.Users.Count);
                VaultOutput.Write("Journal entries: " + CountJournalEntries(vaultPath, vaultKey, vaultMetadata.VaultId));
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

    public void ImportFile(CommandLine cli, VaultExecutionOptions? options = null)
    {
        ImportFileAsync(cli, options).GetAwaiter().GetResult();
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

    private static void WriteFileBytesInternal(VaultContext vaultContext, string path, byte[] content, OperationProgressTracker? tracker = null)
    {
        if (!vaultContext.Index.Nodes.TryGetValue(path, out VfsNode? value))
        {
            string parentPath = VfsPath.ParentOf(path);
            EnsureDirectory(vaultContext.Index, parentPath);
            EnsureRight(vaultContext, parentPath, "create");
            CreateEncryptedFile(vaultContext, path, content, "write-create");
            tracker?.Advance("Encrypting and storing file", path);
            SaveIndex(vaultContext);
            tracker?.Advance("Saving index", vaultContext.VaultPath);
            VaultOutput.Write("Created file: " + path);
            return;
        }
        if (value.Type != "file")
        {
            throw new InvalidOperationException("Virtual path is not a file: " + path);
        }
        EnsureRight(vaultContext, path, "write");
        byte[] fileKeyForActor = GetFileKeyForActor(vaultContext, value);
        EncryptedPacket packet = VaultCompressionService.CreateEncryptedFilePacket(path, fileKeyForActor, content, vaultContext.Metadata.ContentCompression);
        string objectName = NewObjectName();
        SaveObject(vaultContext.VaultPath, objectName, packet);
        value.ObjectName = objectName;
        value.Size = content.LongLength;
        value.ModifiedUtc = DateTimeOffset.UtcNow.ToString("O");
        PromoteVaultVersionForCompressedPayload(vaultContext, packet);
        tracker?.Advance("Encrypting and storing file", path);
        AddJournal(vaultContext, "write", path, new
        {
            type = "write",
            path = path,
            objectName = objectName,
            size = content.LongLength
        });
        SaveIndex(vaultContext);
        tracker?.Advance("Saving index", vaultContext.VaultPath);
        VaultOutput.Write("Written: " + path);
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
        using VaultContext vaultContext = LoadContext(cli);
        string path = VfsPath.Normalize(cli.Get("vpath", "/"));
        EnsureDirectory(vaultContext.Index, path);
        EnsureRight(vaultContext, path, "list");
        foreach (VfsNode item in (from n in EnumerateChildren(vaultContext.Index, path)
                                  orderby n.Type
                                  select n).ThenBy<VfsNode, string>((VfsNode n) => n.Name, StringComparer.OrdinalIgnoreCase).ToList())
        {
            VaultOutput.Write(((item.Type == "dir") ? "<DIR>" : item.Size.ToString().PadLeft(8)) + "  " + item.Name);
        }
    }

    public void Tree(CommandLine cli)
    {
        using VaultContext vaultContext = LoadContext(cli);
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

    public void Users(CommandLine cli)
    {
        using VaultContext vaultContext = LoadContext(cli);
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
        EnsureDestinationAvailable(ctx, path);
        ctx.Index.Nodes[path] = new VfsNode
        {
            Type = "dir",
            Name = VfsPath.NameOf(path),
            Path = path,
            ParentPath = VfsPath.ParentOf(path),
            Acl = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase) { [ctx.ActorId] = AllRights.ToList() }
        };
        if (!string.IsNullOrWhiteSpace(journalType))
        {
            AddJournal(ctx, journalType, path, new
            {
                type = journalType,
                path = path
            });
        }
    }

    private static void ImportRealFile(VaultContext ctx, string sourcePath, string destinationPath, string? journalType)
    {
        if (!File.Exists(sourcePath))
        {
            throw new FileNotFoundException("Source file not found.", sourcePath);
        }
        EnsureDestinationAvailable(ctx, destinationPath);
        byte[] data = File.ReadAllBytes(sourcePath);
        CreateEncryptedFile(ctx, destinationPath, data, journalType);
    }

    private static (int Directories, int Files) ImportRealDirectory(VaultContext ctx, string sourceDirectoryPath, string destinationPath, VaultExecutionOptions? options = null)
    {
        List<string> directories = (from text in Directory.GetDirectories(sourceDirectoryPath, "*", SearchOption.AllDirectories)
                                    select text).ToList();
        List<string> files = (from text in Directory.GetFiles(sourceDirectoryPath, "*", SearchOption.AllDirectories)
                              select text).ToList();

        OperationProgressTracker tracker = new(options, directories.Count + files.Count + 2, "items");
        tracker.Report("Preparing directory import", destinationPath);
        CreateDirectoryNode(ctx, destinationPath, null);
        tracker.Advance("Creating folder", destinationPath);
        int num = 1;
        int num2 = 0;
        foreach (var item in (from text in directories
                              select new
                              {
                                  SourcePath = text,
                                  RelativePath = NormalizeRelativeFileSystemPath(Path.GetRelativePath(sourceDirectoryPath, text))
                              } into entry
                              orderby entry.RelativePath.Count((char ch) => ch == '/')
                              select entry).ThenBy(entry => entry.RelativePath, StringComparer.OrdinalIgnoreCase).ToList())
        {
            string path = VfsPath.Normalize(destinationPath + "/" + item.RelativePath);
            CreateDirectoryNode(ctx, path, null);
            num++;
            tracker.Advance("Creating folder", path);
        }
        foreach (var item2 in (from text in files
                               select new
                               {
                                   SourcePath = text,
                                   RelativePath = NormalizeRelativeFileSystemPath(Path.GetRelativePath(sourceDirectoryPath, text))
                               }).OrderBy(entry => entry.RelativePath, StringComparer.OrdinalIgnoreCase).ToList())
        {
            string destinationPath2 = VfsPath.Normalize(destinationPath + "/" + item2.RelativePath);
            ImportRealFile(ctx, item2.SourcePath, destinationPath2, null);
            num2++;
            tracker.Advance("Importing file", destinationPath2);
        }
        AddJournal(ctx, "import", destinationPath, new
        {
            type = "import-dir",
            source = sourceDirectoryPath,
            path = destinationPath,
            directories = num,
            files = num2
        });
        return (Directories: num, Files: num2);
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

    private static string NormalizeRelativeFileSystemPath(string relativePath)
    {
        return relativePath.Replace('\\', '/');
    }

    private static void CreateEncryptedFile(VaultContext ctx, string vpath, byte[] data, string? journalType)
    {
        byte[] fileKey = CryptoService.RandomBytes(32);
        EncryptedPacket packet = VaultCompressionService.CreateEncryptedFilePacket(vpath, fileKey, data, ctx.Metadata.ContentCompression);
        string objectName = NewObjectName();
        SaveObject(ctx.VaultPath, objectName, packet);
        PromoteVaultVersionForCompressedPayload(ctx, packet);
        VfsNode value = new VfsNode
        {
            Type = "file",
            Name = VfsPath.NameOf(vpath),
            Path = vpath,
            ParentPath = VfsPath.ParentOf(vpath),
            ObjectName = objectName,
            Size = data.LongLength,
            KeySlots = BuildInitialFileKeySlots(ctx, vpath, fileKey)
        };
        ctx.Index.Nodes[vpath] = value;
        if (!string.IsNullOrWhiteSpace(journalType))
        {
            AddJournal(ctx, journalType, vpath, new
            {
                type = journalType,
                path = vpath,
                objectName = objectName,
                size = data.LongLength
            });
        }
    }

    private static void CopyNode(VaultContext ctx, string sourcePath, string destinationPath, OperationProgressTracker? tracker = null)
    {
        VfsNode existingNode = GetExistingNode(ctx.Index, sourcePath);
        EnsurePathMutationAllowed(sourcePath, destinationPath, "copy");
        EnsureDestinationAvailable(ctx, destinationPath);
        if (existingNode.Type == "file")
        {
            CopyFileNode(ctx, existingNode, destinationPath);
            tracker?.Advance("Copying file", destinationPath);
            return;
        }
        EnsureRight(ctx, sourcePath, "list");
        CopyDirectoryNode(ctx, sourcePath, destinationPath, tracker);
    }

    private static void MoveNode(VaultContext ctx, string sourcePath, string destinationPath, OperationProgressTracker? tracker = null)
    {
        VfsNode existingNode = GetExistingNode(ctx.Index, sourcePath);
        EnsurePathMutationAllowed(sourcePath, destinationPath, "move");
        if (VfsPath.IsChildOf(destinationPath, sourcePath))
        {
            throw new InvalidOperationException("A directory cannot be moved into one of its descendants.");
        }
        EnsureDestinationAvailable(ctx, destinationPath);
        EnsureRight(ctx, sourcePath, "delete");
        if (existingNode.Type == "file")
        {
            CopyFileNode(ctx, existingNode, destinationPath);
            tracker?.Advance("Copying file", destinationPath);
            DeleteNode(ctx, sourcePath, requireRights: false, tracker);
        }
        else
        {
            EnsureRight(ctx, sourcePath, "list");
            CopyDirectoryNode(ctx, sourcePath, destinationPath, tracker);
            DeleteNode(ctx, sourcePath, requireRights: false, tracker);
        }
    }

    private static void DeleteNode(VaultContext ctx, string path, bool requireRights, OperationProgressTracker? tracker = null)
    {
        VfsNode existingNode = GetExistingNode(ctx.Index, path);
        if (path == "/")
        {
            throw new InvalidOperationException("The virtual root cannot be deleted.");
        }
        if (requireRights)
        {
            EnsureRight(ctx, path, "delete");
            if (existingNode.Type == "dir")
            {
                EnsureRight(ctx, path, "list");
            }
        }
        foreach (VfsNode item in (from n in GetSubtreeSnapshot(ctx.Index, path)
                                  orderby PathDepth(n.Path) descending
                                  select n).ThenByDescending<VfsNode, string>((VfsNode n) => n.Path, StringComparer.Ordinal).ToList())
        {
            DeleteObjectIfPresent(ctx.VaultPath, item.ObjectName);
            ctx.Index.Nodes.Remove(item.Path);
            tracker?.Advance("Deleting item", item.Path);
        }
    }

    private static void CopyDirectoryNode(VaultContext ctx, string sourcePath, string destinationPath, OperationProgressTracker? tracker = null)
    {
        foreach (VfsNode item in GetSubtreeSnapshot(ctx.Index, sourcePath))
        {
            string text = RebasePath(item.Path, sourcePath, destinationPath);
            if (item.Type == "dir")
            {
                EnsureRight(ctx, item.Path, "list");
                ctx.Index.Nodes[text] = CloneDirectoryNode(item, text);
                tracker?.Advance("Copying folder", text);
            }
            else
            {
                CopyFileNode(ctx, item, text);
                tracker?.Advance("Copying file", text);
            }
        }
    }

    private static void CopyFileNode(VaultContext ctx, VfsNode sourceNode, string destinationPath)
    {
        EnsureRight(ctx, sourceNode.Path, "read");
        byte[] array = ReadVirtualFile(ctx, sourceNode.Path);
        byte[] fileKeyForActor = GetFileKeyForActor(ctx, sourceNode);
        EncryptedPacket packet = VaultCompressionService.CreateEncryptedFilePacket(destinationPath, fileKeyForActor, array, ctx.Metadata.ContentCompression);
        string objectName = NewObjectName();
        SaveObject(ctx.VaultPath, objectName, packet);
        PromoteVaultVersionForCompressedPayload(ctx, packet);
        ctx.Index.Nodes[destinationPath] = new VfsNode
        {
            Type = "file",
            Name = VfsPath.NameOf(destinationPath),
            Path = destinationPath,
            ParentPath = VfsPath.ParentOf(destinationPath),
            ObjectName = objectName,
            Size = array.LongLength,
            KeySlots = CloneKeySlots(sourceNode.KeySlots)
        };
    }

    private static byte[] ReadVirtualFile(VaultContext ctx, string vpath)
    {
        if (!ctx.Index.Nodes.TryGetValue(vpath, out VfsNode? value))
        {
            throw new InvalidOperationException("Virtual file not found: " + vpath);
        }
        if (value.Type != "file")
        {
            throw new InvalidOperationException("Virtual path is not a file: " + vpath);
        }
        EnsureRight(ctx, vpath, "read");
        byte[] fileKeyForActor = GetFileKeyForActor(ctx, value);
        EncryptedPacket encryptedPacket = LoadObject(ctx.VaultPath, value.ObjectName ?? throw new InvalidDataException("File object missing."));
        return VaultCompressionService.ReadDecryptedFilePacket(fileKeyForActor, vpath, encryptedPacket);
    }

    private static byte[] GetFileKeyForActor(VaultContext ctx, VfsNode node)
    {
        if (!node.KeySlots.TryGetValue(ctx.ActorId, out KeySlot? value))
        {
            throw new UnauthorizedAccessException("No encrypted file key slot exists for the current private key.");
        }
        return CryptoService.UnwrapKeyWithPrivateKey(value.WrappedKeyBase64, ctx.ActorKey);
    }

    private static Dictionary<string, KeySlot> BuildInitialFileKeySlots(VaultContext ctx, string vpath, byte[] fileKey)
    {
        Dictionary<string, KeySlot> dictionary = new Dictionary<string, KeySlot>(StringComparer.OrdinalIgnoreCase);
        UpsertFileKeySlot(dictionary, ctx.ActorId, ResolvePublicPem(ctx, ctx.ActorId), AllRights, fileKey);
        UpsertFileKeySlot(dictionary, ctx.Metadata.OwnerId, ctx.Metadata.OwnerPublicPem, AllRights, fileKey);
        foreach (KeyValuePair<string, List<string>> item in CollectInheritedDirectoryRights(ctx.Index, vpath))
        {
            string publicPem = ResolvePublicPem(ctx, item.Key);
            UpsertFileKeySlot(dictionary, item.Key, publicPem, item.Value, fileKey);
        }
        return dictionary;
    }

    private static void PropagateDirectoryGrantToDescendantFiles(VaultContext ctx, string directoryPath, string userId, string publicPem)
    {
        foreach (VfsNode item in EnumerateSubtree(ctx.Index, directoryPath).Where((VfsNode n) => n.Type == "file").ToList())
        {
            List<string> inheritedDirectoryRightsForUser = GetInheritedDirectoryRightsForUser(ctx.Index, item.Path, userId);
            if (RequiresFileKey(inheritedDirectoryRightsForUser))
            {
                byte[] fileKeyForActor;
                try
                {
                    fileKeyForActor = GetFileKeyForActor(ctx, item);
                }
                catch (UnauthorizedAccessException innerException)
                {
                    throw new InvalidOperationException("Cannot propagate a directory grant to descendant file '" + item.Path + "' because the current key cannot decrypt that file key.", innerException);
                }
                UpsertFileKeySlot(item, userId, publicPem, inheritedDirectoryRightsForUser, fileKeyForActor);
                item.ModifiedUtc = DateTimeOffset.UtcNow.ToString("O");
            }
        }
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

    private static VfsNode CloneDirectoryNode(VfsNode sourceNode, string destinationPath)
    {
        return new VfsNode
        {
            Type = "dir",
            Name = VfsPath.NameOf(destinationPath),
            Path = destinationPath,
            ParentPath = VfsPath.ParentOf(destinationPath),
            Acl = CloneAcl(sourceNode.Acl)
        };
    }

    private static Dictionary<string, List<string>> CloneAcl(IReadOnlyDictionary<string, List<string>> source)
    {
        return source.ToDictionary<KeyValuePair<string, List<string>>, string, List<string>>((KeyValuePair<string, List<string>> pair) => pair.Key, (KeyValuePair<string, List<string>> pair) => new List<string>(pair.Value), StringComparer.OrdinalIgnoreCase);
    }

    private static Dictionary<string, KeySlot> CloneKeySlots(IReadOnlyDictionary<string, KeySlot> source)
    {
        return source.ToDictionary<KeyValuePair<string, KeySlot>, string, KeySlot>((KeyValuePair<string, KeySlot> pair) => pair.Key, (KeyValuePair<string, KeySlot> pair) => new KeySlot
        {
            Algorithm = pair.Value.Algorithm,
            WrappedKeyBase64 = pair.Value.WrappedKeyBase64,
            Rights = pair.Value.Rights.ToList()
        }, StringComparer.OrdinalIgnoreCase);
    }

    private static void EnsureDestinationAvailable(VaultContext ctx, string destinationPath)
    {
        if (destinationPath == "/")
        {
            throw new InvalidOperationException("The virtual root cannot be used as a destination.");
        }
        if (ctx.Index.Nodes.ContainsKey(destinationPath))
        {
            throw new InvalidOperationException("Virtual path already exists: " + destinationPath);
        }
        string path = VfsPath.ParentOf(destinationPath);
        EnsureDirectory(ctx.Index, path);
        EnsureRight(ctx, path, "create");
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

    private static IEnumerable<string> EnumerateAllPaths(VaultIndex index)
    {
        return index.Nodes.AllPaths();
    }

    private static VaultNodeStore CreateNodeStore(string vaultPath, byte[] vaultKey, string vaultId)
    {
        byte[] segmentKey = CryptoService.DeriveSubKey(vaultKey, "TheVault.SegmentKey:v1:" + vaultId);
        return new VaultNodeStore(vaultPath, segmentKey, vaultId);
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

    private static void DeleteObjectIfPresent(string vaultPath, string? objectName)
    {
        if (!string.IsNullOrWhiteSpace(objectName))
        {
            string path = Path.Combine(vaultPath, "objects", objectName);
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
    }

    private static string ResolvePublicPem(VaultContext ctx, string userId)
    {
        if (ctx.Index.Users.TryGetValue(userId, out UserEntry? value) && !string.IsNullOrWhiteSpace(value.PublicPem))
        {
            return value.PublicPem;
        }
        if (userId.Equals(ctx.Metadata.OwnerId, StringComparison.OrdinalIgnoreCase))
        {
            return ctx.Metadata.OwnerPublicPem;
        }
        if (userId.Equals(ctx.ActorId, StringComparison.OrdinalIgnoreCase))
        {
            return CryptoService.ExportPublicPem(ctx.ActorKey);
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

    private static List<VaultPermissionView> BuildDirectPermissionViews(VaultIndex index, VaultMetadata metadata, VfsNode node)
    {
        if (node.Type == "file")
        {
            return (from pair in node.KeySlots.OrderBy<KeyValuePair<string, KeySlot>, string>((KeyValuePair<string, KeySlot> pair) => ResolveUserName(index, metadata, pair.Key), StringComparer.OrdinalIgnoreCase)
                    select new VaultPermissionView(pair.Key, ResolveUserName(index, metadata, pair.Key), NormalizeRights(pair.Value.Rights), "Direct")).ToList();
        }
        return (from pair in node.Acl.OrderBy<KeyValuePair<string, List<string>>, string>((KeyValuePair<string, List<string>> pair) => ResolveUserName(index, metadata, pair.Key), StringComparer.OrdinalIgnoreCase)
                select new VaultPermissionView(pair.Key, ResolveUserName(index, metadata, pair.Key), NormalizeRights(pair.Value), "Direct")).ToList();
    }

    private static List<VaultPermissionView> BuildInheritedPermissionViews(VaultIndex index, VaultMetadata metadata, string path)
    {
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

    private static void UpsertFileKeySlot(VfsNode node, string userId, string publicPem, IEnumerable<string> rights, byte[] fileKey)
    {
        List<string> rights2 = NormalizeRights(rights);
        if (RequiresFileKey(rights2))
        {
            byte[] inArray = CryptoService.WrapKeyForPublicKey(fileKey, publicPem);
            node.KeySlots[userId] = new KeySlot
            {
                WrappedKeyBase64 = Convert.ToBase64String(inArray),
                Rights = rights2
            };
        }
    }

    private static void UpsertFileKeySlot(Dictionary<string, KeySlot> keySlots, string userId, string publicPem, IEnumerable<string> rights, byte[] fileKey)
    {
        List<string> rights2 = NormalizeRights(rights);
        if (RequiresFileKey(rights2))
        {
            byte[] inArray = CryptoService.WrapKeyForPublicKey(fileKey, publicPem);
            keySlots[userId] = new KeySlot
            {
                WrappedKeyBase64 = Convert.ToBase64String(inArray),
                Rights = rights2
            };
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
    /// Verifies the RSA-PSS signature of every journal entry against the public key of the actor
    /// that produced it. A mismatch (or a missing/unknown actor key) means the journal was tampered
    /// with. Returns the number of verified entries. Runs on demand (verify command), not per load.
    /// </summary>
    private static int VerifyJournalIntegrity(IReadOnlyList<JournalEntry> journal, VaultIndex index, VaultMetadata metadata)
    {
        Dictionary<string, RSA> importedKeys = new(StringComparer.Ordinal);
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

                if (!importedKeys.TryGetValue(publicPem, out RSA? rsa))
                {
                    rsa = CryptoService.ImportPublicPem(publicPem);
                    importedKeys[publicPem] = rsa;
                }

                if (!CryptoService.VerifyOperation(rsa, entry.OperationJson, entry.SignatureBase64))
                {
                    throw new InvalidDataException(
                        $"Vault journal integrity check failed: invalid signature on entry {entry.Id} ('{entry.Type}' {entry.Path}).");
                }
            }

            return journal.Count;
        }
        finally
        {
            foreach (RSA rsa in importedKeys.Values)
            {
                rsa.Dispose();
            }
        }
    }

    private static string? ResolveJournalActorPublicPem(VaultIndex index, VaultMetadata metadata, string actorId)
    {
        if (index.Users.TryGetValue(actorId, out UserEntry? user) && !string.IsNullOrWhiteSpace(user.PublicPem))
        {
            return user.PublicPem;
        }

        if (actorId.Equals(metadata.OwnerId, StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(metadata.OwnerPublicPem))
        {
            return metadata.OwnerPublicPem;
        }

        return null;
    }

    private static int CountJournalEntries(string vaultPath, byte[] vaultKey, string vaultId)
    {
        byte[] journalKey = CryptoService.DeriveSubKey(vaultKey, VaultJournalStore.GetJournalKeyInfo(vaultId));
        try
        {
            return VaultJournalStore.CountAsync(vaultPath, journalKey, vaultId, CancellationToken.None).GetAwaiter().GetResult();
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
        string operationJson = JsonSerializer.Serialize(operation, JsonOptions.Compact);
        string signatureBase = CryptoService.SignOperation(ctx.ActorKey, operationJson);
        ctx.PendingJournal.Add(new JournalEntry
        {
            Type = type,
            Path = path,
            ActorId = ctx.ActorId,
            OperationJson = operationJson,
            SignatureBase64 = signatureBase
        });
    }

    private VaultContext LoadContext(CommandLine cli)
    {
        string vaultPath = FullPath(cli.Need("path"));
        string text = cli.Need("pass");
        string path = FullPath(GetKeyPath(cli, vaultPath));
        string password = cli.Get("key-pass", text) ?? text;
        VaultMetadata metadata = LoadMetadata(vaultPath);
        byte[] vaultKey = CryptoService.DeriveKey(text, metadata.Kdf);
        VerifyMetadataMac(metadata, vaultKey);
        VaultIndex vaultIndex = LoadIndex(vaultPath, metadata, vaultKey);
        RSA rSA = CryptoService.LoadPrivateKey(path, password);
        string text2 = CryptoService.ExportPublicPem(rSA);
        string text3 = CryptoService.Sha256Hex(text2);
        if (!vaultIndex.Users.ContainsKey(text3))
        {
            vaultIndex.Users[text3] = new UserEntry
            {
                Id = text3,
                Name = Path.GetFileNameWithoutExtension(path),
                PublicPem = text2
            };
        }
        return new VaultContext(vaultPath, metadata, vaultIndex, rSA, text3, text, vaultKey);
    }

    private static VaultMetadata LoadMetadata(string vaultPath)
    {
        string text = Path.Combine(vaultPath, "vault.json");
        if (!File.Exists(text))
        {
            throw new FileNotFoundException("vault.json not found. Run init first.", text);
        }
        VaultMetadata metadata = JsonSerializer.Deserialize<VaultMetadata>(File.ReadAllText(text, Encoding.UTF8), JsonOptions.Pretty) ?? throw new InvalidDataException("Invalid vault metadata.");
        ValidateMetadataFormat(metadata);
        return metadata;
    }

    private static void ValidateMetadataFormat(VaultMetadata metadata)
    {
        if (!string.Equals(metadata.Format, "TheVault", StringComparison.Ordinal))
        {
            throw new InvalidDataException("Unsupported vault format.");
        }

        if (metadata.Version is < 1 or > CurrentVaultVersion)
        {
            throw new InvalidDataException($"Unsupported vault version: {metadata.Version}");
        }
    }

    private static byte[] DeriveMetadataMacKey(byte[] vaultKey, string vaultId)
    {
        return CryptoService.DeriveSubKey(vaultKey, "TheVault.MetadataMac:v1:" + vaultId);
    }

    /// <summary>Computes and stamps the metadata integrity MAC. Must run on every metadata write.</summary>
    private static void StampMetadataMac(VaultMetadata metadata, byte[] vaultKey)
    {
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
    }

    private static void SaveMetadata(string vaultPath, VaultMetadata metadata, byte[] vaultKey)
    {
        Directory.CreateDirectory(vaultPath);
        StampMetadataMac(metadata, vaultKey);
        AtomicFile.WriteAllText(Path.Combine(vaultPath, "vault.json"), JsonSerializer.Serialize(metadata, JsonOptions.Pretty), Encoding.UTF8);
    }

    private static VaultIndex LoadIndex(string vaultPath, VaultMetadata metadata, byte[] vaultKey)
    {
        string text = Path.Combine(vaultPath, metadata.IndexFile);
        if (!File.Exists(text))
        {
            throw new FileNotFoundException("Encrypted index not found.", text);
        }
        EncryptedPacket packet = JsonSerializer.Deserialize<EncryptedPacket>(File.ReadAllText(text, Encoding.UTF8), JsonOptions.Pretty) ?? throw new InvalidDataException("Invalid encrypted index packet.");
        byte[] bytes = Encoding.UTF8.GetBytes("TheVault.Index:" + metadata.VaultId);
        VaultIndex? obj = JsonSerializer.Deserialize<VaultIndex>(CryptoService.DecryptAesGcm(vaultKey, packet, bytes), JsonOptions.Pretty) ?? throw new InvalidDataException("Invalid decrypted index JSON.");
        obj.Nodes = CreateNodeStore(vaultPath, vaultKey, metadata.VaultId);
        obj.Users = new Dictionary<string, UserEntry>(obj.Users, StringComparer.OrdinalIgnoreCase);
        return obj;
    }

    private static void SaveIndex(VaultContext ctx)
    {
        SaveIndex(ctx.VaultPath, ctx.Metadata, ctx.Index, ctx.VaultKey);
        FlushJournalAsync(ctx, CancellationToken.None).GetAwaiter().GetResult();
    }

    private static void SaveIndex(string vaultPath, VaultMetadata metadata, VaultIndex index, byte[] vaultKey)
    {
        byte[] bytes = Encoding.UTF8.GetBytes("TheVault.Index:" + metadata.VaultId);
        byte[] plaintext = JsonSerializer.SerializeToUtf8Bytes(index, JsonOptions.Pretty);
        EncryptedPacket value = CryptoService.EncryptAesGcm(vaultKey, plaintext, bytes);
        AtomicFile.WriteAllText(Path.Combine(vaultPath, metadata.IndexFile), JsonSerializer.Serialize(value, JsonOptions.Pretty), Encoding.UTF8);
        index.Nodes.SaveDirtyAsync(CancellationToken.None).GetAwaiter().GetResult();
    }

    private static void SaveObject(string vaultPath, string objectName, EncryptedPacket packet)
    {
        AtomicFile.WriteAllText(Path.Combine(vaultPath, "objects", objectName), JsonSerializer.Serialize(packet, JsonOptions.Pretty), Encoding.UTF8);
    }

    private static EncryptedPacket LoadObject(string vaultPath, string objectName)
    {
        string text = Path.Combine(vaultPath, "objects", objectName);
        if (!File.Exists(text))
        {
            throw new FileNotFoundException("Encrypted object not found.", text);
        }
        return JsonSerializer.Deserialize<EncryptedPacket>(File.ReadAllText(text, Encoding.UTF8), JsonOptions.Pretty) ?? throw new InvalidDataException("Invalid encrypted object packet.");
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

    private static void PromoteVaultVersionForCompressedPayload(VaultContext ctx, EncryptedPacket packet)
    {
        if (string.Equals(packet.CompressionAlgorithm, VaultCompressionService.NoCompression, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        if (ctx.Metadata.Version >= CurrentVaultVersion)
        {
            return;
        }

        ctx.Metadata.Version = CurrentVaultVersion;
        SaveMetadata(ctx.VaultPath, ctx.Metadata, ctx.VaultKey);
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


