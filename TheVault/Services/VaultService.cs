// CryptoVault, Version=1.0.0.0, Culture=neutral, PublicKeyToken=null
// CryptoVault.CommandLine
namespace TheVault.Services;

public sealed class VaultService
{
    private static readonly string[] AllRights = new string[7] { "read", "write", "create", "delete", "list", "admin", "owner" };

    public void Init(CommandLine cli)
    {
        string text = FullPath(cli.Need("path"));
        string text2 = cli.Need("pass");
        string text3 = FullPath(GetKeyPath(cli, text));
        string password = cli.Get("key-pass", text2) ?? text2;
        Directory.CreateDirectory(text);
        Directory.CreateDirectory(Path.Combine(text, "objects"));
        Directory.CreateDirectory(Path.Combine(text, "keys"));
        Directory.CreateDirectory(Path.Combine(text, "journal"));
        if (File.Exists(Path.Combine(text, "vault.json")) && !cli.Has("force"))
        {
            throw new InvalidOperationException("Vault already exists. Use --force to overwrite metadata and encrypted index.");
        }
        RSA rSA;
        if (File.Exists(text3))
        {
            rSA = CryptoService.LoadPrivateKey(text3, password);
            Console.WriteLine("Loaded existing owner key: " + text3);
        }
        else
        {
            rSA = CryptoService.CreateRsa();
            CryptoService.SaveEncryptedPrivateKey(text3, rSA, password);
            Console.WriteLine("Created encrypted owner key: " + text3);
            Console.WriteLine("Created public key: " + CryptoService.GetPublicKeySidecarPath(text3));
        }
        using (rSA)
        {
            string text4 = CryptoService.ExportPublicPem(rSA);
            string text5 = CryptoService.Sha256Hex(text4);
            VaultMetadata metadata = new VaultMetadata
            {
                VaultId = Guid.NewGuid().ToString("N"),
                CreatedUtc = DateTimeOffset.UtcNow.ToString("O"),
                OwnerId = text5,
                OwnerPublicPem = text4,
                Kdf = CryptoService.NewKdf()
            };
            VaultIndex vaultIndex = new VaultIndex();
            vaultIndex.Users[text5] = new UserEntry
            {
                Id = text5,
                Name = "owner",
                PublicPem = text4
            };
            vaultIndex.Nodes["/"] = new VfsNode
            {
                Id = Guid.NewGuid().ToString("N"),
                Type = "dir",
                Name = "/",
                Path = "/",
                ParentPath = "/",
                Acl = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase) { [text5] = AllRights.ToList() }
            };
            vaultIndex.Nodes["/root"] = new VfsNode
            {
                Id = Guid.NewGuid().ToString("N"),
                Type = "dir",
                Name = "root",
                Path = "/root",
                ParentPath = "/",
                Acl = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase) { [text5] = AllRights.ToList() }
            };
            SaveMetadata(text, metadata);
            SaveIndex(text, metadata, vaultIndex, text2);
            Console.WriteLine("Initialized vault: " + text);
            Console.WriteLine("Owner id: " + text5);
        }
    }

    public void Info(CommandLine cli)
    {
        string vaultPath = FullPath(cli.Need("path"));
        VaultMetadata vaultMetadata = LoadMetadata(vaultPath);
        Console.WriteLine("Format: " + vaultMetadata.Format);
        Console.WriteLine("Version: " + vaultMetadata.Version);
        Console.WriteLine("VaultId: " + vaultMetadata.VaultId);
        Console.WriteLine("CreatedUtc: " + vaultMetadata.CreatedUtc);
        Console.WriteLine("OwnerId: " + vaultMetadata.OwnerId);
        Console.WriteLine("IndexFile: " + vaultMetadata.IndexFile);
        Console.WriteLine("KDF: " + vaultMetadata.Kdf.Algorithm + ", iterations=" + vaultMetadata.Kdf.Iterations);
        string? text = cli.Get("pass");
        if (!string.IsNullOrWhiteSpace(text))
        {
            VaultIndex vaultIndex = LoadIndex(vaultPath, vaultMetadata, text);
            Console.WriteLine("Nodes: " + vaultIndex.Nodes.Count);
            Console.WriteLine("Users: " + vaultIndex.Users.Count);
            Console.WriteLine("Journal entries: " + vaultIndex.Journal.Count);
        }
    }

    public void MakeDirectory(CommandLine cli)
    {
        using VaultContext ctx = LoadContext(cli);
        string text = VfsPath.Normalize(cli.Need("vpath"));
        CreateDirectoryNode(ctx, text, "mkdir");
        SaveIndex(ctx);
        Console.WriteLine("Created directory: " + text);
    }

    public void ImportFile(CommandLine cli)
    {
        using VaultContext vaultContext = LoadContext(cli);
        string text = FullPath(cli.Need("src"));
        string requestedVpath = VfsPath.Normalize(cli.Need("vpath"));
        if (File.Exists(text))
        {
            string text2 = ResolveImportDestination(vaultContext.Index, requestedVpath, text);
            ImportRealFile(vaultContext, text, text2, "import");
            SaveIndex(vaultContext);
            Console.WriteLine("Imported file: " + text + " -> " + text2);
            return;
        }
        if (!Directory.Exists(text))
        {
            throw new FileNotFoundException("Source file or directory not found.", text);
        }
        string text3 = ResolveImportDestination(vaultContext.Index, requestedVpath, text);
        (int, int) tuple = ImportRealDirectory(vaultContext, text, text3);
        SaveIndex(vaultContext);
        Console.WriteLine("Imported directory: " + text + " -> " + text3 + " (directories: " + tuple.Item1 + ", files: " + tuple.Item2 + ")");
    }

    public void WriteFile(CommandLine cli)
    {
        using VaultContext vaultContext = LoadContext(cli);
        string text = VfsPath.Normalize(cli.Need("vpath"));
        string? text2 = cli.Get("src");
        string? text3 = cli.Get("text");
        byte[] array;
        if (!string.IsNullOrWhiteSpace(text2))
        {
            array = File.ReadAllBytes(FullPath(text2));
        }
        else
        {
            if (text3 == null)
            {
                throw new ArgumentException("Missing --text or --src.");
            }
            array = Encoding.UTF8.GetBytes(text3);
        }
        WriteFileBytesInternal(vaultContext, text, array);
    }

    public void WriteFileBytes(CommandLine cli, byte[] content)
    {
        ArgumentNullException.ThrowIfNull(content);

        using VaultContext vaultContext = LoadContext(cli);
        string text = VfsPath.Normalize(cli.Need("vpath"));
        WriteFileBytesInternal(vaultContext, text, content);
    }

    public byte[] ReadFileBytes(CommandLine cli)
    {
        using VaultContext ctx = LoadContext(cli);
        string vpath = VfsPath.Normalize(cli.Need("vpath"));
        return ReadVirtualFile(ctx, vpath);
    }

    private static void WriteFileBytesInternal(VaultContext vaultContext, string path, byte[] content)
    {
        if (!vaultContext.Index.Nodes.TryGetValue(path, out VfsNode? value))
        {
            string parentPath = VfsPath.ParentOf(path);
            EnsureDirectory(vaultContext.Index, parentPath);
            EnsureRight(vaultContext, parentPath, "create");
            CreateEncryptedFile(vaultContext, path, content, "write-create");
            SaveIndex(vaultContext);
            Console.WriteLine("Created file: " + path);
            return;
        }
        if (value.Type != "file")
        {
            throw new InvalidOperationException("Virtual path is not a file: " + path);
        }
        EnsureRight(vaultContext, path, "write");
        byte[] fileKeyForActor = GetFileKeyForActor(vaultContext, value);
        EncryptedPacket packet = EncryptFilePayload(path, fileKeyForActor, content);
        string objectName = NewObjectName();
        SaveObject(vaultContext.VaultPath, objectName, packet);
        value.ObjectName = objectName;
        value.Size = content.LongLength;
        value.ModifiedUtc = DateTimeOffset.UtcNow.ToString("O");
        AddJournal(vaultContext, "write", path, new
        {
            type = "write",
            path = path,
            objectName = objectName,
            size = content.LongLength
        });
        SaveIndex(vaultContext);
        Console.WriteLine("Written: " + path);
    }

    public void Cat(CommandLine cli)
    {
        using VaultContext ctx = LoadContext(cli);
        string vpath = VfsPath.Normalize(cli.Need("vpath"));
        byte[] bytes = ReadVirtualFile(ctx, vpath);
        Console.WriteLine(Encoding.UTF8.GetString(bytes));
    }

    public void ExportFile(CommandLine cli)
    {
        using VaultContext ctx = LoadContext(cli);
        string text = VfsPath.Normalize(cli.Need("vpath"));
        string text2 = FullPath(cli.Need("out"));
        byte[] bytes = ReadVirtualFile(ctx, text);
        Directory.CreateDirectory(Path.GetDirectoryName(text2) ?? throw new InvalidOperationException("Unable to determine export directory."));
        File.WriteAllBytes(text2, bytes);
        Console.WriteLine("Exported: " + text + " -> " + text2);
    }

    public void Copy(CommandLine cli)
    {
        using VaultContext ctx = LoadContext(cli);
        string text = VfsPath.Normalize(cli.Need("from"));
        string text2 = VfsPath.Normalize(cli.Need("to"));
        CopyNode(ctx, text, text2);
        AddJournal(ctx, "copy", text2, new
        {
            type = "copy",
            from = text,
            to = text2
        });
        SaveIndex(ctx);
        Console.WriteLine("Copied: " + text + " -> " + text2);
    }

    public void Move(CommandLine cli)
    {
        using VaultContext ctx = LoadContext(cli);
        string text = VfsPath.Normalize(cli.Need("from"));
        string text2 = VfsPath.Normalize(cli.Need("to"));
        MoveNode(ctx, text, text2);
        AddJournal(ctx, "move", text2, new
        {
            type = "move",
            from = text,
            to = text2
        });
        SaveIndex(ctx);
        Console.WriteLine("Moved: " + text + " -> " + text2);
    }

    public void Delete(CommandLine cli)
    {
        using VaultContext ctx = LoadContext(cli);
        string text = VfsPath.Normalize(cli.Need("vpath"));
        DeleteNode(ctx, text, requireRights: true);
        AddJournal(ctx, "delete", text, new
        {
            type = "delete",
            path = text
        });
        SaveIndex(ctx);
        Console.WriteLine("Deleted: " + text);
    }

    public void List(CommandLine cli)
    {
        using VaultContext vaultContext = LoadContext(cli);
        string path = VfsPath.Normalize(cli.Get("vpath", "/"));
        EnsureDirectory(vaultContext.Index, path);
        EnsureRight(vaultContext, path, "list");
        foreach (VfsNode item in (from n in vaultContext.Index.Nodes.Values
                                  where n.Path != "/" && string.Equals(n.ParentPath, path, StringComparison.Ordinal)
                                  orderby n.Type
                                  select n).ThenBy<VfsNode, string>((VfsNode n) => n.Name, StringComparer.OrdinalIgnoreCase).ToList())
        {
            Console.WriteLine(((item.Type == "dir") ? "<DIR>" : item.Size.ToString().PadLeft(8)) + "  " + item.Name);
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
        using VaultContext vaultContext = LoadContext(cli);
        string path = VfsPath.Normalize(vpath);
        EnsureDirectory(vaultContext.Index, path);
        EnsureRight(vaultContext, path, "list");
        return true;
    }

    public void Grant(CommandLine cli)
    {
        using VaultContext vaultContext = LoadContext(cli);
        string text = VfsPath.Normalize(cli.Need("vpath"));
        string text2 = FullPath(cli.Need("user-public"));
        List<string> list = ParseRights(cli.Get("rights", "read"));
        string defaultName = Path.GetFileNameWithoutExtension(text2);
        string name = cli.Get("name", defaultName) ?? defaultName;
        if (!File.Exists(text2))
        {
            throw new FileNotFoundException("User public key not found.", text2);
        }
        EnsureRight(vaultContext, text, "admin");
        if (!vaultContext.Index.Nodes.TryGetValue(text, out VfsNode? value))
        {
            throw new InvalidOperationException("Virtual path not found: " + text);
        }
        string text3 = CryptoService.NormalizePemForHash(File.ReadAllText(text2, Encoding.UTF8));
        string text4 = CryptoService.Sha256Hex(text3);
        vaultContext.Index.Users[text4] = new UserEntry
        {
            Id = text4,
            Name = name,
            PublicPem = text3
        };
        if (value.Type == "file")
        {
            byte[] fileKeyForActor = GetFileKeyForActor(vaultContext, value);
            UpsertFileKeySlot(value, text4, text3, list, fileKeyForActor);
        }
        else
        {
            value.Acl[text4] = list;
            PropagateDirectoryGrantToDescendantFiles(vaultContext, value.Path, text4, text3);
        }
        value.ModifiedUtc = DateTimeOffset.UtcNow.ToString("O");
        AddJournal(vaultContext, "grant", text, new
        {
            type = "grant",
            path = text,
            userId = text4,
            rights = list
        });
        SaveIndex(vaultContext);
        Console.WriteLine("Granted " + string.Join(',', list) + " on " + text + " to " + text4);
    }

    public void Users(CommandLine cli)
    {
        using VaultContext vaultContext = LoadContext(cli);
        foreach (UserEntry item in vaultContext.Index.Users.Values.OrderBy<UserEntry, string>((UserEntry u) => u.Name, StringComparer.OrdinalIgnoreCase))
        {
            Console.WriteLine(item.Name + "  " + item.Id);
        }
    }

    public void ProtectKey(CommandLine cli)
    {
        string path = FullPath(cli.Need("key"));
        string text = FullPath(cli.Need("out"));
        string? text2 = cli.Get("key-pass", cli.Get("pass"));
        if (string.IsNullOrWhiteSpace(text2))
        {
            throw new ArgumentException("Missing --pass or --key-pass.");
        }
        using RSA rsa = CryptoService.ImportPrivatePem(File.ReadAllText(path, Encoding.UTF8));
        CryptoService.SaveEncryptedPrivateKey(text, rsa, text2);
        Console.WriteLine("Protected key written: " + text);
        Console.WriteLine("Public key written: " + CryptoService.GetPublicKeySidecarPath(text));
    }

    public void KeyGen(CommandLine cli)
    {
        string text = FullPath(cli.Need("key"));
        string? text2 = cli.Get("key-pass", cli.Get("pass"));
        if (string.IsNullOrWhiteSpace(text2))
        {
            throw new ArgumentException("Missing --pass or --key-pass.");
        }
        if (!int.TryParse(cli.Get("bits", "3072"), out var result) || result < 2048)
        {
            throw new ArgumentException("--bits must be an integer >= 2048.");
        }
        using RSA rsa = CryptoService.CreateRsa(result);
        CryptoService.SaveEncryptedPrivateKey(text, rsa, text2);
        Console.WriteLine("Created encrypted key: " + text);
        Console.WriteLine("Created public key: " + CryptoService.GetPublicKeySidecarPath(text));
        Console.WriteLine("Key id: " + CryptoService.Sha256Hex(CryptoService.ExportPublicPem(rsa)));
    }

    public void ExportPublicKey(CommandLine cli)
    {
        string? text = cli.Get("key-pass", cli.Get("pass"));
        if (string.IsNullOrWhiteSpace(text))
        {
            throw new ArgumentException("Missing --pass or --key-pass.");
        }
        string text2 = FullPath(cli.Need("key"));
        string text3 = FullPath(cli.Get("out", CryptoService.GetPublicKeySidecarPath(text2)));
        using RSA rsa = CryptoService.LoadPrivateKey(text2, text);
        string text4 = CryptoService.ExportPublicPem(rsa);
        Directory.CreateDirectory(Path.GetDirectoryName(text3) ?? throw new InvalidOperationException("Unable to determine public key output directory."));
        File.WriteAllText(text3, text4, Encoding.UTF8);
        Console.WriteLine("Public key written: " + text3);
        Console.WriteLine("Key id: " + CryptoService.Sha256Hex(text4));
    }

    public VaultSessionInfo GetSessionInfo(CommandLine cli)
    {
        using VaultContext vaultContext = LoadContext(cli);
        UserEntry? value;
        string actorName = ((vaultContext.Index.Users.TryGetValue(vaultContext.ActorId, out value) && !string.IsNullOrWhiteSpace(value.Name)) ? value.Name : Path.GetFileNameWithoutExtension(GetKeyPath(cli, vaultContext.VaultPath)));
        return new VaultSessionInfo(vaultContext.VaultPath, vaultContext.ActorId, actorName, vaultContext.Metadata.OwnerId, FullPath(GetKeyPath(cli, vaultContext.VaultPath)));
    }

    public VaultOverview GetOverview(CommandLine cli)
    {
        using VaultContext vaultContext = LoadContext(cli);
        string actorName = ResolveUserName(vaultContext.Index, vaultContext.Metadata, vaultContext.ActorId);
        return new VaultOverview(vaultContext.VaultPath, vaultContext.ActorId, actorName, vaultContext.Metadata.OwnerId, FullPath(GetKeyPath(cli, vaultContext.VaultPath)), vaultContext.Metadata.Format, vaultContext.Metadata.Version, vaultContext.Metadata.VaultId, vaultContext.Metadata.CreatedUtc, vaultContext.Index.Nodes.Count, vaultContext.Index.Users.Count, vaultContext.Index.Journal.Count);
    }

    public string GetPreferredStartDirectory(CommandLine cli)
    {
        using VaultContext ctx = LoadContext(cli);
        if (ctx.Index.Nodes.ContainsKey("/root") && HasRight(ctx, "/root", "list"))
        {
            return "/root";
        }
        return (from n in ctx.Index.Nodes.Values
                where n.Type == "dir"
                orderby n.Path.Count((char ch) => ch == '/')
                select n).ThenBy<VfsNode, string>((VfsNode n) => n.Path, StringComparer.Ordinal).FirstOrDefault((VfsNode n) => HasRight(ctx, n.Path, "list"))?.Path ?? throw new UnauthorizedAccessException("No accessible directory was found for the current key.");
    }

    public VaultDirectoryView BrowseDirectory(CommandLine cli)
    {
        using VaultContext ctx = LoadContext(cli);
        string path = VfsPath.Normalize(cli.Get("vpath", "/"));
        EnsureDirectory(ctx.Index, path);
        EnsureRight(ctx, path, "list");
        List<VaultEntryView> entries = (from n in (from n in ctx.Index.Nodes.Values
                                                   where n.Path != "/" && string.Equals(n.ParentPath, path, StringComparison.Ordinal)
                                                   orderby n.Type == "dir" descending
                                                   select n).ThenBy<VfsNode, string>((VfsNode n) => n.Name, StringComparer.OrdinalIgnoreCase)
                                        select new VaultEntryView(n.Path, n.Name, n.Type, n.Size, n.ModifiedUtc, n.Type == "file" && HasRight(ctx, n.Path, "read"), n.Type == "file" && HasRight(ctx, n.Path, "write"), n.Type == "dir" && HasRight(ctx, n.Path, "list"), HasRight(ctx, n.Path, "admin"), HasRight(ctx, n.Path, "delete"))).ToList();
        return new VaultDirectoryView(path, entries, HasRight(ctx, path, "create"), HasRight(ctx, path, "admin"), HasRight(ctx, path, "delete"));
    }

    public VaultNodeDetails GetNodeDetails(CommandLine cli)
    {
        using VaultContext vaultContext = LoadContext(cli);
        string text = VfsPath.Normalize(cli.Need("vpath"));
        if (!vaultContext.Index.Nodes.TryGetValue(text, out VfsNode? value))
        {
            throw new InvalidOperationException("Virtual path not found: " + text);
        }
        List<VaultPermissionView> directPermissions = BuildDirectPermissionViews(vaultContext.Index, vaultContext.Metadata, value);
        List<VaultPermissionView> inheritedPermissions = BuildInheritedPermissionViews(vaultContext.Index, vaultContext.Metadata, text);
        return new VaultNodeDetails(value.Path, value.Name, value.Type, value.ParentPath, value.Size, value.CreatedUtc, value.ModifiedUtc, directPermissions, inheritedPermissions, (value.Type == "file") ? HasRight(vaultContext, text, "read") : HasRight(vaultContext, text, "list"), (value.Type == "file") ? HasRight(vaultContext, text, "write") : HasRight(vaultContext, text, "create"), value.Type == "dir" && HasRight(vaultContext, text, "list"), HasRight(vaultContext, text, "admin"), HasRight(vaultContext, text, "delete"));
    }

    public List<VaultUserView> GetUsersView(CommandLine cli)
    {
        using VaultContext vaultContext = LoadContext(cli);
        return (from u in vaultContext.Index.Users.Values.OrderBy<UserEntry, string>((UserEntry u) => u.Name, StringComparer.OrdinalIgnoreCase)
                select new VaultUserView(u.Id, u.Name)).ToList();
    }

    public VaultFileContent ReadFileContent(CommandLine cli)
    {
        using VaultContext ctx = LoadContext(cli);
        string vpath = VfsPath.Normalize(cli.Need("vpath"));
        byte[] array = ReadVirtualFile(ctx, vpath);
        try
        {
            string displayText = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true).GetString(array);
            return new VaultFileContent(IsText: true, displayText, array.LongLength);
        }
        catch (DecoderFallbackException)
        {
            return new VaultFileContent(IsText: false, "Binary file preview is not available. Use Export to save the decrypted file.", array.LongLength);
        }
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

    private static (int Directories, int Files) ImportRealDirectory(VaultContext ctx, string sourceDirectoryPath, string destinationPath)
    {
        CreateDirectoryNode(ctx, destinationPath, null);
        int num = 1;
        int num2 = 0;
        foreach (var item in (from text in Directory.GetDirectories(sourceDirectoryPath, "*", SearchOption.AllDirectories)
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
        }
        foreach (var item2 in (from text in Directory.GetFiles(sourceDirectoryPath, "*", SearchOption.AllDirectories)
                               select new
                               {
                                   SourcePath = text,
                                   RelativePath = NormalizeRelativeFileSystemPath(Path.GetRelativePath(sourceDirectoryPath, text))
                               }).OrderBy(entry => entry.RelativePath, StringComparer.OrdinalIgnoreCase).ToList())
        {
            string destinationPath2 = VfsPath.Normalize(destinationPath + "/" + item2.RelativePath);
            ImportRealFile(ctx, item2.SourcePath, destinationPath2, null);
            num2++;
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
        EncryptedPacket packet = EncryptFilePayload(vpath, fileKey, data);
        string objectName = NewObjectName();
        SaveObject(ctx.VaultPath, objectName, packet);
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

    private static void CopyNode(VaultContext ctx, string sourcePath, string destinationPath)
    {
        VfsNode existingNode = GetExistingNode(ctx.Index, sourcePath);
        EnsurePathMutationAllowed(sourcePath, destinationPath, "copy");
        EnsureDestinationAvailable(ctx, destinationPath);
        if (existingNode.Type == "file")
        {
            CopyFileNode(ctx, existingNode, destinationPath);
            return;
        }
        EnsureRight(ctx, sourcePath, "list");
        CopyDirectoryNode(ctx, sourcePath, destinationPath);
    }

    private static void MoveNode(VaultContext ctx, string sourcePath, string destinationPath)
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
            DeleteNode(ctx, sourcePath, requireRights: false);
        }
        else
        {
            EnsureRight(ctx, sourcePath, "list");
            CopyDirectoryNode(ctx, sourcePath, destinationPath);
            DeleteNode(ctx, sourcePath, requireRights: false);
        }
    }

    private static void DeleteNode(VaultContext ctx, string path, bool requireRights)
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
        }
    }

    private static void CopyDirectoryNode(VaultContext ctx, string sourcePath, string destinationPath)
    {
        foreach (VfsNode item in GetSubtreeSnapshot(ctx.Index, sourcePath))
        {
            string text = RebasePath(item.Path, sourcePath, destinationPath);
            if (item.Type == "dir")
            {
                EnsureRight(ctx, item.Path, "list");
                ctx.Index.Nodes[text] = CloneDirectoryNode(item, text);
            }
            else
            {
                CopyFileNode(ctx, item, text);
            }
        }
    }

    private static void CopyFileNode(VaultContext ctx, VfsNode sourceNode, string destinationPath)
    {
        EnsureRight(ctx, sourceNode.Path, "read");
        byte[] array = ReadVirtualFile(ctx, sourceNode.Path);
        byte[] fileKeyForActor = GetFileKeyForActor(ctx, sourceNode);
        EncryptedPacket packet = EncryptFilePayload(destinationPath, fileKeyForActor, array);
        string objectName = NewObjectName();
        SaveObject(ctx.VaultPath, objectName, packet);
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
        byte[] bytes = Encoding.UTF8.GetBytes(vpath);
        if (encryptedPacket.AadBase64 != Convert.ToBase64String(bytes))
        {
            throw new CryptographicException("AAD/path binding mismatch. Refusing to decrypt.");
        }
        return CryptoService.DecryptAesGcm(fileKeyForActor, encryptedPacket, bytes);
    }

    private static EncryptedPacket EncryptFilePayload(string vpath, byte[] fileKey, byte[] data)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(VfsPath.Normalize(vpath));
        return CryptoService.EncryptAesGcm(fileKey, data, bytes);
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
        foreach (VfsNode item in ctx.Index.Nodes.Values.Where((VfsNode n) => n.Type == "file" && VfsPath.IsChildOf(n.Path, directoryPath)).ToList())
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
        return (from n in index.Nodes.Values
                where string.Equals(n.Path, rootPath, StringComparison.Ordinal) || VfsPath.IsChildOf(n.Path, rootPath)
                orderby PathDepth(n.Path)
                select n).ThenBy<VfsNode, string>((VfsNode n) => n.Path, StringComparer.Ordinal).ToList();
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
        Console.WriteLine(indent + ((vfsNode.Type == "dir") ? "[D] " : "[F] ") + vfsNode.Name);
        if (vfsNode.Type != "dir")
        {
            return;
        }
        foreach (VfsNode item in (from n in ctx.Index.Nodes.Values
                                  where n.Path != "/" && string.Equals(n.ParentPath, path, StringComparison.Ordinal)
                                  orderby n.Type == "dir" descending
                                  select n).ThenBy<VfsNode, string>((VfsNode n) => n.Name, StringComparer.OrdinalIgnoreCase).ToList())
        {
            if ((!(item.Type == "dir") || HasRight(ctx, item.Path, "list")) && (!(item.Type == "file") || HasRight(ctx, item.Path, "read")))
            {
                PrintTree(ctx, item.Path, indent + "  ");
            }
        }
    }

    private static void AddJournal(VaultContext ctx, string type, string path, object operation)
    {
        string operationJson = JsonSerializer.Serialize(operation, JsonOptions.Compact);
        string signatureBase = CryptoService.SignOperation(ctx.ActorKey, operationJson);
        ctx.Index.Journal.Add(new JournalEntry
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
        VaultIndex vaultIndex = LoadIndex(vaultPath, metadata, text);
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
        return new VaultContext(vaultPath, metadata, vaultIndex, rSA, text3, text);
    }

    private static VaultMetadata LoadMetadata(string vaultPath)
    {
        string text = Path.Combine(vaultPath, "vault.json");
        if (!File.Exists(text))
        {
            throw new FileNotFoundException("vault.json not found. Run init first.", text);
        }
        return JsonSerializer.Deserialize<VaultMetadata>(File.ReadAllText(text, Encoding.UTF8), JsonOptions.Pretty) ?? throw new InvalidDataException("Invalid vault metadata.");
    }

    private static void SaveMetadata(string vaultPath, VaultMetadata metadata)
    {
        Directory.CreateDirectory(vaultPath);
        File.WriteAllText(Path.Combine(vaultPath, "vault.json"), JsonSerializer.Serialize(metadata, JsonOptions.Pretty), Encoding.UTF8);
    }

    private static VaultIndex LoadIndex(string vaultPath, VaultMetadata metadata, string pass)
    {
        string text = Path.Combine(vaultPath, metadata.IndexFile);
        if (!File.Exists(text))
        {
            throw new FileNotFoundException("Encrypted index not found.", text);
        }
        EncryptedPacket packet = JsonSerializer.Deserialize<EncryptedPacket>(File.ReadAllText(text, Encoding.UTF8), JsonOptions.Pretty) ?? throw new InvalidDataException("Invalid encrypted index packet.");
        byte[] key = CryptoService.DeriveKey(pass, metadata.Kdf);
        byte[] bytes = Encoding.UTF8.GetBytes("CryptoVault.Index:" + metadata.VaultId);
        VaultIndex? obj = JsonSerializer.Deserialize<VaultIndex>(CryptoService.DecryptAesGcm(key, packet, bytes), JsonOptions.Pretty) ?? throw new InvalidDataException("Invalid decrypted index JSON.");
        obj.Nodes = new Dictionary<string, VfsNode>(obj.Nodes, StringComparer.Ordinal);
        obj.Users = new Dictionary<string, UserEntry>(obj.Users, StringComparer.OrdinalIgnoreCase);
        return obj;
    }

    private static void SaveIndex(VaultContext ctx)
    {
        SaveIndex(ctx.VaultPath, ctx.Metadata, ctx.Index, ctx.VaultPassword);
    }

    private static void SaveIndex(string vaultPath, VaultMetadata metadata, VaultIndex index, string pass)
    {
        byte[] key = CryptoService.DeriveKey(pass, metadata.Kdf);
        byte[] bytes = Encoding.UTF8.GetBytes("CryptoVault.Index:" + metadata.VaultId);
        byte[] plaintext = JsonSerializer.SerializeToUtf8Bytes(index, JsonOptions.Pretty);
        EncryptedPacket value = CryptoService.EncryptAesGcm(key, plaintext, bytes);
        File.WriteAllText(Path.Combine(vaultPath, metadata.IndexFile), JsonSerializer.Serialize(value, JsonOptions.Pretty), Encoding.UTF8);
    }

    private static void SaveObject(string vaultPath, string objectName, EncryptedPacket packet)
    {
        File.WriteAllText(Path.Combine(vaultPath, "objects", objectName), JsonSerializer.Serialize(packet, JsonOptions.Pretty), Encoding.UTF8);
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
        return Guid.NewGuid().ToString("N") + ".blob.json";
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


