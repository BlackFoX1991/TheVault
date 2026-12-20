namespace TheVault.Services;

public sealed partial class VaultService
{
    public async Task InitAsync(CommandLine cli, CancellationToken cancellationToken = default)
    {
        string vaultPath = FullPath(cli.Need("path"));
        string vaultPassword = cli.Need("pass");
        string keyPath = FullPath(GetKeyPath(cli, vaultPath));
        string password = cli.Get("key-pass", vaultPassword) ?? vaultPassword;
        await using IAsyncDisposable access = await AcquireVaultWriteAsync(vaultPath, cancellationToken);

        bool vaultExists = File.Exists(Path.Combine(vaultPath, "vault.json"));
        if (vaultExists && !cli.Flag("force"))
        {
            throw new InvalidOperationException("Vault already exists. Use --force to overwrite metadata and encrypted index.");
        }

        string? profileOption = cli.Get("profile");
        VaultCryptoProfile? requestedProfile = profileOption is null ? null : VaultIdentity.ParseProfile(profileOption);
        bool existingKey = File.Exists(keyPath);
        using VaultIdentity identity = existingKey
            ? await VaultIdentity.LoadAsync(keyPath, password, cli.Flag("allow-unencrypted-key"), cancellationToken)
            : VaultIdentity.Generate(requestedProfile ?? VaultCryptoProfile.Rsa);
        if (requestedProfile is VaultCryptoProfile selectedProfile)
        {
            EnsureProfile(identity, selectedProfile);
        }

        if (existingKey)
        {
            VaultOutput.Write("Loaded existing owner key: " + keyPath);
        }
        else
        {
            await identity.SaveAsync(keyPath, password, cancellationToken);
            VaultOutput.Write("Created encrypted owner key: " + keyPath);
            VaultOutput.Write("Created public key: " + CryptoService.GetPublicKeySidecarPath(keyPath));
        }

        string publicPem = identity.ExportPublicKey();
        string ownerId = CryptoService.Sha256Hex(publicPem);
        VaultMetadata metadata = new VaultMetadata
        {
            VaultId = Guid.NewGuid().ToString("N"),
            Version = identity.Profile == VaultCryptoProfile.PostQuantum ? VaultMetadata.PostQuantumCurrentVersion : VaultMetadata.RsaCurrentVersion,
            CreatedUtc = UtcNow.ToString("O"),
            OwnerId = ownerId,
            OwnerPublicPem = publicPem,
            Name = NormalizeOptionalName(cli.Get("name")),
            ContentCompression = cli.Flag("compress"),
            Kdf = CryptoService.NewKdf(),
            // New vaults sign rights and contents from the start (the anchor pins it).
            PermissionsSigned = true
        };

        // Optional KDF hardening; stored in vault.json so it is reproducible and travels with the vault.
        ApplyKdfOverrides(metadata.Kdf, cli);

        // Initialize the journal hash-chain anchor; its presence marks the vault as chained.
        metadata.JournalCount = 0;
        metadata.JournalHeadHash = JournalGenesisHash(metadata.VaultId);
        metadata.JournalFile = VaultJournalStore.DefaultJournalFile;
        metadata.JournalLength = 0;

        byte[] vaultKey = CryptoService.DeriveKey(vaultPassword, metadata.Kdf);
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (vaultExists)
            {
                // A fresh VaultId uses different keys for the index, segments and journal.
                ResetEncryptedVaultState(vaultPath);
            }

            Directory.CreateDirectory(Path.Combine(vaultPath, "objects"));
            Directory.CreateDirectory(Path.Combine(vaultPath, "keys"));
            Directory.CreateDirectory(Path.Combine(vaultPath, "journal"));

            VaultIndex vaultIndex = new VaultIndex
            {
                Nodes = CreateNodeStore(vaultPath, vaultKey, metadata)
            };
            AttachRecordStores(vaultIndex, vaultPath, vaultKey, metadata);
            vaultIndex.Users[ownerId] = new UserEntry
            {
                Id = ownerId,
                Name = "owner",
                PublicPem = publicPem
            };

            vaultIndex.Nodes["/"] = new VfsNode
            {
                Id = Guid.NewGuid().ToString("N"),
                Type = "dir",
                Name = "/",
                Path = "/",
                ParentPath = "/",
                Acl = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase) { [ownerId] = AllRights.ToList() }
            };

            vaultIndex.Nodes["/root"] = new VfsNode
            {
                Id = Guid.NewGuid().ToString("N"),
                Type = "dir",
                Name = "root",
                Path = "/root",
                ParentPath = "/",
                Acl = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase) { [ownerId] = AllRights.ToList() }
            };

            // Write index + segments first so the freshness manifest can be populated, then
            // persist the metadata (manifest + journal anchor) last.
            await WriteStateAsync(vaultPath, metadata, vaultIndex, vaultKey, cancellationToken);
            await SaveMetadataAsync(vaultPath, metadata, vaultKey, cancellationToken);
            // Establish the portable anti-rollback anchor next to the owner key (trust-on-first-use).
            await VaultAnchorStore.RecordAsync(keyPath, vaultKey, metadata);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(vaultKey);
        }

        VaultOutput.Write("Initialized vault: " + vaultPath);
        VaultOutput.Write("Owner id: " + ownerId);
    }

    /// <summary>
    /// Removes the encrypted state of a previous vault during <c>init --force</c>: the segment and
    /// object stores, the journal, and any encrypted index file(s). The <c>keys/</c> directory is
    /// intentionally left intact so an existing owner key can be reused.
    /// </summary>
    private static void ResetEncryptedVaultState(string vaultPath)
    {
        foreach (string subdirectory in new[] { "objects", "segments", "journal" })
        {
            string path = Path.Combine(vaultPath, subdirectory);
            if (Directory.Exists(path))
            {
                Directory.Delete(path, recursive: true);
            }
        }

        foreach (string indexFile in Directory.EnumerateFiles(vaultPath, "*.enc"))
        {
            File.Delete(indexFile);
        }
    }

    public async Task MakeDirectoryAsync(CommandLine cli, VaultExecutionOptions? options = null)
    {
        CancellationToken cancellationToken = GetCancellationToken(options);
        await using IAsyncDisposable access = await AcquireWriteAccessAsync(cli, cancellationToken);
        using VaultContext ctx = await LoadContextAsync(cli, cancellationToken);
        string path = VfsPath.Normalize(cli.Need("vpath"));
        OperationProgressTracker tracker = new(options, 2, "steps");
        tracker.Report("Preparing folder creation", path);
        CreateDirectoryNode(ctx, path, "mkdir");
        tracker.Advance("Creating folder", path);
        await SaveIndexAsync(ctx, cancellationToken);
        tracker.Advance("Saving index", ctx.VaultPath);
        VaultOutput.Write("Created directory: " + path);
    }

    /// <summary>Imports 'src' into 'vpath'; returns the vault path it was imported to.</summary>
    public async Task<string> ImportFileAsync(CommandLine cli, VaultExecutionOptions? options = null)
    {
        IReadOnlyList<string> resolved = await ImportManyAsync(cli, [cli.Need("src")], options);
        return resolved.Count > 0 ? resolved[0] : VfsPath.Normalize(cli.Need("vpath"));
    }

    /// <summary>
    /// Imports files and directories into the folder 'vpath' (or as 'vpath' when it does not exist yet).
    /// Returns, in source order, the vault path each source was imported to (names are de-duplicated,
    /// so it can differ from the requested one).
    /// </summary>
    public async Task<IReadOnlyList<string>> ImportManyAsync(CommandLine cli, IReadOnlyList<string> sourcePaths, VaultExecutionOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(sourcePaths);

        CancellationToken cancellationToken = GetCancellationToken(options);
        await using IAsyncDisposable access = await AcquireWriteAccessAsync(cli, cancellationToken);
        using VaultContext ctx = await LoadContextAsync(cli, cancellationToken);
        string requestedVpath = VfsPath.Normalize(cli.Need("vpath"));
        List<string> normalizedSourcePaths = sourcePaths
            .Where(path => !string.IsNullOrWhiteSpace(path))
            .Select(FullPath)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (normalizedSourcePaths.Count == 0)
        {
            return [];
        }

        List<string> resolvedPaths = new(normalizedSourcePaths.Count);
        // Case-insensitive: names that differ only in case cannot both be created (see FindCaseTwin).
        HashSet<string> reservedPaths = new(StringComparer.OrdinalIgnoreCase);
        List<PreparedBatchFileImport> fileImports = new();
        List<BatchDirectoryImportJournal> directoryJournals = new();

        foreach (string sourcePath in normalizedSourcePaths)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (File.Exists(sourcePath))
            {
                string destinationPath = ResolveBatchImportDestination(ctx, reservedPaths, requestedVpath, sourcePath);
                reservedPaths.Add(destinationPath);
                VfsPath.ValidateNewName(destinationPath);
                fileImports.Add(new PreparedBatchFileImport(sourcePath, destinationPath, new FileInfo(sourcePath).Length, JournalType: "import"));
                resolvedPaths.Add(destinationPath);
                continue;
            }

            if (!Directory.Exists(sourcePath))
            {
                throw new FileNotFoundException("Source file or directory not found.", sourcePath);
            }

            string directoryDestinationPath = ResolveBatchImportDestination(ctx, reservedPaths, requestedVpath, sourcePath);
            (int directoryCount, int fileCount) = PlanDirectoryImport(ctx, sourcePath, directoryDestinationPath, reservedPaths, fileImports, cancellationToken);
            directoryJournals.Add(new BatchDirectoryImportJournal(sourcePath, directoryDestinationPath, directoryCount, fileCount));
            resolvedPaths.Add(directoryDestinationPath);
        }

        VaultBatchProgressReporter progress = new(options, fileImports.Sum(item => item.ProgressUnits), "bytes");
        progress.Report("Preparing import batch", requestedVpath);

        int fileWorkers = ResolveMaxDegreeOfParallelism(options, fileImports.Count);
        int? chunkWorkers = fileWorkers == 1 ? options?.MaxDegreeOfParallelism : 1;
        VfsNode?[] stagedNodes = new VfsNode[fileImports.Count];
        try
        {
            await Parallel.ForAsync(0, fileImports.Count, new ParallelOptions
            {
                CancellationToken = cancellationToken,
                MaxDegreeOfParallelism = fileWorkers
            }, async (index, token) =>
            {
                PreparedBatchFileImport item = fileImports[index];
                string objectName = NewObjectName();
                string bindingId = VaultObjectStorageService.CreateBindingId();
                string objectPath = GetObjectFilePath(ctx.VaultPath, objectName);
                byte[] fileKey = CryptoService.RandomBytes(32);
                try
                {
                    (long size, string sha256) = await VaultObjectStorageService.WriteObjectFromFileAsync(
                        item.SourcePath, objectPath, bindingId, item.DestinationPath, fileKey, ctx.Metadata.ContentCompression,
                        token, progress.CreateFileProgressCallback(item.DestinationPath, item.DestinationPath, "Importing file", item.ProgressUnits),
                        chunkWorkers);

                    // Resolving inherited grants can load additional index segments.
                    lock (ctx.Index)
                    {
                        stagedNodes[index] = BuildModernFileNode(ctx, item.DestinationPath, size, objectName, bindingId, fileKey, sha256);
                    }
                    progress.MarkItemCompleted(item.DestinationPath, item.DestinationPath, "Imported file", item.ProgressUnits);
                }
                catch
                {
                    TryDeleteUncommittedObject(ctx.VaultPath, objectName);
                    throw;
                }
                finally
                {
                    CryptographicOperations.ZeroMemory(fileKey);
                }
            });

            for (int index = 0; index < fileImports.Count; index++)
            {
                PreparedBatchFileImport item = fileImports[index];
                VfsNode node = stagedNodes[index]!;
                ctx.Index.Nodes[node.Path] = node;
                if (item.JournalType is not null)
                {
                    AddJournal(ctx, item.JournalType, node.Path, new
                    {
                        type = item.JournalType,
                        path = node.Path,
                        objectName = node.ObjectName,
                        size = node.Size
                    });
                }
            }

            foreach (BatchDirectoryImportJournal journal in directoryJournals)
            {
                AddJournal(ctx, "import", journal.DestinationPath, new
                {
                    type = "import-dir",
                    source = journal.SourcePath,
                    path = journal.DestinationPath,
                    directories = journal.DirectoryCount,
                    files = journal.FileCount
                });
            }

            progress.Report("Saving index", ctx.VaultPath);
            cancellationToken.ThrowIfCancellationRequested();
        }
        catch
        {
            foreach (VfsNode? node in stagedNodes)
                TryDeleteUncommittedObject(ctx.VaultPath, node?.ObjectName);
            throw;
        }

        // All workers have finished and their blobs are durable. Complete the index/journal commit together.
        await SaveIndexAsync(ctx, CancellationToken.None);
        progress.Complete("Import batch completed", requestedVpath);
        foreach (PreparedBatchFileImport item in fileImports.Where(item => item.JournalType is not null))
            VaultOutput.Write("Imported file: " + item.SourcePath + " -> " + item.DestinationPath);
        foreach (BatchDirectoryImportJournal journal in directoryJournals)
            VaultOutput.Write("Imported directory: " + journal.SourcePath + " -> " + journal.DestinationPath + " (directories: " + journal.DirectoryCount + ", files: " + journal.FileCount + ")");
        return resolvedPaths;
    }

    public async Task WriteFileAsync(CommandLine cli, VaultExecutionOptions? options = null)
    {
        CancellationToken cancellationToken = GetCancellationToken(options);
        await using IAsyncDisposable access = await AcquireWriteAccessAsync(cli, cancellationToken);
        using VaultContext vaultContext = await LoadContextAsync(cli, cancellationToken);
        string path = VfsPath.Normalize(cli.Need("vpath"));
        string? sourcePath = cli.Get("src");
        string? text = cli.Get("text");
        ISet<string> orphanCandidates = vaultContext.ObjectsToDeleteAfterCommit;
        OperationProgressTracker tracker = new(options, string.IsNullOrWhiteSpace(sourcePath) ? 2 : 3, "steps");
        tracker.Report("Preparing file write", path);
        if (!string.IsNullOrWhiteSpace(sourcePath))
        {
            tracker.Advance("Reading source file", sourcePath);
            await WriteFileFromSourceAsync(vaultContext, path, FullPath(sourcePath), cancellationToken, tracker, orphanCandidates, options?.MaxDegreeOfParallelism);
        }
        else
        {
            if (text == null)
            {
                throw new ArgumentException("Missing --text or --src.");
            }

            await WriteFileBytesInternalAsync(vaultContext, path, Encoding.UTF8.GetBytes(text), cancellationToken, tracker, orphanCandidates, options?.MaxDegreeOfParallelism);
        }
    }

    public Task WriteFileBytesAsync(CommandLine cli, byte[] content, VaultExecutionOptions? options = null) =>
        WriteFileBytesAsync(cli, content, options, verifyEditorVersion: false, expectedSha256: null);

    public Task WriteEditedFileBytesAsync(CommandLine cli, byte[] content, byte[]? expectedSha256, VaultExecutionOptions? options = null) =>
        WriteFileBytesAsync(cli, content, options, verifyEditorVersion: true, expectedSha256);

    private async Task WriteFileBytesAsync(CommandLine cli, byte[] content, VaultExecutionOptions? options,
        bool verifyEditorVersion, byte[]? expectedSha256)
    {
        ArgumentNullException.ThrowIfNull(content);

        CancellationToken cancellationToken = GetCancellationToken(options);
        await using IAsyncDisposable access = await AcquireWriteAccessAsync(cli, cancellationToken);
        using VaultContext vaultContext = await LoadContextAsync(cli, cancellationToken);
        string path = VfsPath.Normalize(cli.Need("vpath"));
        if (verifyEditorVersion)
            await VerifyEditorVersionAsync(vaultContext, path, expectedSha256, cancellationToken, options?.MaxDegreeOfParallelism);
        OperationProgressTracker tracker = new(options, 2, "steps");
        tracker.Report("Preparing file write", path);
        await WriteFileBytesInternalAsync(vaultContext, path, content, cancellationToken, tracker, vaultContext.ObjectsToDeleteAfterCommit, options?.MaxDegreeOfParallelism);
    }

    private static async Task VerifyEditorVersionAsync(VaultContext vaultContext, string path, byte[]? expectedSha256,
        CancellationToken cancellationToken, int? maxWorkers)
    {
        bool exists = vaultContext.Index.Nodes.TryGetValue(path, out VfsNode? node);
        if (expectedSha256 is null)
        {
            string parent = VfsPath.ParentOf(path);
            EnsureDirectory(vaultContext.Index, parent);
            EnsureRight(vaultContext, parent, "create");
            if (exists)
                throw new VaultFileConflictException(path, creating: true);
            return;
        }

        if (node?.Type != "file")
            throw new VaultFileConflictException(path, creating: false);
        EnsureRight(vaultContext, path, "write");
        // Only compared with what the caller saw, never handed out.
        byte[] current = await ReadVirtualFileAsync(vaultContext, path, cancellationToken, maxWorkers, allowUnverified: true);
        try
        {
            Span<byte> digest = stackalloc byte[32];
            SHA256.HashData(current, digest);
            bool matches = CryptographicOperations.FixedTimeEquals(digest, expectedSha256);
            CryptographicOperations.ZeroMemory(digest);
            if (!matches)
                throw new VaultFileConflictException(path, creating: false);
        }
        finally { CryptographicOperations.ZeroMemory(current); }
    }

    public Task<byte[]> ReadFileBytesAsync(CommandLine cli, CancellationToken cancellationToken = default) =>
        ReadFileBytesAsync(cli, cancellationToken, maxWorkers: null);

    public async Task<byte[]> ReadFileBytesAsync(CommandLine cli, CancellationToken cancellationToken, int? maxWorkers)
    {
        await using IAsyncDisposable access = await AcquireReadAccessAsync(cli, cancellationToken);
        using VaultContext ctx = await LoadContextAsync(cli, cancellationToken);
        string vpath = VfsPath.Normalize(cli.Need("vpath"));
        return await ReadVirtualFileAsync(ctx, vpath, cancellationToken, maxWorkers, cli.Flag("allow-unverified"));
    }

    public async Task ExportFileAsync(CommandLine cli, VaultExecutionOptions? options = null)
    {
        CancellationToken cancellationToken = GetCancellationToken(options);
        await using IAsyncDisposable access = await AcquireReadAccessAsync(cli, cancellationToken);
        using VaultContext ctx = await LoadContextAsync(cli, cancellationToken);
        string vpath = VfsPath.Normalize(cli.Need("vpath"));
        string outputPath = FullPath(cli.Need("out"));
        OperationProgressTracker tracker = new(options, 2, "steps");
        tracker.Report("Preparing export", vpath);
        await ExportVirtualFileToPathAsync(ctx, vpath, outputPath, cancellationToken, maxWorkers: options?.MaxDegreeOfParallelism,
            allowUnverified: AllowUnverified(cli, options));
        tracker.Advance("Decrypting and writing file", vpath);
        tracker.Advance("Writing output file", outputPath);
        VaultOutput.Write("Exported: " + vpath + " -> " + outputPath);
    }

    public async Task ExportManyAsync(CommandLine cli, IReadOnlyList<VaultExportRequest> requests, VaultExecutionOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(requests);

        CancellationToken cancellationToken = GetCancellationToken(options);
        await using IAsyncDisposable access = await AcquireReadAccessAsync(cli, cancellationToken);
        using VaultContext ctx = await LoadContextAsync(cli, cancellationToken);
        List<PreparedBatchFileExport> exports = new(requests.Count);
        try
        {
            foreach (VaultExportRequest request in requests)
            {
                cancellationToken.ThrowIfCancellationRequested();
                string sourcePath = VfsPath.Normalize(request.SourcePath);
                VfsNode node = GetExistingNode(ctx.Index, sourcePath);
                if (node.Type != "file")
                {
                    throw new InvalidOperationException("Virtual path is not a file: " + sourcePath);
                }

                EnsureRight(ctx, sourcePath, "read");
                EnsureTrustedContent(ctx, node, AllowUnverified(cli, options));
                exports.Add(new PreparedBatchFileExport(sourcePath, FullPath(request.OutputPath), node, GetFileKeyForActor(ctx, node)));
            }

            if (exports.Count == 0)
            {
                return;
            }

            long totalBytes = Math.Max(exports.Sum(item => item.ProgressUnits), 1L);
            VaultBatchProgressReporter progress = new(options, totalBytes, "bytes");
            progress.Report("Preparing export batch", exports.Count == 1 ? exports[0].SourcePath : exports.Count + " files");

            var pathComparison = OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
            int maxDegreeOfParallelism = exports.Select(item => item.OutputPath).Distinct(pathComparison).Count() == exports.Count
                ? ResolveMaxDegreeOfParallelism(options, exports.Count) : 1;
            await Parallel.ForEachAsync(exports, new ParallelOptions
            {
                CancellationToken = cancellationToken,
                MaxDegreeOfParallelism = maxDegreeOfParallelism
            }, async (item, token) =>
            {
                await ExportPreparedFileToPathAsync(
                    ctx.VaultPath,
                    item.Node,
                    item.SourcePath,
                    item.OutputPath,
                    item.FileKey,
                    token,
                    progress.CreateFileProgressCallback(item.OutputPath, item.SourcePath, "Exporting file", item.ProgressUnits),
                    maxWorkers: maxDegreeOfParallelism == 1 ? options?.MaxDegreeOfParallelism : 1);

                progress.MarkItemCompleted(item.OutputPath, item.SourcePath, "Exported file", item.ProgressUnits);
                VaultOutput.Write("Exported: " + item.SourcePath + " -> " + item.OutputPath);
            });

            progress.Complete("Export batch completed", exports.Count == 1 ? exports[0].SourcePath : exports.Count + " files");
        }
        finally
        {
            // Wipe every unwrapped file key materialized for the batch.
            foreach (PreparedBatchFileExport export in exports)
            {
                CryptographicOperations.ZeroMemory(export.FileKey);
            }
        }
    }

    public Task CopyAsync(CommandLine cli, VaultExecutionOptions? options = null) =>
        CopyManyAsync(cli, [new VaultCopyRequest(cli.Need("from"), cli.Need("to"))], options);

    public async Task CopyManyAsync(CommandLine cli, IReadOnlyList<VaultCopyRequest> requests, VaultExecutionOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(requests);
        if (requests.Count == 0)
            return;

        CancellationToken cancellationToken = GetCancellationToken(options);
        await using IAsyncDisposable access = await AcquireWriteAccessAsync(cli, cancellationToken);
        using VaultContext ctx = await LoadContextAsync(cli, cancellationToken);
        var copies = requests.Select(request => new VaultCopyRequest(VfsPath.Normalize(request.SourcePath),
            VfsPath.Normalize(request.DestinationPath))).ToArray();
        List<VfsNode> stagedNodes = new();
        List<PreparedFileCopy> files = new();
        HashSet<string> destinations = new(StringComparer.Ordinal);
        foreach (VaultCopyRequest copy in copies)
        {
            cancellationToken.ThrowIfCancellationRequested();
            GetExistingNode(ctx.Index, copy.SourcePath);
            EnsurePathMutationAllowed(copy.SourcePath, copy.DestinationPath, "copy");
            EnsureDestinationAvailable(ctx, copy.DestinationPath);
            foreach (VfsNode source in GetSubtreeSnapshot(ctx.Index, copy.SourcePath))
            {
                cancellationToken.ThrowIfCancellationRequested();
                string path = RebasePath(source.Path, copy.SourcePath, copy.DestinationPath);
                if (!destinations.Add(path))
                    throw new InvalidOperationException("Virtual path already exists: " + path);

                bool directory = source.Type == "dir";
                EnsureRight(ctx, source.Path, directory ? "list" : "read");
                VfsNode target;
                if (directory)
                {
                    target = CloneDirectoryNode(ctx, source, path);
                }
                else
                {
                    // The copier signs the copy as its writer: content that is not covered by a valid
                    // signature is not copied (that would make it valid).
                    EnsureTrustedContent(ctx, source, AllowUnverified(cli, options));
                    target = CloneFileReferenceNode(source, path);
                    AssignCreatedNodeId(ctx, target);
                }
                if (!directory)
                {
                    target.ObjectName = NewObjectName();
                    target.ObjectBindingId = VaultObjectStorageService.CreateBindingId();
                    files.Add(new PreparedFileCopy(source, target));
                }
                stagedNodes.Add(target);
            }
        }

        string destination = copies.Length == 1 ? copies[0].DestinationPath : ctx.VaultPath;
        VaultBatchProgressReporter progress = new(options, files.Sum(file => Math.Max(file.Source.Size, 1L)), "bytes");
        progress.Report("Preparing copy", destination);
        int fileWorkers = ResolveMaxDegreeOfParallelism(options, files.Count);
        int? chunkWorkers = fileWorkers == 1 ? options?.MaxDegreeOfParallelism : 1;
        // A copy is a new file: it gets its own file key, and its slots are built for the destination
        // (owner, the copying user, and whoever inherits access there), not cloned from the source.
        byte[][] copyKeys = files.Select(_ => CryptoService.RandomBytes(32)).ToArray();
        try
        {
            await Parallel.ForAsync(0, files.Count, new ParallelOptions
            {
                CancellationToken = cancellationToken,
                MaxDegreeOfParallelism = fileWorkers
            }, async (index, token) =>
            {
                PreparedFileCopy file = files[index];
                string path = file.Destination.Path;
                long units = Math.Max(file.Source.Size, 1L);
                await CopyFileObjectAsync(ctx, file, copyKeys[index], token, progress.CreateFileProgressCallback(path, path, "Copying file", units), chunkWorkers);
                progress.MarkItemCompleted(path, path, "Copied file", units);
            });

            foreach (VfsNode node in stagedNodes)
                ctx.Index.Nodes[node.Path] = node;

            // Built after all copied folders are in the index, so their (copied) ACLs count as well.
            for (int index = 0; index < files.Count; index++)
            {
                VfsNode copied = files[index].Destination;
                copied.KeySlots = BuildInitialFileKeySlots(ctx, copied, copyKeys[index]);
                copied.WrittenUtc = UtcNow.ToString("O");
                SignContent(ctx, copied, copied.ObjectSha256!);
            }

            foreach (VaultCopyRequest copy in copies)
            {
                AddJournal(ctx, "copy", copy.DestinationPath, new { type = "copy", from = copy.SourcePath, to = copy.DestinationPath });
            }
            progress.Report("Saving index", ctx.VaultPath);
            cancellationToken.ThrowIfCancellationRequested();
        }
        catch
        {
            foreach (PreparedFileCopy file in files)
                TryDeleteUncommittedObject(ctx.VaultPath, file.Destination.ObjectName);
            throw;
        }
        finally
        {
            foreach (byte[] key in copyKeys)
                CryptographicOperations.ZeroMemory(key);
        }

        await SaveIndexAsync(ctx, CancellationToken.None);
        progress.Complete("Copy completed", destination);
        foreach (VaultCopyRequest copy in copies)
            VaultOutput.Write("Copied: " + copy.SourcePath + " -> " + copy.DestinationPath);
    }

    public async Task MoveAsync(CommandLine cli, VaultExecutionOptions? options = null)
    {
        CancellationToken cancellationToken = GetCancellationToken(options);
        await using IAsyncDisposable access = await AcquireWriteAccessAsync(cli, cancellationToken);
        using VaultContext ctx = await LoadContextAsync(cli, cancellationToken);
        string sourcePath = VfsPath.Normalize(cli.Need("from"));
        string destinationPath = VfsPath.Normalize(cli.Need("to"));
        int nodeCount = GetSubtreeSnapshot(ctx.Index, sourcePath).Count;
        OperationProgressTracker tracker = new(options, nodeCount + 1, "items");
        tracker.Report("Preparing move", sourcePath);
        await MoveNodeAsync(ctx, sourcePath, destinationPath, cancellationToken, tracker, ctx.ObjectsToDeleteAfterCommit, options?.MaxDegreeOfParallelism);
        AddJournal(ctx, "move", destinationPath, new
        {
            type = "move",
            from = sourcePath,
            to = destinationPath
        });
        await SaveIndexAsync(ctx, cancellationToken);
        tracker.Advance("Saving index", ctx.VaultPath);
        VaultOutput.Write("Moved: " + sourcePath + " -> " + destinationPath);
    }

    public async Task DeleteAsync(CommandLine cli, VaultExecutionOptions? options = null)
    {
        CancellationToken cancellationToken = GetCancellationToken(options);
        await using IAsyncDisposable access = await AcquireWriteAccessAsync(cli, cancellationToken);
        using VaultContext ctx = await LoadContextAsync(cli, cancellationToken);
        string path = VfsPath.Normalize(cli.Need("vpath"));
        int nodeCount = GetSubtreeSnapshot(ctx.Index, path).Count;
        OperationProgressTracker tracker = new(options, nodeCount + 1, "items");
        tracker.Report("Preparing delete", path);
        bool trashed = await DeleteNodeAsync(ctx, path, requireRights: true, cancellationToken, tracker, ctx.ObjectsToDeleteAfterCommit, permanent: cli.Flag("permanent"));
        if (!trashed)
        {
            AddJournal(ctx, "delete", path, new
            {
                type = "delete",
                path = path
            });
        }
        await SaveIndexAsync(ctx, cancellationToken);
        tracker.Advance("Saving index", ctx.VaultPath);
        VaultOutput.Write((trashed ? "Moved to the trash: " : "Deleted: ") + path);
    }

    public async Task<bool> CanEnterDirectoryAsync(CommandLine cli, string vpath, CancellationToken cancellationToken = default)
    {
        await using IAsyncDisposable access = await AcquireReadAccessAsync(cli, cancellationToken);
        using VaultContext vaultContext = await LoadContextAsync(cli, cancellationToken);
        string path = VfsPath.Normalize(vpath);
        EnsureDirectory(vaultContext.Index, path);
        EnsureRight(vaultContext, path, "list");
        return true;
    }

    public async Task GrantAsync(CommandLine cli, CancellationToken cancellationToken = default)
    {
        await using IAsyncDisposable access = await AcquireWriteAccessAsync(cli, cancellationToken);
        using VaultContext vaultContext = await LoadContextAsync(cli, cancellationToken);
        string path = VfsPath.Normalize(cli.Need("vpath"));
        string userPublicKeyPath = FullPath(cli.Need("user-public"));
        List<string> rights = ParseRights(cli.Get("rights", "read"));
        string defaultName = Path.GetFileNameWithoutExtension(userPublicKeyPath);
        string name = cli.Get("name", defaultName) ?? defaultName;
        if (!File.Exists(userPublicKeyPath))
        {
            throw new FileNotFoundException("User public key not found.", userPublicKeyPath);
        }

        EnsureRight(vaultContext, path, "admin");
        if (!vaultContext.Index.Nodes.TryGetValue(path, out VfsNode? value))
        {
            throw new InvalidOperationException("Virtual path not found: " + path);
        }

        // Rights on a file live in its key slot, which exists only for read or write. Anything else would be
        // dropped while the grant is reported (and journaled) as done.
        if (value.Type == "file" && !RequiresFileKey(rights))
        {
            throw new ArgumentException($"A grant on a file needs read or write (asked: {string.Join(',', rights)}). Grant other rights on the folder.");
        }

        using VaultIdentity recipient = VaultIdentity.ImportPublicKey(await File.ReadAllTextAsync(userPublicKeyPath, Encoding.UTF8, cancellationToken));
        EnsureProfile(recipient, vaultContext.Metadata.CryptoProfile);
        string publicPem = recipient.ExportPublicKey();
        string userId = CryptoService.Sha256Hex(publicPem);
        vaultContext.Index.Users[userId] = new UserEntry
        {
            Id = userId,
            Name = name,
            PublicPem = publicPem
        };

        // A grant can also narrow someone's rights (admin -> read): what he signed or wrote stays valid.
        TrustedState? before = CaptureTrustedState(vaultContext, EnumerateSubtree(vaultContext.Index, value.Path).ToList());
        if (value.Type == "file")
        {
            byte[] fileKeyForActor = GetFileKeyForActor(vaultContext, value);
            try
            {
                UpsertFileKeySlot(vaultContext.Metadata.CryptoProfile, value.KeySlots, userId, publicPem, rights, fileKeyForActor, KeySlotOrigin.Direct);
                value.KeySlots[userId].Grant = SignGrant(vaultContext, value, userId, rights);
                vaultContext.GrantsChanged();
            }
            finally
            {
                CryptographicOperations.ZeroMemory(fileKeyForActor);
            }
        }
        else
        {
            // Classify legacy slots against the ACLs as they were, then let the files below follow the
            // new ACL: the grantee gets (or loses) inherited slots, and nobody else gains one here.
            ResolveLegacySlotOrigins(vaultContext, EnumerateSubtree(vaultContext.Index, value.Path).Where(n => n.Type == "file"));
            value.Acl[userId] = rights;
            SignFolderGrant(vaultContext, value, userId);
            // Before the keys follow the grants: grants the grantee had signed stay valid.
            KeepTrustedState(vaultContext, before);
            RecomputeInheritedSlotsInSubtree(vaultContext, value.Path, addMissing: true, addOnlyUser: userId);
        }
        if (value.Type == "file")
            KeepTrustedState(vaultContext, before);

        value.ModifiedUtc = UtcNow.ToString("O");
        AddJournal(vaultContext, "grant", path, new
        {
            type = "grant",
            path = path,
            userId,
            rights
        });
        await SaveIndexAsync(vaultContext, cancellationToken);
        VaultOutput.Write("Granted " + string.Join(',', rights) + " on " + path + " to " + userId);
    }

    /// <summary>
    /// Takes away a user's grant on a path (--user: key id, unique user name, or public key file).
    /// On a folder the ACL entry is removed and the inherited slots below follow; on a file the direct
    /// grant is removed (rights the user still inherits from folders above stay). Needs no file keys:
    /// slots are only removed. Content the user could already read may have been copied; every later
    /// write uses a fresh file key, so new versions are out of reach.
    /// </summary>
    public async Task RevokeAsync(CommandLine cli, CancellationToken cancellationToken = default)
    {
        await using IAsyncDisposable access = await AcquireWriteAccessAsync(cli, cancellationToken);
        using VaultContext ctx = await LoadContextAsync(cli, cancellationToken);
        string path = VfsPath.Normalize(cli.Need("vpath"));
        VfsNode node = GetExistingNode(ctx.Index, path);
        EnsureRight(ctx, path, "admin");
        string userId = await ResolveUserReferenceAsync(ctx, cli.Need("user"), cancellationToken);
        if (IsOwner(ctx, userId))
        {
            throw new InvalidOperationException("The vault owner's access cannot be revoked.");
        }

        string? inheritedFrom = FindInheritingFolder(ctx.Index, path, userId);
        TrustedState? before = CaptureTrustedState(ctx, EnumerateSubtree(ctx.Index, path).ToList());
        if (node.Type == "dir")
        {
            if (!node.Acl.ContainsKey(userId))
            {
                throw new InvalidOperationException(inheritedFrom is null
                    ? $"User {userId} has no grant on {path}."
                    : $"User {userId} has no grant on {path}; the access is inherited from {inheritedFrom}. Revoke it there.");
            }

            ResolveLegacySlotOrigins(ctx, EnumerateSubtree(ctx.Index, path).Where(n => n.Type == "file"));
            node.Acl.Remove(userId);
            node.AclGrants?.Remove(userId);
            ctx.GrantsChanged();
            // Before the keys follow the grants: grants the revoked user had signed are signed again.
            KeepTrustedState(ctx, before);
            RecomputeInheritedSlotsInSubtree(ctx, path, addMissing: false);
        }
        else
        {
            if (!node.KeySlots.TryGetValue(userId, out KeySlot? slot))
            {
                throw new InvalidOperationException($"User {userId} has no access to {path}.");
            }

            ResolveLegacySlotOrigins(ctx, [node]);
            if (slot.Origin != KeySlotOrigin.Direct)
            {
                throw new InvalidOperationException(
                    $"User {userId} has no direct grant on {path}; the access is inherited from {inheritedFrom ?? "a parent folder"}. Revoke it there.");
            }

            List<string> inherited = InheritedFileRights(ctx, path).GetValueOrDefault(userId) ?? [];
            ctx.GrantsChanged();
            if (RequiresFileKey(inherited))
            {
                slot.Origin = KeySlotOrigin.Inherited;
                slot.Rights = inherited;
                slot.Grant = null;
                VaultOutput.Write($"Note: user {userId} keeps {string.Join(',', inherited)} on {path}, inherited from {inheritedFrom}.");
            }
            else
            {
                node.KeySlots.Remove(userId);
            }
            ConstrainVersionSlots(ctx, node);
            KeepTrustedState(ctx, before);
        }

        node.ModifiedUtc = UtcNow.ToString("O");
        AddJournal(ctx, "revoke", path, new
        {
            type = "revoke",
            path,
            userId
        });
        await SaveIndexAsync(ctx, cancellationToken);
        VaultOutput.Write("Revoked access on " + path + " from " + userId);
    }

    /// <summary>Resolves --user: an exact key id, a unique user name, or a public key file.</summary>
    private static async Task<string> ResolveUserReferenceAsync(VaultContext ctx, string reference, CancellationToken cancellationToken)
    {
        string trimmed = reference.Trim();
        if (ctx.Index.Users.ContainsKey(trimmed))
        {
            return trimmed.ToLowerInvariant();
        }

        List<UserEntry> byName = ctx.Index.Users.Values
            .Where(user => string.Equals(user.Name, trimmed, StringComparison.OrdinalIgnoreCase))
            .ToList();
        if (byName.Count == 1)
        {
            return byName[0].Id;
        }

        if (byName.Count > 1)
        {
            throw new ArgumentException($"More than one user is named '{trimmed}'. Use the key id instead.");
        }

        string keyPath = FullPath(trimmed);
        if (File.Exists(keyPath))
        {
            using VaultIdentity key = VaultIdentity.ImportPublicKey(await File.ReadAllTextAsync(keyPath, Encoding.UTF8, cancellationToken));
            return CryptoService.Sha256Hex(key.ExportPublicKey());
        }

        if (trimmed.Length == 64 && trimmed.All(char.IsAsciiHexDigit))
        {
            return trimmed.ToLowerInvariant();
        }

        throw new ArgumentException("Unknown user: " + trimmed + " (expected a key id, a user name, or a public key file).");
    }

    /// <summary>The nearest folder above <paramref name="path"/> whose ACL names the user, if any.</summary>
    private static string? FindInheritingFolder(VaultIndex index, string path, string userId)
    {
        string current = path;
        while (current != "/")
        {
            current = VfsPath.ParentOf(current);
            if (index.Nodes.TryGetValue(current, out VfsNode? node) && node?.Type == "dir" && node.Acl.ContainsKey(userId))
            {
                return current;
            }
        }

        return null;
    }

    public async Task ProtectKeyAsync(CommandLine cli, CancellationToken cancellationToken = default)
    {
        string path = FullPath(cli.Need("key"));
        string outputPath = FullPath(cli.Need("out"));
        string? password = cli.Get("key-pass", cli.Get("pass"));
        if (string.IsNullOrWhiteSpace(password))
        {
            throw new ArgumentException("Missing --pass or --key-pass.");
        }

        using RSA rsa = CryptoService.ImportPrivatePem(await File.ReadAllTextAsync(path, Encoding.UTF8, cancellationToken));
        await CryptoService.SaveEncryptedPrivateKeyAsync(outputPath, rsa, password, cancellationToken);
        VaultOutput.Write("Protected key written: " + outputPath);
        VaultOutput.Write("Public key written: " + CryptoService.GetPublicKeySidecarPath(outputPath));
    }

    public async Task KeyGenAsync(CommandLine cli, CancellationToken cancellationToken = default)
    {
        string keyPath = FullPath(cli.Need("key"));
        string? password = cli.Get("key-pass", cli.Get("pass"));
        if (string.IsNullOrWhiteSpace(password))
        {
            throw new ArgumentException("Missing --pass or --key-pass.");
        }

        VaultCryptoProfile profile = VaultIdentity.ParseProfile(cli.Get("profile", "rsa"));
        string? bitsOption = cli.Get("bits");
        if (profile == VaultCryptoProfile.PostQuantum && bitsOption is not null)
        {
            throw new ArgumentException("--bits applies only to the RSA profile.");
        }

        if (!int.TryParse(bitsOption ?? "3072", out int bits) || bits < 2048)
        {
            throw new ArgumentException("--bits must be an integer >= 2048.");
        }

        using VaultIdentity identity = VaultIdentity.Generate(profile, bits);
        await identity.SaveAsync(keyPath, password, cancellationToken);
        VaultOutput.Write("Created encrypted key: " + keyPath);
        VaultOutput.Write("Created public key: " + CryptoService.GetPublicKeySidecarPath(keyPath));
        VaultOutput.Write("Key id: " + CryptoService.Sha256Hex(identity.ExportPublicKey()));
    }

    public async Task ExportPublicKeyAsync(CommandLine cli, CancellationToken cancellationToken = default)
    {
        string? password = cli.Get("key-pass", cli.Get("pass"));
        if (string.IsNullOrWhiteSpace(password))
        {
            throw new ArgumentException("Missing --pass or --key-pass.");
        }

        string keyPath = FullPath(cli.Need("key"));
        string outputPath = FullPath(cli.Get("out", CryptoService.GetPublicKeySidecarPath(keyPath)));
        using VaultIdentity identity = await VaultIdentity.LoadAsync(keyPath, password, cli.Flag("allow-unencrypted-key"), cancellationToken);
        string publicPem = identity.ExportPublicKey();
        Directory.CreateDirectory(Path.GetDirectoryName(outputPath) ?? throw new InvalidOperationException("Unable to determine public key output directory."));
        await File.WriteAllTextAsync(outputPath, publicPem, Encoding.UTF8, cancellationToken);
        VaultOutput.Write("Public key written: " + outputPath);
        VaultOutput.Write("Key id: " + CryptoService.Sha256Hex(publicPem));
    }

    public async Task<VaultSessionInfo> GetSessionInfoAsync(CommandLine cli, CancellationToken cancellationToken = default)
    {
        await using IAsyncDisposable access = await AcquireReadAccessAsync(cli, cancellationToken);
        using VaultContext vaultContext = await LoadContextAsync(cli, cancellationToken);
        UserEntry? value;
        string actorName = ((vaultContext.Index.Users.TryGetValue(vaultContext.ActorId, out value) && !string.IsNullOrWhiteSpace(value.Name)) ? value.Name : Path.GetFileNameWithoutExtension(GetKeyPath(cli, vaultContext.VaultPath)));
        return new VaultSessionInfo(vaultContext.VaultPath, vaultContext.ActorId, actorName, vaultContext.Metadata.OwnerId, FullPath(GetKeyPath(cli, vaultContext.VaultPath)))
        {
            PermissionsSigned = vaultContext.Metadata.PermissionsSigned
        };
    }

    public async Task<VaultOverview> GetOverviewAsync(CommandLine cli, CancellationToken cancellationToken = default)
    {
        await using IAsyncDisposable access = await AcquireReadAccessAsync(cli, cancellationToken);
        using VaultContext vaultContext = await LoadContextAsync(cli, cancellationToken);
        string actorName = ResolveUserName(vaultContext.Index, vaultContext.Metadata, vaultContext.ActorId);
        int journalCount = await CountJournalEntriesAsync(vaultContext, cancellationToken);
        return new VaultOverview(vaultContext.VaultPath, vaultContext.ActorId, actorName, vaultContext.Metadata.OwnerId, FullPath(GetKeyPath(cli, vaultContext.VaultPath)), vaultContext.Metadata.Format, vaultContext.Metadata.Version, DescribeContentCompression(vaultContext.Metadata), vaultContext.Metadata.VaultId, vaultContext.Metadata.CreatedUtc, vaultContext.Index.Nodes.Count, vaultContext.Index.Users.Count, journalCount, vaultContext.Metadata.Name,
            vaultContext.Index.Trash.Count(entry => CanSeeTrash(vaultContext, entry)), GetRetention(vaultContext).TrashDays, vaultContext.Metadata.Generation, vaultContext.Metadata.MetadataMacBase64)
        {
            PermissionsSigned = vaultContext.Metadata.PermissionsSigned
        };
    }

    public async Task<string> GetPreferredStartDirectoryAsync(CommandLine cli, CancellationToken cancellationToken = default)
    {
        await using IAsyncDisposable access = await AcquireReadAccessAsync(cli, cancellationToken);
        using VaultContext ctx = await LoadContextAsync(cli, cancellationToken);
        if (ctx.Index.Nodes.ContainsKey("/root") && HasRight(ctx, "/root", "list"))
        {
            return "/root";
        }

        return (from n in EnumerateAll(ctx.Index)
                where n.Type == "dir"
                orderby n.Path.Count((char ch) => ch == '/')
                select n).ThenBy((VfsNode n) => n.Path, StringComparer.Ordinal).FirstOrDefault((VfsNode n) => HasRight(ctx, n.Path, "list"))?.Path ?? throw new UnauthorizedAccessException("No accessible directory was found for the current key.");
    }

    public async Task<VaultDirectoryView> BrowseDirectoryAsync(CommandLine cli, CancellationToken cancellationToken = default)
    {
        await using IAsyncDisposable access = await AcquireReadAccessAsync(cli, cancellationToken);
        using VaultContext ctx = await LoadContextAsync(cli, cancellationToken);
        string path = VfsPath.Normalize(cli.Get("vpath", "/"));
        EnsureDirectory(ctx.Index, path);
        EnsureRight(ctx, path, "list");
        List<VaultEntryView> entries = (from n in (from n in EnumerateChildren(ctx.Index, path)
                                                   orderby n.Type == "dir" descending
                                                   select n).ThenBy((VfsNode n) => n.Name, StringComparer.OrdinalIgnoreCase)
                                        select new VaultEntryView(n.Path, n.Name, n.Type, n.Size, n.ModifiedUtc, n.Type == "file" && HasRight(ctx, n.Path, "read"), n.Type == "file" && HasRight(ctx, n.Path, "write"), n.Type == "dir" && HasRight(ctx, n.Path, "list"), HasRight(ctx, n.Path, "admin"), HasRight(ctx, n.Path, "delete"))
                                        {
                                            CanCreate = n.Type == "dir" && HasRight(ctx, n.Path, "create"),
                                            ContentStatus = ContentStatusForView(ctx, n)
                                        }).ToList();
        return new VaultDirectoryView(path, entries, HasRight(ctx, path, "create"), HasRight(ctx, path, "admin"), HasRight(ctx, path, "delete"));
    }

    /// <summary>Totals the size and item count of a directory subtree in a single pass over the in-memory
    /// node index, loading the vault context only once (unlike repeated <see cref="BrowseDirectoryAsync"/>
    /// calls). Honors the same <c>list</c> permission model: subtrees the caller may not list are not
    /// descended into, so no size/count of hidden content is exposed.</summary>
    public async Task<VaultDirectoryStats> ComputeDirectoryStatsAsync(CommandLine cli, CancellationToken cancellationToken = default)
    {
        await using IAsyncDisposable access = await AcquireReadAccessAsync(cli, cancellationToken);
        using VaultContext ctx = await LoadContextAsync(cli, cancellationToken);
        string root = VfsPath.Normalize(cli.Get("vpath", "/"));
        EnsureDirectory(ctx.Index, root);
        EnsureRight(ctx, root, "list");

        return SumSubtree(ctx, root, cancellationToken);
    }

    /// <summary>Totals each immediate child directory's recursive size and item count in a single context
    /// load, keyed by child path. Lets the GUI fill the size column for every folder in a listing without
    /// one context load per folder. Honors the same <c>list</c> permission model as
    /// <see cref="ComputeDirectoryStatsAsync"/>; children the caller may not list are omitted.</summary>
    public async Task<IReadOnlyDictionary<string, VaultDirectoryStats>> ComputeChildDirectoryStatsAsync(CommandLine cli, CancellationToken cancellationToken = default)
    {
        await using IAsyncDisposable access = await AcquireReadAccessAsync(cli, cancellationToken);
        using VaultContext ctx = await LoadContextAsync(cli, cancellationToken);
        string root = VfsPath.Normalize(cli.Get("vpath", "/"));
        EnsureDirectory(ctx.Index, root);
        EnsureRight(ctx, root, "list");

        Dictionary<string, VaultDirectoryStats> result = new Dictionary<string, VaultDirectoryStats>(StringComparer.Ordinal);
        foreach (VfsNode child in EnumerateChildren(ctx.Index, root))
        {
            if (child.Type != "dir" || !HasRight(ctx, child.Path, "list"))
            {
                continue;
            }

            cancellationToken.ThrowIfCancellationRequested();
            result[child.Path] = SumSubtree(ctx, child.Path, cancellationToken);
        }

        return result;
    }

    /// <summary>Recursively totals the byte size of files and counts every entry under <paramref name="root"/>,
    /// descending only into directories the caller may list. Operates purely on the in-memory node index.</summary>
    private static VaultDirectoryStats SumSubtree(VaultContext ctx, string root, CancellationToken cancellationToken)
    {
        long totalSize = 0;
        long itemCount = 0;
        Stack<string> pending = new Stack<string>();
        pending.Push(root);
        while (pending.Count > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            string directory = pending.Pop();
            foreach (VfsNode child in EnumerateChildren(ctx.Index, directory))
            {
                itemCount++;
                if (child.Type == "dir")
                {
                    if (HasRight(ctx, child.Path, "list"))
                    {
                        pending.Push(child.Path);
                    }
                }
                else
                {
                    totalSize += child.Size;
                }
            }
        }

        return new VaultDirectoryStats(totalSize, itemCount);
    }

    public async Task<VaultNodeDetails> GetNodeDetailsAsync(CommandLine cli, CancellationToken cancellationToken = default)
    {
        await using IAsyncDisposable access = await AcquireReadAccessAsync(cli, cancellationToken);
        using VaultContext vaultContext = await LoadContextAsync(cli, cancellationToken);
        string path = VfsPath.Normalize(cli.Need("vpath"));
        if (!vaultContext.Index.Nodes.TryGetValue(path, out VfsNode? value))
        {
            throw new InvalidOperationException("Virtual path not found: " + path);
        }

        List<VaultPermissionView> directPermissions = BuildDirectPermissionViews(vaultContext, value);
        List<VaultPermissionView> inheritedPermissions = BuildInheritedPermissionViews(vaultContext, path);
        return WithSignatures(vaultContext, value, new VaultNodeDetails(value.Path, value.Name, value.Type, value.ParentPath, value.Size, value.CreatedUtc, value.ModifiedUtc, directPermissions, inheritedPermissions, (value.Type == "file") ? HasRight(vaultContext, path, "read") : HasRight(vaultContext, path, "list"), (value.Type == "file") ? HasRight(vaultContext, path, "write") : HasRight(vaultContext, path, "create"), value.Type == "dir" && HasRight(vaultContext, path, "list"), HasRight(vaultContext, path, "admin"), HasRight(vaultContext, path, "delete")));
    }

    public async Task<List<VaultUserView>> GetUsersViewAsync(CommandLine cli, CancellationToken cancellationToken = default)
    {
        await using IAsyncDisposable access = await AcquireReadAccessAsync(cli, cancellationToken);
        using VaultContext vaultContext = await LoadContextAsync(cli, cancellationToken);
        return (from u in vaultContext.Index.Users.Values.OrderBy((UserEntry u) => u.Name, StringComparer.OrdinalIgnoreCase)
                select new VaultUserView(u.Id, u.Name)).ToList();
    }

    public async Task<VaultFileContent> ReadFileContentAsync(CommandLine cli, CancellationToken cancellationToken = default)
    {
        await using IAsyncDisposable access = await AcquireReadAccessAsync(cli, cancellationToken);
        using VaultContext ctx = await LoadContextAsync(cli, cancellationToken);
        string vpath = VfsPath.Normalize(cli.Need("vpath"));
        byte[] bytes = await ReadVirtualFileAsync(ctx, vpath, cancellationToken, allowUnverified: cli.Flag("allow-unverified"));
        try
        {
            string displayText = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true).GetString(bytes);
            return new VaultFileContent(IsText: true, displayText, bytes.LongLength);
        }
        catch (DecoderFallbackException)
        {
            return new VaultFileContent(IsText: false, "Binary file preview is not available. Use Export to save the decrypted file.", bytes.LongLength);
        }
    }

    public Task VerifyAsync(CommandLine cli, CancellationToken cancellationToken = default) =>
        VerifyAsync(cli, cancellationToken, maxWorkers: null);

    public async Task VerifyAsync(CommandLine cli, CancellationToken cancellationToken, int? maxWorkers) =>
        await VerifyReportAsync(cli, cancellationToken, maxWorkers);

    /// <summary>
    /// 'verify' (or 'verify --repair'): prints the usual status lines and returns them as a structured
    /// report. Throws when an integrity check fails.
    /// </summary>
    public async Task<VaultVerificationReport> VerifyReportAsync(CommandLine cli, CancellationToken cancellationToken = default, int? maxWorkers = null)
    {
        using VaultOutput.WarningCollector warnings = VaultOutput.CollectWarnings();
        VaultVerificationReport report = cli.Flag("repair")
            ? await RepairStateManifestAsync(cli, cancellationToken)
            : await VerifyStateAsync(cli, cancellationToken, maxWorkers);
        return report with { Warnings = warnings.ToList() };
    }

    private async Task<VaultVerificationReport> VerifyStateAsync(CommandLine cli, CancellationToken cancellationToken, int? maxWorkers, bool useRollbackAnchor = true)
    {
        await using IAsyncDisposable access = await AcquireReadAccessAsync(cli, cancellationToken);
        using VaultContext ctx = await LoadContextAsync(cli, cancellationToken, useRollbackAnchor);
        return await VerifyContextAsync(ctx, cancellationToken, maxWorkers);
    }

    /// <summary>Verifies the journal, the state and the file objects of <paramref name="ctx"/>. Without
    /// <paramref name="checkContent"/> the objects are only checked for presence (a state whose objects were
    /// just authenticated and have not changed since).</summary>
    private static async Task<VaultVerificationReport> VerifyContextAsync(VaultContext ctx, CancellationToken cancellationToken, int? maxWorkers = null,
        bool checkContent = true)
    {
        // Force a full node enumeration so every segment's freshness digest is checked (the index
        // digest was already verified while loading). Point loads only check the segments they touch.
        // Enumerate explicitly: Nodes.Count is served from the maintained counter and would not load.
        IEnumerable<VfsNode> nodes = EnumerateAll(ctx.Index);

        byte[] journalKey = CryptoService.DeriveSubKey(ctx.VaultKey, VaultJournalStore.GetJournalKeyInfo(ctx.Metadata.VaultId));
        List<JournalEntry> entries;
        try
        {
            entries = await VaultJournalStore.ReadAllAsync(ctx.VaultPath, GetJournalLocation(ctx.Metadata), journalKey, ctx.Metadata.VaultId, strict: true, cancellationToken);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(journalKey);
        }

        // Layout 2 reads exactly the committed bytes, which must hold exactly the anchored entries.
        if (ctx.Metadata.IsShadowLayout && ctx.Metadata.JournalCount is long anchored && entries.Count != anchored)
        {
            throw new InvalidDataException($"Vault journal holds {entries.Count} committed entries but the anchor records {anchored} (truncated or tampered).");
        }

        int verified = VerifyJournalIntegrity(entries, ctx.Index, ctx.Metadata);
        VaultOutput.Write("Checking referenced file objects...");
        int nodeCount = 0;
        int authenticated = 0;
        int skipped = 0;
        var nodesById = new Dictionary<string, VfsNode>(StringComparer.Ordinal);
        var signatures = new SignatureFindings();
        foreach (VfsNode node in nodes)
        {
            cancellationToken.ThrowIfCancellationRequested();
            nodeCount++;
            nodesById[node.Id] = node;
            CheckSignatures(ctx, node, signatures);
            if (node.Type != "file")
            {
                continue;
            }

            if (await VerifyReferencedFileAsync(ctx, node, cancellationToken, maxWorkers, checkContent))
            {
                authenticated++;
            }
            else
            {
                skipped++;
            }
        }

        (int versions, int versionsAuthenticated, int trashItems) = await VerifyRecordsAsync(ctx, nodesById, cancellationToken, maxWorkers, checkContent, signatures);

        bool manifestChecked = IsStateManifestEnabled(ctx.Metadata);
        if (manifestChecked)
        {
            VaultOutput.Write($"State integrity OK: index + {nodeCount} node(s) match the freshness manifest (generation {ctx.Metadata.Generation}).");
        }
        if (versions + trashItems > 0)
        {
            VaultOutput.Write($"History OK: {versions} earlier version(s) present, {versionsAuthenticated} authenticated; {trashItems} trash item(s) present.");
        }

        VaultOutput.Write($"Journal integrity OK: {verified} entr{(verified == 1 ? "y" : "ies")} verified.");
        VaultOutput.Write($"Content check: {authenticated} file(s) authenticated. All referenced objects are present.");
        if (skipped > 0)
        {
            VaultOutput.Write($"Content check partial: {skipped} file(s) checked for presence only (no read permission).");
        }
        ReportSignatureFindings(ctx, signatures);

        return new VaultVerificationReport
        {
            PermissionsSigned = ctx.Metadata.PermissionsSigned,
            RejectedGrants = signatures.Grants,
            RejectedContent = signatures.Contents,
            RejectedVersions = signatures.Versions,
            Outcome = VaultVerificationOutcome.Verified,
            Generation = ctx.Metadata.Generation,
            StateManifestChecked = manifestChecked,
            NodeCount = nodeCount,
            JournalEntries = verified,
            FilesAuthenticated = authenticated,
            FilesPresenceOnly = skipped,
            VersionsChecked = versions,
            VersionsAuthenticated = versionsAuthenticated,
            TrashItems = trashItems
        };
    }

    /// <summary>
    /// Checks the history and trash records (their manifest digests are verified as they load): each
    /// history belongs to an existing file, catalog and trash records agree, every object they name exists,
    /// and versions the actor may read are decrypted and authenticated.
    /// </summary>
    private static async Task<(int Versions, int Authenticated, int TrashItems)> VerifyRecordsAsync(VaultContext ctx,
        IReadOnlyDictionary<string, VfsNode> nodesById, CancellationToken cancellationToken, int? maxWorkers, bool checkContent = true,
        SignatureFindings? signatures = null)
    {
        int versions = 0, authenticated = 0;
        foreach (FileHistory history in ctx.Index.History.All())
        {
            if (!nodesById.TryGetValue(history.NodeId, out VfsNode? node) || node.Type != "file")
                throw new InvalidDataException("A file history refers to a file that does not exist.");
            foreach (FileVersion version in history.Versions)
            {
                cancellationToken.ThrowIfCancellationRequested();
                versions++;
                if (await VerifyVersionAsync(ctx, node.Path, version, cancellationToken, maxWorkers, checkContent))
                    authenticated++;
                if (signatures is not null && ctx.Metadata.PermissionsSigned && !IsTrusted(GetVersionStatus(ctx, node, version)))
                    signatures.AddVersion(ctx, node);
            }
        }

        var catalog = ctx.Index.Trash.Select(entry => entry.Id).ToHashSet(StringComparer.Ordinal);
        var records = ctx.Index.TrashItems.Keys.ToHashSet(StringComparer.Ordinal);
        if (!catalog.SetEquals(records))
            throw new InvalidDataException("The trash catalog and the trash records do not match.");
        foreach (string id in records)
        {
            TrashItem item = ctx.Index.TrashItems.Get(id)!;
            IEnumerable<string> objects = item.Nodes.Where(node => node.Type == "file" && !string.IsNullOrWhiteSpace(node.ObjectName))
                .Select(node => node.ObjectName!)
                .Concat(item.Histories.SelectMany(history => history.Versions.Select(version => version.ObjectName)));
            foreach (string objectName in objects)
            {
                if (!File.Exists(GetObjectFilePath(ctx.VaultPath, objectName)))
                    throw new InvalidDataException($"An object of the deleted item {item.OriginalPath} is missing.");
            }
        }
        return (versions, authenticated, records.Count);
    }

    private static async Task<bool> VerifyVersionAsync(VaultContext ctx, string path, FileVersion version, CancellationToken cancellationToken, int? maxWorkers,
        bool checkContent = true)
    {
        string objectPath = GetObjectFilePath(ctx.VaultPath, version.ObjectName);
        if (!File.Exists(objectPath))
            throw new InvalidDataException(HasRight(ctx, path, "read")
                ? $"An object of an earlier version of {path} is missing."
                : "An object of an earlier version of a file without read permission is missing.");
        if (!checkContent || !version.KeySlots.TryGetValue(ctx.ActorId, out KeySlot? slot) || !HasRight(ctx, path, "read"))
        {
            if (checkContent)
                await EnsureFingerprintAsync(ctx, objectPath, version.ObjectSha256, "an earlier version of a file", cancellationToken);
            return false;
        }
        byte[] fileKey = ctx.Identity.UnwrapFileKey(slot);
        try
        {
            await VaultObjectStorageService.VerifyObjectAsync(objectPath, version.ObjectBindingId, fileKey, version.Size, cancellationToken, maxWorkers,
                version.ObjectSha256);
        }
        catch (InvalidDataException ex)
        {
            throw new InvalidDataException($"An earlier version of {path} failed its integrity check. {ex.Message}", ex);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(fileKey);
        }
        return true;
    }

    private static async Task<bool> VerifyReferencedFileAsync(VaultContext ctx, VfsNode node, CancellationToken cancellationToken, int? maxWorkers,
        bool checkContent = true)
    {
        bool canRead = HasRight(ctx, node.Path, "read");
        string? objectName = node.ObjectName;
        if (string.IsNullOrWhiteSpace(objectName) || !File.Exists(GetObjectFilePath(ctx.VaultPath, objectName)))
        {
            throw new InvalidDataException(canRead
                ? $"Referenced file object is missing or inaccessible for {node.Path}."
                : "A referenced file object without read permission is missing or inaccessible.");
        }

        if (!canRead || !checkContent)
        {
            // Without the file key the object can still be compared with the fingerprint its writer signed.
            if (checkContent)
                await EnsureFingerprintAsync(ctx, GetObjectFilePath(ctx.VaultPath, objectName), node.ObjectSha256, "a file without read permission", cancellationToken);
            return false;
        }

        try
        {
            byte[] fileKey = GetFileKeyForActor(ctx, node);
            try
            {
                if (!string.IsNullOrWhiteSpace(node.ObjectBindingId) && !VaultObjectStorageService.IsLegacyObjectName(objectName))
                {
                    await VaultObjectStorageService.VerifyObjectAsync(
                        GetObjectFilePath(ctx.VaultPath, objectName), node.ObjectBindingId, fileKey, node.Size, cancellationToken, maxWorkers,
                        node.ObjectSha256);
                }
                else
                {
                    EncryptedPacket packet = await LoadLegacyObjectAsync(ctx.VaultPath, objectName, cancellationToken, node.ObjectSha256);
                    byte[] content = VaultCompressionService.ReadDecryptedFilePacket(fileKey, node.Path, packet);
                    long size = content.LongLength;
                    CryptographicOperations.ZeroMemory(content);
                    if (size != node.Size)
                    {
                        throw new InvalidDataException("Decoded object size does not match the file metadata.");
                    }
                }
            }
            finally
            {
                CryptographicOperations.ZeroMemory(fileKey);
            }
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException
            or CryptographicException or JsonException or FormatException or ArgumentException)
        {
            throw new InvalidDataException($"File content integrity check failed for {node.Path}. {ex.Message}", ex);
        }

        return true;
    }

    /// <summary>
    /// Recomputes the freshness manifest from the current on-disk index and segments and re-stamps the
    /// metadata. Intended for recovery after a crash interrupted a write. Requires the vault password
    /// (the metadata MAC is verified first). It re-blesses whatever is currently on disk, so it must
    /// not be used when tampering is suspected. The anti-rollback anchor is checked first: on a vault
    /// rolled back to an older copy, the objects of the newer state look orphaned, and deleting them
    /// would destroy the only way back to that state.
    /// </summary>
    private async Task<VaultVerificationReport> RepairStateManifestAsync(CommandLine cli, CancellationToken cancellationToken)
    {
        string vaultPath = FullPath(cli.Need("path"));
        string vaultPassword = cli.Need("pass");
        string keyPath = FullPath(GetKeyPath(cli, vaultPath));
        await using IAsyncDisposable access = await AcquireVaultWriteAsync(vaultPath, cancellationToken);

        VaultMetadata metadata = await LoadMetadataAsync(vaultPath, cancellationToken);
        byte[] vaultKey = CryptoService.DeriveKey(vaultPassword, metadata.Kdf);
        try
        {
            VerifyMetadataMac(metadata, vaultKey);
            VaultAnchorStore.VerifyNoRollback(keyPath, vaultKey, metadata);
            if (metadata.IsShadowLayout)
            {
                return await RepairShadowLayoutAsync(vaultPath, metadata, vaultKey, cancellationToken);
            }

            string indexPath = Path.Combine(vaultPath, metadata.IndexFile);
            EncryptedPacket indexPacket = await ReadJsonFileAsync<EncryptedPacket>(indexPath, cancellationToken) ?? throw new InvalidDataException("Invalid encrypted index packet.");
            // Decrypt to ensure we never bless an undecryptable/garbage file.
            CryptographicOperations.ZeroMemory(CryptoService.DecryptPacket(vaultKey, indexPacket, Encoding.UTF8.GetBytes("TheVault.Index:" + metadata.VaultId)));

            Dictionary<string, string> digests = new(StringComparer.Ordinal) { ["index"] = CryptoService.PacketDigest(indexPacket) };
            int segmentCount = 0;
            byte[] segmentKey = CryptoService.DeriveSubKey(vaultKey, "TheVault.SegmentKey:v1:" + metadata.VaultId);
            try
            {
                string segmentsDirectory = Path.Combine(vaultPath, "segments");
                if (Directory.Exists(segmentsDirectory))
                {
                    foreach (string file in Directory.EnumerateFiles(segmentsDirectory, "*.seg"))
                    {
                        string hash = Path.GetFileNameWithoutExtension(file);
                        EncryptedPacket packet = JsonSerializer.Deserialize<EncryptedPacket>(await File.ReadAllTextAsync(file, Encoding.UTF8, cancellationToken), JsonOptions.Compact)
                            ?? throw new InvalidDataException("Invalid node segment packet: " + file);
                        CryptographicOperations.ZeroMemory(CryptoService.DecryptPacket(segmentKey, packet, Encoding.UTF8.GetBytes("TheVault.Segment:" + metadata.VaultId + ":" + hash)));
                        digests[hash] = CryptoService.PacketDigest(packet);
                        segmentCount++;
                    }
                }
            }
            finally
            {
                CryptographicOperations.ZeroMemory(segmentKey);
            }

            metadata.StateDigests = digests;
            metadata.Generation++;
            await SaveMetadataAsync(vaultPath, metadata, vaultKey, cancellationToken);
            await VaultAnchorStore.RecordAsync(keyPath, vaultKey, metadata);
            VaultOutput.Write("WARNING: --repair re-blesses the current on-disk state; only use it after a crash, not when tampering is suspected.");
            VaultOutput.Write($"Repaired freshness manifest: index + {segmentCount} segment(s), generation {metadata.Generation}.");
            return new VaultVerificationReport
            {
                Outcome = VaultVerificationOutcome.ManifestRebuilt,
                Generation = metadata.Generation,
                SegmentCount = segmentCount
            };
        }
        finally
        {
            CryptographicOperations.ZeroMemory(vaultKey);
        }
    }

    /// <summary>
    /// 'verify --repair' for layout 2. A crash cannot leave a layout-2 vault inconsistent, so nothing is
    /// re-blessed: the committed state is loaded and every segment is checked against the manifest (a
    /// mismatch stays an error). Then files nothing refers to are deleted: superseded or never-committed
    /// state files, temp files and file objects that no node references.
    /// </summary>
    private static async Task<VaultVerificationReport> RepairShadowLayoutAsync(string vaultPath, VaultMetadata metadata, byte[] vaultKey, CancellationToken cancellationToken)
    {
        VaultIndex index = await LoadIndexAsync(vaultPath, metadata, vaultKey, cancellationToken);
        List<VfsNode> nodes = index.Nodes.All().ToList();
        int stateFiles = CollectStateGarbage(vaultPath, metadata);
        int objects = 0;
        if (metadata.NodeCount is long recorded && recorded != nodes.Count)
        {
            VaultOutput.Warn($"{nodes.Count} node(s) loaded but the metadata records {recorded}; orphaned file objects were left in place.");
        }
        else
        {
            HashSet<string> referenced = ReferencedObjects(nodes, index);
            string objectsDirectory = Path.Combine(vaultPath, "objects");
            if (Directory.Exists(objectsDirectory))
            {
                foreach (string file in Directory.EnumerateFiles(objectsDirectory))
                {
                    string name = Path.GetFileName(file);
                    if (IsTempFileName(name) || (VaultObjectStorageService.IsObjectFileName(name) && !referenced.Contains(name)))
                    {
                        objects += TryDeleteUnreferencedFile(file);
                    }
                }
            }
        }

        VaultOutput.Write($"State verified against the manifest (generation {metadata.Generation}); nothing had to be re-blessed.");
        VaultOutput.Write($"Removed {stateFiles} unreferenced state file(s) and {objects} orphaned file object(s).");
        return new VaultVerificationReport
        {
            Outcome = VaultVerificationOutcome.Cleaned,
            Generation = metadata.Generation,
            StateManifestChecked = true,
            NodeCount = nodes.Count,
            RemovedStateFiles = stateFiles,
            RemovedObjects = objects
        };
    }

    /// <summary>Every object a node, a file history or a trash item refers to.</summary>
    private static HashSet<string> ReferencedObjects(IEnumerable<VfsNode> nodes, VaultIndex index)
    {
        var referenced = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        void AddNode(VfsNode node)
        {
            if (node.Type == "file" && !string.IsNullOrWhiteSpace(node.ObjectName))
                referenced.Add(node.ObjectName);
        }
        void AddHistory(FileHistory history)
        {
            foreach (FileVersion version in history.Versions)
                referenced.Add(version.ObjectName);
        }
        foreach (VfsNode node in nodes)
            AddNode(node);
        foreach (FileHistory history in index.History.All())
            AddHistory(history);
        foreach (TrashItem item in index.TrashItems.All())
        {
            item.Nodes.ForEach(AddNode);
            item.Histories.ForEach(AddHistory);
        }
        return referenced;
    }

    private async Task<int> CountJournalEntriesAsync(VaultContext ctx, CancellationToken cancellationToken)
    {
        return await CountJournalEntriesAsync(ctx.VaultPath, ctx.VaultKey, ctx.Metadata, cancellationToken);
    }

    private async Task<VaultContext> LoadContextAsync(CommandLine cli, CancellationToken cancellationToken, bool useRollbackAnchor = true)
    {
        string vaultPath = FullPath(cli.Need("path"));
        string vaultPassword = cli.Need("pass");
        string keyPath = FullPath(GetKeyPath(cli, vaultPath));
        string password = cli.Get("key-pass", vaultPassword) ?? vaultPassword;
        VaultMetadata metadata = await LoadMetadataAsync(vaultPath, cancellationToken);
        byte[] vaultKey = _credentials?.TryGetVaultKey(vaultPath, vaultPassword, metadata.Kdf) ?? CryptoService.DeriveKey(vaultPassword, metadata.Kdf);
        VaultIdentity? identity = null;
        Action? releaseIdentity = null;
        try
        {
            try
            {
                VerifyMetadataMac(metadata, vaultKey);
            }
            catch
            {
                _credentials?.EvictVaultKey();
                throw;
            }

            _credentials?.StoreVaultKey(vaultPath, vaultPassword, metadata.Kdf, vaultKey);
            if (useRollbackAnchor)
                VaultAnchorStore.VerifyNoRollback(keyPath, vaultKey, metadata);
            VaultIndex index = await LoadIndexAsync(vaultPath, metadata, vaultKey, cancellationToken);
            bool allowRawPem = cli.Flag("allow-unencrypted-key");
            if (_credentials is not null)
            {
                (identity, releaseIdentity) = await _credentials.GetIdentityAsync(keyPath, password, allowRawPem, cancellationToken);
            }
            else
            {
                identity = await VaultIdentity.LoadAsync(keyPath, password, allowRawPem, cancellationToken);
            }

            VaultContext opened = OpenContext(vaultPath, keyPath, metadata, index, identity, vaultKey, releaseIdentity, useRollbackAnchor);
            if (useRollbackAnchor)
                await VaultAnchorStore.RecordAsync(keyPath, vaultKey, metadata);
            return opened;
        }
        catch
        {
            if (releaseIdentity is not null)
            {
                releaseIdentity();
            }
            else
            {
                identity?.Dispose();
            }

            CryptographicOperations.ZeroMemory(vaultKey);
            throw;
        }
    }

    /// <summary>Reads and format-checks <c>vault.json</c>. Callers must hold the vault lock (acquired via
    /// <see cref="AcquireVaultReadAsync"/>/<see cref="AcquireVaultWriteAsync"/>, which also completes any
    /// pending rotation rollback first).</summary>
    private static async Task<VaultMetadata> LoadMetadataAsync(string vaultPath, CancellationToken cancellationToken)
    {
        string path = Path.Combine(vaultPath, "vault.json");
        if (!File.Exists(path))
        {
            throw new FileNotFoundException("vault.json not found. Run init first.", path);
        }

        VaultMetadata metadata = await ReadJsonFileAsync<VaultMetadata>(path, cancellationToken) ?? throw new InvalidDataException("Invalid vault metadata.");
        ValidateMetadataFormat(metadata);
        return metadata;
    }

    internal static async Task SaveMetadataAsync(string vaultPath, VaultMetadata metadata, byte[] vaultKey, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(vaultPath);
        StampMetadataMac(metadata, vaultKey);
        await WriteJsonFileAsync(Path.Combine(vaultPath, "vault.json"), metadata, cancellationToken);
    }

    private static async Task<VaultIndex> LoadIndexAsync(string vaultPath, VaultMetadata metadata, byte[] vaultKey, CancellationToken cancellationToken)
    {
        string path = Path.Combine(vaultPath, metadata.IndexFile);
        if (!File.Exists(path))
        {
            if (metadata.IsShadowLayout)
            {
                throw new InvalidDataException(VaultNodeStore.ShadowStateDamaged($"Encrypted index '{metadata.IndexFile}' named by the state manifest is missing"));
            }

            throw new FileNotFoundException("Encrypted index not found.", path);
        }

        EncryptedPacket packet = await ReadJsonFileAsync<EncryptedPacket>(path, cancellationToken) ?? throw new InvalidDataException("Invalid encrypted index packet.");
        VerifyIndexDigest(metadata, packet);
        byte[] plaintext = CryptoService.DecryptPacket(vaultKey, packet, IndexAad(metadata.VaultId));
        VaultIndex index;
        try
        {
            index = JsonSerializer.Deserialize<VaultIndex>(plaintext, JsonOptions.Pretty) ?? throw new InvalidDataException("Invalid decrypted index JSON.");
            index.PersistedHash = SHA256.HashData(plaintext.AsSpan(0, SizePadding.JsonLength(plaintext)));
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plaintext);
        }

        index.Nodes = CreateNodeStore(vaultPath, vaultKey, metadata);
        AttachRecordStores(index, vaultPath, vaultKey, metadata);
        index.Users = new Dictionary<string, UserEntry>(index.Users, StringComparer.OrdinalIgnoreCase);
        ValidateUserTable(index);
        return index;
    }

    private static byte[] IndexAad(string vaultId)
    {
        return Encoding.UTF8.GetBytes("TheVault.Index:" + vaultId);
    }

    /// <summary>
    /// Test seam: called with the name of each completed commit step ("index", "segments", "journal",
    /// "metadata", "gc"). Throwing from it simulates a crash right after that step. Flows with the
    /// async call, so parallel tests do not see each other's hooks.
    /// </summary>
    internal static readonly AsyncLocal<Action<string>?> CommitStepHook = new();

    private static void CommitStep(string step)
    {
        CommitStepHook.Value?.Invoke(step);
    }

    /// <summary>
    /// Commits one mutation with shadow paging. The journal chain is checked and this operation's entries
    /// are signed first; then the encrypted index and the changed node segments are written as NEW files,
    /// the journal entries are appended, and finally the metadata - naming the new files, the journal's
    /// committed length and the chain anchor - is written. That metadata write is the single commit point:
    /// a crash before it leaves the previous state fully valid (no repair needed), a crash after it the new
    /// one.
    /// <para>Clean-up lags one generation behind: the files of the state before this commit, and the
    /// objects this commit stops referencing, are kept until the NEXT commit. Should the new metadata not
    /// reach the disk (a power cut on a medium without a file-system journal, a sync service that delivers
    /// the files out of order), the previous metadata still finds every file it names.</para>
    /// </summary>
    private static async Task SaveIndexAsync(VaultContext ctx, CancellationToken cancellationToken)
    {
        ctx.StateCommitted = false;
        cancellationToken.ThrowIfCancellationRequested();
        // The files of the state being replaced: kept by this commit's clean-up.
        HashSet<string> previousFiles = CommittedStateFiles(ctx.VaultPath, ctx.Metadata);
        // Expired trash leaves with this commit (catalog, records, journal entry); its objects later.
        PurgeExpiredTrash(ctx);
        // A journal that cannot be extended (tampered/truncated) must stop the operation before any state
        // file is written.
        PreparedJournal? journal = await PrepareJournalAsync(ctx, cancellationToken);
        bool migrating = !ctx.Metadata.IsShadowLayout;
        // From here on the commit runs to completion even if the session locks.
        await WriteStateAsync(ctx.VaultPath, ctx.Metadata, ctx.Index, ctx.VaultKey, CancellationToken.None);
        if (migrating)
        {
            await MoveJournalToShadowLayoutAsync(ctx, journal, CancellationToken.None);
        }
        else
        {
            await AppendPreparedJournalAsync(ctx, journal, CancellationToken.None);
        }

        CommitStep("journal");
        // Objects the previous commit stopped referencing are deleted after this commit; this commit's own
        // ones are recorded for the next.
        List<string> dueObjects = ctx.Metadata.PendingObjectDeletes ?? [];
        ctx.Metadata.PendingObjectDeletes = ctx.ObjectsToDeleteAfterCommit.Where(name => !string.IsNullOrWhiteSpace(name)).Order(StringComparer.Ordinal).ToList();
        ctx.Metadata.LastCommitUtc = UtcNow.ToString("O");
        await SaveMetadataAsync(ctx.VaultPath, ctx.Metadata, ctx.VaultKey, CancellationToken.None);
        ctx.StateCommitted = true;
        ctx.ObjectsToDeleteAfterCommit.Clear();
        CommitStep("metadata");
        CollectCommittedStateGarbage(ctx.VaultPath, ctx.Metadata, previousFiles);
        DeleteUnreferencedObjects(ctx.VaultPath, ctx.Index, dueObjects);
        CommitStep("gc");
        // Advance the portable anti-rollback anchor next to the key to this freshly committed generation.
        if (ctx.UseRollbackAnchor)
            await VaultAnchorStore.RecordAsync(ctx.KeyPath, ctx.VaultKey, ctx.Metadata);
        WarnIfNearNonceBound(ctx.Metadata);
    }

    private static void CollectCommittedStateGarbage(string vaultPath, VaultMetadata metadata, IReadOnlySet<string>? retain)
    {
        try { CollectStateGarbage(vaultPath, metadata, retain); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            VaultOutput.Warn("The vault was saved, but old state could not be cleaned up: " + ex.Message);
        }
    }

    /// <summary>
    /// The state files <paramref name="metadata"/> names, as paths relative to the vault folder ('/'
    /// separated): index, node segments, history and trash records, and the journal. Layout 1 overwrites its
    /// segments in place, so all of its (unversioned) segment files count.
    /// </summary>
    internal static HashSet<string> CommittedStateFiles(string vaultPath, VaultMetadata metadata)
    {
        var files = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            metadata.IndexFile,
            metadata.JournalFile ?? VaultJournalStore.DefaultJournalFile
        };
        if (metadata.IsShadowLayout)
        {
            foreach ((string key, string digest) in metadata.StateDigests)
            {
                if (key != VaultNodeStore.IndexManifestKey && !key.Contains(':'))
                    files.Add("segments/" + VaultNodeStore.ShadowSegmentFileName(key, digest));
            }
            foreach (string name in VaultRecordStore<object>.LiveFileNames(metadata.StateDigests, VaultMetadata.HistoryManifestPrefix))
                files.Add(HistoryFolder + "/" + name);
            foreach (string name in VaultRecordStore<object>.LiveFileNames(metadata.StateDigests, VaultMetadata.TrashManifestPrefix))
                files.Add(TrashFolder + "/" + name);
        }
        else
        {
            string segments = Path.Combine(vaultPath, "segments");
            if (Directory.Exists(segments))
            {
                foreach (string file in Directory.EnumerateFiles(segments, "*.seg"))
                {
                    // "<hash>.seg"; "<hash>-<tag>.seg" is left over from an interrupted migration.
                    if (!Path.GetFileName(file).Contains('-'))
                        files.Add("segments/" + Path.GetFileName(file));
                }
            }
        }

        return files;
    }

    /// <summary>
    /// Writes the encrypted index (when it changed) and the changed node segments as NEW files and updates
    /// the in-memory metadata: index file name, freshness manifest, node count and generation. Nothing on
    /// disk refers to the new files until the caller saves the metadata. A vault in an older layout moves to
    /// the current one here: every segment is rewritten under keyed names (and, coming from layout 1, the
    /// journal's committed length is fixed).
    /// </summary>
    private static async Task WriteStateAsync(string vaultPath, VaultMetadata metadata, VaultIndex index, byte[] vaultKey, CancellationToken cancellationToken)
    {
        if (!metadata.IsShadowLayout || !metadata.HasKeyedSegmentNames)
        {
            index.Nodes.PrepareRewrite(DeriveSegmentNameKey(vaultKey, metadata.VaultId));
            // Once per vault: every listing is written again, so this save takes longer than usual and the old
            // files stay beside the new ones until the next save.
            VaultOutput.Write($"Updating the vault to the current format: its {index.Nodes.LoadedSegmentCount} folder listing(s) are written once under new names. The old files are removed with the next save.");
            if (!metadata.IsShadowLayout)
            {
                index.PersistedHash = null;
                metadata.JournalFile ??= VaultJournalStore.DefaultJournalFile;
                metadata.JournalLength ??= await VaultJournalStore.GetCompleteLengthAsync(vaultPath, metadata.JournalFile, cancellationToken);
            }

            SetCurrentLayout(metadata);
        }

        byte[] plaintext = JsonSerializer.SerializeToUtf8Bytes(index, JsonOptions.Pretty);
        string indexDigest;
        try
        {
            byte[] plaintextHash = SHA256.HashData(plaintext);
            if (index.PersistedHash is not null
                && CryptographicOperations.FixedTimeEquals(index.PersistedHash, plaintextHash)
                && metadata.StateDigests.TryGetValue(VaultNodeStore.IndexManifestKey, out string? unchanged))
            {
                indexDigest = unchanged;
            }
            else
            {
                EncryptedPacket packet = CryptoService.EncryptJsonPacket(vaultKey, plaintext, IndexAad(metadata.VaultId));
                indexDigest = CryptoService.PacketDigest(packet);
                string indexFile = "index-" + VaultNodeStore.DigestFileTag(indexDigest) + ".enc";
                await WriteJsonFileAsync(Path.Combine(vaultPath, indexFile), packet, cancellationToken);
                metadata.IndexFile = indexFile;
                index.PersistedHash = plaintextHash;
            }
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plaintext);
        }

        CommitStep("index");
        await index.Nodes.SaveDirtyAsync(cancellationToken);
        await index.History.SaveAsync(cancellationToken);
        await index.TrashItems.SaveAsync(cancellationToken);
        CommitStep("segments");

        // Persist the maintained node count so summary screens never have to load every segment.
        metadata.NodeCount = index.Nodes.GetMaintainedCount();
        metadata.StateDigests = new Dictionary<string, string>(index.Nodes.SegmentDigests, StringComparer.Ordinal)
        {
            [VaultNodeStore.IndexManifestKey] = indexDigest
        };
        foreach ((string key, string digest) in index.History.ManifestEntries.Concat(index.TrashItems.ManifestEntries))
        {
            metadata.StateDigests[key] = digest;
        }
        metadata.Generation++;
    }

    /// <summary>
    /// Deletes the state files the committed metadata no longer names - superseded index, segment and
    /// journal files and the leftovers of interrupted writes - plus temp files of interrupted atomic
    /// writes. Files in <paramref name="retain"/> (those of the previous commit, see
    /// <see cref="CommittedStateFiles"/>) are kept. Runs under the write lock after the commit, so no reader
    /// can still need them. Best effort: a file that cannot be deleted now is retried by the next commit.
    /// Layout 2 only.
    /// </summary>
    private static int CollectStateGarbage(string vaultPath, VaultMetadata metadata, IReadOnlySet<string>? retain = null)
    {
        if (!metadata.IsShadowLayout)
        {
            return 0;
        }

        int removed = 0;
        HashSet<string> liveSegments = metadata.StateDigests
            .Where(entry => entry.Key != VaultNodeStore.IndexManifestKey)
            .Select(entry => VaultNodeStore.ShadowSegmentFileName(entry.Key, entry.Value))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        string segmentsDirectory = Path.Combine(vaultPath, "segments");
        if (Directory.Exists(segmentsDirectory))
        {
            foreach (string file in Directory.EnumerateFiles(segmentsDirectory))
            {
                string name = Path.GetFileName(file);
                if (IsTempFileName(name) || (name.EndsWith(".seg", StringComparison.OrdinalIgnoreCase) && !liveSegments.Contains(name)
                    && retain?.Contains("segments/" + name) != true))
                {
                    removed += TryDeleteUnreferencedFile(file);
                }
            }
        }

        foreach (string file in Directory.EnumerateFiles(vaultPath))
        {
            string name = Path.GetFileName(file);
            bool isIndexFile = name.StartsWith("index", StringComparison.OrdinalIgnoreCase);
            bool staleIndex = isIndexFile && name.EndsWith(".enc", StringComparison.OrdinalIgnoreCase)
                && !string.Equals(name, metadata.IndexFile, StringComparison.OrdinalIgnoreCase)
                && retain?.Contains(name) != true;
            bool staleTemp = IsTempFileName(name) && (isIndexFile || name.StartsWith("vault.json", StringComparison.OrdinalIgnoreCase));
            if (staleIndex || staleTemp)
            {
                removed += TryDeleteUnreferencedFile(file);
            }
        }

        foreach ((string folder, string prefix) in new[] { (HistoryFolder, VaultMetadata.HistoryManifestPrefix), (TrashFolder, VaultMetadata.TrashManifestPrefix) })
        {
            string directory = Path.Combine(vaultPath, folder);
            if (!Directory.Exists(directory))
            {
                continue;
            }
            HashSet<string> live = VaultRecordStore<object>.LiveFileNames(metadata.StateDigests, prefix);
            foreach (string file in Directory.EnumerateFiles(directory))
            {
                string name = Path.GetFileName(file);
                if (IsTempFileName(name) || (name.EndsWith(".rec", StringComparison.OrdinalIgnoreCase) && !live.Contains(name)
                    && retain?.Contains(folder + "/" + name) != true))
                {
                    removed += TryDeleteUnreferencedFile(file);
                }
            }
        }

        string journalDirectory = Path.Combine(vaultPath, "journal");
        if (Directory.Exists(journalDirectory))
        {
            string liveJournal = Path.GetFileName(VaultJournalStore.GetLogPath(vaultPath, metadata.JournalFile ?? VaultJournalStore.DefaultJournalFile));
            foreach (string file in Directory.EnumerateFiles(journalDirectory))
            {
                string name = Path.GetFileName(file);
                bool staleJournal = name.StartsWith("journal", StringComparison.OrdinalIgnoreCase)
                    && name.EndsWith(".log", StringComparison.OrdinalIgnoreCase)
                    && !string.Equals(name, liveJournal, StringComparison.OrdinalIgnoreCase)
                    && retain?.Contains("journal/" + name) != true;
                if (staleJournal || IsTempFileName(name))
                {
                    removed += TryDeleteUnreferencedFile(file);
                }
            }
        }

        return removed;
    }

    private static bool IsTempFileName(string name)
    {
        return name.Contains(".tmp-", StringComparison.OrdinalIgnoreCase);
    }

    private static int TryDeleteUnreferencedFile(string path)
    {
        try
        {
            File.Delete(path);
            return 1;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return 0;
        }
    }

    /// <summary>The signed, sequenced journal batch of one commit, plus the chain head it produces.</summary>
    private sealed record PreparedJournal(bool Chained, long Count, string? HeadHash);

    /// <summary>
    /// Signs this operation's buffered journal entries. For a chained journal the current chain head is
    /// first checked against its anchor (refusing to extend a tampered or truncated log), then each entry
    /// is sequenced, linked and signed. Nothing is written here; <see cref="AppendPreparedJournalAsync"/>
    /// appends the batch once the index and segments are persisted.
    /// </summary>
    private static async Task<PreparedJournal?> PrepareJournalAsync(VaultContext ctx, CancellationToken cancellationToken)
    {
        if (ctx.PendingJournal.Count == 0)
        {
            return null;
        }

        if (!IsChainedJournal(ctx.Metadata))
        {
            foreach (JournalEntry entry in ctx.PendingJournal)
            {
                entry.SignatureBase64 = ctx.Identity.Sign(entry.OperationJson);
            }

            return new PreparedJournal(Chained: false, 0, null);
        }

        string vaultId = ctx.Metadata.VaultId;
        (long count, string headHash) = await ReadJournalHeadAsync(ctx.VaultPath, ctx.Metadata, ctx.VaultKey, cancellationToken);
        long sequence = count;
        string prevHash = headHash;
        foreach (JournalEntry entry in ctx.PendingJournal)
        {
            entry.Sequence = sequence;
            entry.PrevHash = prevHash;
            entry.SignatureBase64 = ctx.Identity.Sign(BuildJournalSigningPayload(vaultId, entry));
            prevHash = ComputeJournalEntryHash(vaultId, entry);
            sequence++;
        }

        return new PreparedJournal(Chained: true, sequence, prevHash);
    }

    /// <summary>
    /// The head (count, hash) of a chained journal, checked against the metadata anchor. Layout 2 reads
    /// only the last committed record (O(1)); the whole chain is checked by <c>verify</c>. Layout 1 has no
    /// committed length, so the whole journal is read and validated.
    /// </summary>
    private static async Task<(long Count, string HeadHash)> ReadJournalHeadAsync(string vaultPath, VaultMetadata metadata, byte[] vaultKey, CancellationToken cancellationToken)
    {
        string vaultId = metadata.VaultId;
        VaultJournalStore.Location location = GetJournalLocation(metadata);
        byte[] journalKey = CryptoService.DeriveSubKey(vaultKey, VaultJournalStore.GetJournalKeyInfo(vaultId));
        try
        {
            if (location.CommittedLength is null)
            {
                List<JournalEntry> existing = await VaultJournalStore.ReadAllAsync(vaultPath, location, journalKey, vaultId, strict: true, cancellationToken);
                return ValidateJournalChain(existing, metadata);
            }

            long anchorCount = metadata.JournalCount ?? 0;
            string genesis = JournalGenesisHash(vaultId);
            string anchorHead = metadata.JournalHeadHash ?? genesis;
            JournalEntry? last = await VaultJournalStore.ReadLastCommittedAsync(vaultPath, location, journalKey, vaultId, cancellationToken);
            bool matches = last is null
                ? anchorCount == 0 && string.Equals(anchorHead, genesis, StringComparison.Ordinal)
                : last.Sequence == anchorCount - 1 && string.Equals(ComputeJournalEntryHash(vaultId, last), anchorHead, StringComparison.Ordinal);
            if (!matches)
            {
                throw new InvalidDataException("Vault journal does not match its metadata anchor (truncated or tampered).");
            }

            return (anchorCount, anchorHead);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(journalKey);
        }
    }

    /// <summary>
    /// Moving to layout 2: the legacy journal plus this operation's entries are written to a NEW journal
    /// file instead of appending to <c>journal.log</c>, so a crash before the commit leaves the legacy
    /// journal exactly as the legacy metadata expects it. The old file is collected after the commit.
    /// </summary>
    private static async Task MoveJournalToShadowLayoutAsync(VaultContext ctx, PreparedJournal? journal, CancellationToken cancellationToken)
    {
        VaultMetadata metadata = ctx.Metadata;
        string vaultId = metadata.VaultId;
        VaultJournalStore.Location legacy = new(metadata.JournalFile ?? VaultJournalStore.DefaultJournalFile, CommittedLength: null);
        byte[] journalKey = CryptoService.DeriveSubKey(ctx.VaultKey, VaultJournalStore.GetJournalKeyInfo(vaultId));
        try
        {
            List<JournalEntry> entries = await VaultJournalStore.ReadAllAsync(ctx.VaultPath, legacy, journalKey, vaultId, strict: true, cancellationToken);
            entries.AddRange(ctx.PendingJournal);
            (metadata.JournalFile, long length) = await VaultJournalStore.WriteNewFileAsync(ctx.VaultPath, journalKey, vaultId, entries, cancellationToken);
            metadata.JournalLength = length;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(journalKey);
        }

        if (journal is { Chained: true })
        {
            metadata.JournalCount = journal.Count;
            metadata.JournalHeadHash = journal.HeadHash;
        }

        ctx.PendingJournal.Clear();
    }

    /// <summary>Appends a batch produced by <see cref="PrepareJournalAsync"/> and advances the in-memory
    /// committed length and chain anchor. The metadata itself is persisted by the caller.</summary>
    private static async Task AppendPreparedJournalAsync(VaultContext ctx, PreparedJournal? journal, CancellationToken cancellationToken)
    {
        if (journal is null)
        {
            return;
        }

        byte[] journalKey = CryptoService.DeriveSubKey(ctx.VaultKey, VaultJournalStore.GetJournalKeyInfo(ctx.Metadata.VaultId));
        try
        {
            ctx.Metadata.JournalLength = await VaultJournalStore.AppendAsync(
                ctx.VaultPath, GetJournalLocation(ctx.Metadata), journalKey, ctx.Metadata.VaultId, ctx.PendingJournal, cancellationToken);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(journalKey);
        }

        if (journal.Chained)
        {
            ctx.Metadata.JournalCount = journal.Count;
            ctx.Metadata.JournalHeadHash = journal.HeadHash;
        }

        ctx.PendingJournal.Clear();
    }

    private static Task SaveLegacyObjectAsync(string vaultPath, string objectName, EncryptedPacket packet, CancellationToken cancellationToken)
    {
        return WriteJsonFileAsync(GetObjectFilePath(vaultPath, objectName), packet, cancellationToken);
    }

    /// <param name="expectedSha256">The fingerprint the content statement names, if any: the object file must match it.</param>
    private static async Task<EncryptedPacket> LoadLegacyObjectAsync(string vaultPath, string objectName, CancellationToken cancellationToken,
        string? expectedSha256 = null)
    {
        string path = GetObjectFilePath(vaultPath, objectName);
        if (!File.Exists(path))
        {
            throw new FileNotFoundException("Encrypted object not found.", path);
        }

        if (expectedSha256 is null)
        {
            return await ReadJsonFileAsync<EncryptedPacket>(path, cancellationToken) ?? throw new InvalidDataException("Invalid encrypted object packet.");
        }

        byte[] bytes = await File.ReadAllBytesAsync(path, cancellationToken);
        if (!string.Equals(Convert.ToHexStringLower(SHA256.HashData(bytes)), expectedSha256, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException("The file object does not match the fingerprint its content signature names: it was replaced or damaged.");
        }

        return JsonSerializer.Deserialize<EncryptedPacket>(bytes, JsonOptions.Pretty) ?? throw new InvalidDataException("Invalid encrypted object packet.");
    }

    private static async Task CreateEncryptedFileFromFileAsync(VaultContext ctx, string sourcePath, string vpath, string? journalType,
        CancellationToken cancellationToken, int? maxWorkers)
    {
        VfsPath.ValidateNewName(vpath);
        EnsureNoCaseTwin(ctx.Index, vpath);
        byte[] fileKey = CryptoService.RandomBytes(32);
        try
        {
            string objectName = NewObjectName();
            string bindingId = VaultObjectStorageService.CreateBindingId();
            string objectPath = GetObjectFilePath(ctx.VaultPath, objectName);
            (long size, string sha256) = await VaultObjectStorageService.WriteObjectFromFileAsync(sourcePath, objectPath, bindingId, vpath,
                fileKey, ctx.Metadata.ContentCompression, cancellationToken, maxWorkers: maxWorkers);

            VfsNode value = BuildModernFileNode(ctx, vpath, size, objectName, bindingId, fileKey, sha256);
            ctx.Index.Nodes[vpath] = value;
            if (!string.IsNullOrWhiteSpace(journalType))
            {
                AddJournal(ctx, journalType, vpath, new
                {
                    type = journalType,
                    path = vpath,
                    objectName,
                    size = value.Size
                });
            }
        }
        finally
        {
            // The plaintext file key is now stored only in wrapped key slots; wipe
            // the in-memory copy.
            CryptographicOperations.ZeroMemory(fileKey);
        }
    }

    private static async Task CreateEncryptedFileFromBytesAsync(VaultContext ctx, string vpath, byte[] data, string? journalType,
        CancellationToken cancellationToken, int? maxWorkers)
    {
        VfsPath.ValidateNewName(vpath);
        EnsureNoCaseTwin(ctx.Index, vpath);
        byte[] fileKey = CryptoService.RandomBytes(32);
        try
        {
            string objectName = NewObjectName();
            string bindingId = VaultObjectStorageService.CreateBindingId();
            string sha256 = await VaultObjectStorageService.WriteObjectFromBytesAsync(data, GetObjectFilePath(ctx.VaultPath, objectName), bindingId,
                vpath, fileKey, ctx.Metadata.ContentCompression, cancellationToken, maxWorkers: maxWorkers);

            VfsNode value = BuildModernFileNode(ctx, vpath, data.LongLength, objectName, bindingId, fileKey, sha256);
            ctx.Index.Nodes[vpath] = value;
            if (!string.IsNullOrWhiteSpace(journalType))
            {
                AddJournal(ctx, journalType, vpath, new
                {
                    type = journalType,
                    path = vpath,
                    objectName,
                    size = data.LongLength
                });
            }
        }
        finally
        {
            CryptographicOperations.ZeroMemory(fileKey);
        }
    }

    private static async Task WriteFileFromSourceAsync(VaultContext vaultContext, string path, string sourcePath,
        CancellationToken cancellationToken, OperationProgressTracker tracker, ISet<string> orphanCandidates, int? maxWorkers)
    {
        bool created = await WriteFileFromSourceCoreAsync(vaultContext, path, sourcePath, cancellationToken, orphanCandidates, maxWorkers);
        tracker?.Advance("Encrypting and storing file", path);
        await SaveIndexAsync(vaultContext, cancellationToken);
        tracker?.Advance("Saving index", vaultContext.VaultPath);
        VaultOutput.Write((created ? "Created file: " : "Written: ") + path);
    }

    /// <summary>
    /// Creates or overwrites <paramref name="path"/> from a file, in memory only (the caller commits). The
    /// replaced object is added to <paramref name="orphanCandidates"/>, to be deleted after the commit.
    /// Returns whether the file was created.
    /// </summary>
    private static async Task<bool> WriteFileFromSourceCoreAsync(VaultContext vaultContext, string path, string sourcePath,
        CancellationToken cancellationToken, ISet<string> orphanCandidates, int? maxWorkers)
    {
        if (!File.Exists(sourcePath))
        {
            throw new FileNotFoundException("Source file not found.", sourcePath);
        }

        if (!vaultContext.Index.Nodes.TryGetValue(path, out VfsNode? value))
        {
            string parentPath = VfsPath.ParentOf(path);
            EnsureDirectory(vaultContext.Index, parentPath);
            EnsureRight(vaultContext, parentPath, "create");
            await CreateEncryptedFileFromFileAsync(vaultContext, sourcePath, path, "write-create", cancellationToken, maxWorkers);
            return true;
        }

        if (value.Type != "file")
        {
            throw new InvalidOperationException("Virtual path is not a file: " + path);
        }

        EnsureRight(vaultContext, path, "write");
        // Every version gets a fresh file key, wrapped for the current slot holders only, so a revoked
        // user cannot read new content even with a wrapped key or file key saved from before.
        byte[] newFileKey = CryptoService.RandomBytes(32);
        string objectName = NewObjectName();
        string bindingId = VaultObjectStorageService.CreateBindingId();
        long size;
        string sha256;
        try
        {
            Dictionary<string, KeySlot> slots = RewrapSlotsWithNewKey(vaultContext, value, newFileKey);
            (size, sha256) = await VaultObjectStorageService.WriteObjectFromFileAsync(sourcePath, GetObjectFilePath(vaultContext.VaultPath, objectName),
                bindingId, path, newFileKey, vaultContext.Metadata.ContentCompression, cancellationToken, maxWorkers: maxWorkers);
            // The content being replaced becomes an earlier version (or an orphan, see the retention rules).
            ArchiveCurrentVersion(vaultContext, value, orphanCandidates);
            value.KeySlots = slots;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(newFileKey);
        }
        value.ObjectName = objectName;
        value.ObjectBindingId = bindingId;
        value.Size = size;
        value.ModifiedUtc = value.WrittenUtc = UtcNow.ToString("O");
        SignContent(vaultContext, value, sha256);

        AddJournal(vaultContext, "write", path, new
        {
            type = "write",
            path,
            objectName,
            size = value.Size
        });
        return false;
    }

    private static async Task WriteFileBytesInternalAsync(VaultContext vaultContext, string path, byte[] content,
        CancellationToken cancellationToken, OperationProgressTracker tracker, ISet<string> orphanCandidates, int? maxWorkers)
    {
        if (!vaultContext.Index.Nodes.TryGetValue(path, out VfsNode? value))
        {
            string parentPath = VfsPath.ParentOf(path);
            EnsureDirectory(vaultContext.Index, parentPath);
            EnsureRight(vaultContext, parentPath, "create");
            await CreateEncryptedFileFromBytesAsync(vaultContext, path, content, "write-create", cancellationToken, maxWorkers);
            tracker?.Advance("Encrypting and storing file", path);
            await SaveIndexAsync(vaultContext, cancellationToken);
            tracker?.Advance("Saving index", vaultContext.VaultPath);
            VaultOutput.Write("Created file: " + path);
            return;
        }

        if (value.Type != "file")
        {
            throw new InvalidOperationException("Virtual path is not a file: " + path);
        }

        EnsureRight(vaultContext, path, "write");
        // Fresh file key per version (see WriteFileFromSourceAsync).
        byte[] newFileKey = CryptoService.RandomBytes(32);
        string objectName = NewObjectName();
        string bindingId = VaultObjectStorageService.CreateBindingId();
        string sha256;
        try
        {
            Dictionary<string, KeySlot> slots = RewrapSlotsWithNewKey(vaultContext, value, newFileKey);
            sha256 = await VaultObjectStorageService.WriteObjectFromBytesAsync(content, GetObjectFilePath(vaultContext.VaultPath, objectName),
                bindingId, path, newFileKey, vaultContext.Metadata.ContentCompression, cancellationToken, maxWorkers: maxWorkers);
            ArchiveCurrentVersion(vaultContext, value, orphanCandidates);
            value.KeySlots = slots;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(newFileKey);
        }
        value.ObjectName = objectName;
        value.ObjectBindingId = bindingId;
        value.Size = content.LongLength;
        value.ModifiedUtc = value.WrittenUtc = UtcNow.ToString("O");
        SignContent(vaultContext, value, sha256);

        tracker?.Advance("Encrypting and storing file", path);
        AddJournal(vaultContext, "write", path, new
        {
            type = "write",
            path,
            objectName,
            size = content.LongLength
        });
        await SaveIndexAsync(vaultContext, cancellationToken);
        tracker?.Advance("Saving index", vaultContext.VaultPath);
        VaultOutput.Write("Written: " + path);
    }

    private static async Task MoveNodeAsync(VaultContext ctx, string sourcePath, string destinationPath,
        CancellationToken cancellationToken, OperationProgressTracker tracker, ISet<string> orphanCandidates, int? maxWorkers)
    {
        VfsNode existingNode = GetExistingNode(ctx.Index, sourcePath);
        EnsurePathMutationAllowed(sourcePath, destinationPath, "move");
        if (VfsPath.IsChildOf(destinationPath, sourcePath))
        {
            throw new InvalidOperationException("A directory cannot be moved into one of its descendants.");
        }

        EnsureDestinationAvailable(ctx, destinationPath, movingFrom: sourcePath);
        EnsureRight(ctx, sourcePath, "delete");
        if (existingNode.Type == "dir")
        {
            EnsureRight(ctx, sourcePath, "list");
        }

        List<(VfsNode Node, string OriginalPath, string NewPath)> movedNodes = GetSubtreeSnapshot(ctx.Index, sourcePath)
            .Select(node => (Node: node, OriginalPath: node.Path, NewPath: RebasePath(node.Path, sourcePath, destinationPath)))
            .ToList();
        List<VfsNode> files = movedNodes.Select(item => item.Node).Where(node => node.Type == "file").ToList();

        // Classify pre-origin slots while the files still sit below their old folders.
        ResolveLegacySlotOrigins(ctx, files);
        TrustedState? before = CaptureTrustedState(ctx, movedNodes.Select(item => item.Node).ToList());

        // Everything below only changes the in-memory index (nothing is committed unless the caller saves),
        // except legacy objects re-bound on the way; those are deleted again if the move is refused.
        List<string> rewrittenObjects = new();
        try
        {
            foreach (VfsNode file in files)
            {
                if (await EnsureModernObjectBindingAsync(ctx, file, cancellationToken, orphanCandidates, maxWorkers) is string rewritten)
                {
                    rewrittenObjects.Add(rewritten);
                }
            }

            foreach ((VfsNode node, string originalPath, _) in movedNodes.OrderByDescending(item => PathDepth(item.OriginalPath)))
            {
                ctx.Index.Nodes.Remove(originalPath);
            }

            foreach ((VfsNode node, _, string newPath) in movedNodes.OrderBy(item => PathDepth(item.NewPath)))
            {
                ApplyMovedPath(node, newPath);
                ctx.Index.Nodes[newPath] = node;
                tracker?.Advance(node.Type == "dir" ? "Moving folder" : "Moving file", newPath);
            }

            // Access follows the destination: inherited slots from the old folders are dropped, users of
            // the new folders are added (which needs the file key), direct grants stay with the file.
            // Grants and contents whose justification was the old place are signed again where the mover
            // may (admin) before the keys follow the valid grants of the new place.
            KeepTrustedState(ctx, before);
            foreach (VfsNode file in files)
            {
                RecomputeInheritedSlots(ctx, file, addMissing: true);
            }
        }
        catch
        {
            foreach (string objectName in rewrittenObjects)
            {
                TryDeleteUncommittedObject(ctx.VaultPath, objectName);
            }

            throw;
        }
    }

    /// <summary>
    /// Deletes the subtree at <paramref name="path"/>. Unless <paramref name="permanent"/> (or the vault keeps
    /// no trash), it goes to the trash with its histories and nothing is deleted on disk. Returns whether it
    /// went to the trash.
    /// </summary>
    private static Task<bool> DeleteNodeAsync(VaultContext ctx, string path, bool requireRights, CancellationToken cancellationToken, OperationProgressTracker? tracker = null,
        ISet<string>? orphanCandidates = null, bool permanent = false, ICollection<string>? batchTrashItems = null)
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

        if (!permanent && GetRetention(ctx).TrashDays > 0)
        {
            MoveToTrash(ctx, path, batchTrashItems);
            return Task.FromResult(true);
        }

        foreach (VfsNode item in (from n in GetSubtreeSnapshot(ctx.Index, path)
                                  orderby PathDepth(n.Path) descending
                                  select n).ThenByDescending((VfsNode n) => n.Path, StringComparer.Ordinal).ToList())
        {
            cancellationToken.ThrowIfCancellationRequested();
            TrackOrphanCandidate(orphanCandidates, item.ObjectName);
            DropHistory(ctx, item, orphanCandidates);
            ctx.Index.Nodes.Remove(item.Path);
            tracker?.Advance("Deleting item", item.Path);
        }

        return Task.FromResult(false);
    }

    /// <summary>Copies the content of a file into the new object of its copy; sets the copy's fingerprint.</summary>
    private static async Task CopyFileObjectAsync(VaultContext ctx, PreparedFileCopy file, byte[] destinationKey,
        CancellationToken cancellationToken, Action<long, long> reportProgress, int? chunkWorkers)
    {
        // Each copy gets its own blob, binding and file key; its slots are built by the caller.
        VfsNode source = file.Source;
        VfsNode target = file.Destination;
        string sourceObject = source.ObjectName ?? throw new InvalidDataException("File object missing.");
        string outputPath = GetObjectFilePath(ctx.VaultPath, target.ObjectName!);
        byte[] fileKey;
        lock (ctx.Identity)
        {
            fileKey = GetFileKeyForActor(ctx, source);
        }
        try
        {
            if (!string.IsNullOrWhiteSpace(source.ObjectBindingId) && !VaultObjectStorageService.IsLegacyObjectName(sourceObject))
            {
                target.ObjectSha256 = await VaultObjectStorageService.CopyObjectAsync(GetObjectFilePath(ctx.VaultPath, sourceObject), outputPath,
                    source.ObjectBindingId, target.ObjectBindingId!, target.Path, source.Size, fileKey, destinationKey, ctx.Metadata.ContentCompression,
                    cancellationToken, reportProgress, chunkWorkers, source.ObjectSha256);
                return;
            }

            EncryptedPacket packet = await LoadLegacyObjectAsync(ctx.VaultPath, sourceObject, cancellationToken, source.ObjectSha256);
            byte[] content = VaultCompressionService.ReadDecryptedFilePacket(fileKey, source.Path, packet);
            try
            {
                target.ObjectSha256 = await VaultObjectStorageService.WriteObjectFromBytesAsync(content, outputPath, target.ObjectBindingId!, target.Path,
                    destinationKey, ctx.Metadata.ContentCompression, cancellationToken, reportProgress, chunkWorkers);
                target.Size = content.LongLength;
            }
            finally
            {
                CryptographicOperations.ZeroMemory(content);
            }
        }
        finally
        {
            CryptographicOperations.ZeroMemory(fileKey);
        }
    }

    private static async Task<byte[]> ReadVirtualFileAsync(VaultContext ctx, string vpath, CancellationToken cancellationToken, int? maxWorkers = null,
        bool allowUnverified = false)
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
        EnsureTrustedContent(ctx, value, allowUnverified);
        byte[] fileKeyForActor = GetFileKeyForActor(ctx, value);
        try
        {
            string objectName = value.ObjectName ?? throw new InvalidDataException("File object missing.");
            if (!string.IsNullOrWhiteSpace(value.ObjectBindingId) && !VaultObjectStorageService.IsLegacyObjectName(objectName))
            {
                return await VaultObjectStorageService.ReadObjectBytesAsync(GetObjectFilePath(ctx.VaultPath, objectName), value.ObjectBindingId, fileKeyForActor, value.Size, cancellationToken, maxWorkers: maxWorkers,
                    expectedSha256: value.ObjectSha256);
            }

            EncryptedPacket encryptedPacket = await LoadLegacyObjectAsync(ctx.VaultPath, objectName, cancellationToken, value.ObjectSha256);
            return VaultCompressionService.ReadDecryptedFilePacket(fileKeyForActor, vpath, encryptedPacket);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(fileKeyForActor);
        }
    }

    private static async Task ExportVirtualFileToPathAsync(VaultContext ctx, string vpath, string outputPath, CancellationToken cancellationToken, Action<long, long>? reportProgress = null, int? maxWorkers = null,
        bool allowUnverified = false)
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
        EnsureTrustedContent(ctx, value, allowUnverified);
        byte[] fileKeyForActor = GetFileKeyForActor(ctx, value);
        try
        {
            await ExportPreparedFileToPathAsync(ctx.VaultPath, value, vpath, outputPath, fileKeyForActor, cancellationToken, reportProgress, maxWorkers);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(fileKeyForActor);
        }
    }

    private static async Task ExportPreparedFileToPathAsync(string vaultPath, VfsNode fileNode, string vpath, string outputPath, byte[] fileKeyForActor, CancellationToken cancellationToken, Action<long, long>? reportProgress = null, int? maxWorkers = null)
    {
        string objectName = fileNode.ObjectName ?? throw new InvalidDataException("File object missing.");
        if (!string.IsNullOrWhiteSpace(fileNode.ObjectBindingId) && !VaultObjectStorageService.IsLegacyObjectName(objectName))
        {
            await VaultObjectStorageService.ReadObjectToFileAsync(GetObjectFilePath(vaultPath, objectName), outputPath, fileNode.ObjectBindingId, fileKeyForActor, fileNode.Size, cancellationToken, reportProgress, maxWorkers,
                expectedSha256: fileNode.ObjectSha256);
            return;
        }

        EncryptedPacket encryptedPacket = await LoadLegacyObjectAsync(vaultPath, objectName, cancellationToken, fileNode.ObjectSha256);
        byte[] bytes = VaultCompressionService.ReadDecryptedFilePacket(fileKeyForActor, vpath, encryptedPacket);
        await AtomicFile.WriteAsync(outputPath, stream => stream.WriteAsync(bytes, cancellationToken).AsTask(),
            cancellationToken, flushToDisk: false);
        reportProgress?.Invoke(Math.Max(fileNode.Size, 0L), Math.Max(fileNode.Size, 0L));
    }

    /// <summary>
    /// Re-encrypts a legacy (unbound) object into the current format under a fresh file key. Returns the
    /// new object's name, or <c>null</c> when the object was already current.
    /// </summary>
    private static async Task<string?> EnsureModernObjectBindingAsync(VaultContext ctx, VfsNode node, CancellationToken cancellationToken,
        ISet<string> orphanCandidates, int? maxWorkers)
    {
        if (node.Type != "file")
        {
            return null;
        }

        string? currentObjectName = node.ObjectName;
        if (!string.IsNullOrWhiteSpace(node.ObjectBindingId) && !string.IsNullOrWhiteSpace(currentObjectName) && !VaultObjectStorageService.IsLegacyObjectName(currentObjectName))
        {
            return null;
        }

        bool trusted = IsTrusted(GetContentStatus(ctx, node));
        byte[] fileContent = await ReadVirtualFileAsync(ctx, node.Path, cancellationToken, maxWorkers, allowUnverified: true);
        byte[] newFileKey = CryptoService.RandomBytes(32);
        string newObjectName = NewObjectName();
        string newBindingId = VaultObjectStorageService.CreateBindingId();
        try
        {
            Dictionary<string, KeySlot> slots = RewrapSlotsWithNewKey(ctx, node, newFileKey);
            string sha256 = await VaultObjectStorageService.WriteObjectFromBytesAsync(fileContent, GetObjectFilePath(ctx.VaultPath, newObjectName),
                newBindingId, node.Path, newFileKey, ctx.Metadata.ContentCompression, cancellationToken, maxWorkers: maxWorkers);
            node.KeySlots = slots;
            ResignRewrittenContent(ctx, node, sha256, trusted);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(newFileKey);
            CryptographicOperations.ZeroMemory(fileContent);
        }
        TrackOrphanCandidate(orphanCandidates, currentObjectName);
        node.ObjectName = newObjectName;
        node.ObjectBindingId = newBindingId;
        node.ModifiedUtc = UtcNow.ToString("O");
        return newObjectName;
    }

    /// <summary>A new file created by the acting user: its id follows from him, he gets a signed creator
    /// grant and signs the content.</summary>
    private static VfsNode BuildModernFileNode(VaultContext ctx, string vpath, long size, string objectName, string objectBindingId, byte[] fileKey,
        string objectSha256)
    {
        VfsNode file = new VfsNode
        {
            Type = "file",
            Name = VfsPath.NameOf(vpath),
            Path = vpath,
            ParentPath = VfsPath.ParentOf(vpath),
            ObjectName = objectName,
            ObjectBindingId = objectBindingId,
            Size = size,
            WrittenUtc = UtcNow.ToString("O")
        };
        AssignCreatedNodeId(ctx, file);
        file.KeySlots = BuildInitialFileKeySlots(ctx, file, fileKey);
        SignContent(ctx, file, objectSha256);
        return file;
    }

    private static VfsNode CloneFileReferenceNode(VfsNode sourceNode, string destinationPath)
    {
        return new VfsNode
        {
            Type = "file",
            Name = VfsPath.NameOf(destinationPath),
            Path = destinationPath,
            ParentPath = VfsPath.ParentOf(destinationPath),
            ObjectName = sourceNode.ObjectName,
            ObjectBindingId = sourceNode.ObjectBindingId,
            Size = sourceNode.Size
        };
    }

    private static void ApplyMovedPath(VfsNode node, string destinationPath)
    {
        node.Path = destinationPath;
        node.Name = VfsPath.NameOf(destinationPath);
        node.ParentPath = VfsPath.ParentOf(destinationPath);
        node.ModifiedUtc = UtcNow.ToString("O");
    }

    private static void TrackOrphanCandidate(ISet<string>? orphanCandidates, string? objectName)
    {
        if (orphanCandidates is not null && !string.IsNullOrWhiteSpace(objectName))
        {
            orphanCandidates.Add(objectName);
        }
    }

    private static string ResolveBatchImportDestination(VaultContext ctx, ISet<string> reservedPaths, string requestedVpath, string sourcePath)
    {
        string destinationPath = ResolveImportDestination(ctx.Index, requestedVpath, sourcePath);
        if (reservedPaths.Contains(destinationPath))
        {
            throw new InvalidOperationException("Virtual path already exists: " + destinationPath);
        }

        if (ctx.Index.Nodes.ContainsKey(destinationPath))
        {
            throw new InvalidOperationException("Virtual path already exists: " + destinationPath);
        }

        string parentPath = VfsPath.ParentOf(destinationPath);
        EnsureDirectory(ctx.Index, parentPath);
        EnsureNoCaseTwin(ctx.Index, destinationPath);
        EnsureRight(ctx, parentPath, "create");
        return destinationPath;
    }

    private static (int DirectoryCount, int FileCount) PlanDirectoryImport(
        VaultContext ctx,
        string sourceDirectoryPath,
        string destinationPath,
        ISet<string> reservedPaths,
        ICollection<PreparedBatchFileImport> fileImports,
        CancellationToken cancellationToken)
    {
        if (!reservedPaths.Add(destinationPath))
        {
            throw new InvalidOperationException("Virtual path already exists: " + destinationPath);
        }

        CreateDirectoryNode(ctx, destinationPath, null);
        int directoryCount = 1;
        int fileCount = 0;

        // Symbolic links and junctions inside the folder are skipped, as a workspace does: they may point
        // outside the folder the user picked, or back up into it (an endless walk).
        bool SkipLink(FileSystemInfo entry)
        {
            if (entry.LinkTarget is null)
                return false;
            VaultOutput.Warn($"Skipped {entry.FullName}: links are not imported.");
            return true;
        }

        void Walk(string currentSourceDirectory, string currentDestinationDirectory)
        {
            foreach (string childDirectory in Directory.EnumerateDirectories(currentSourceDirectory).OrderBy(path => path, StringComparer.OrdinalIgnoreCase))
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (SkipLink(new DirectoryInfo(childDirectory)))
                    continue;
                string childDestinationPath = VfsPath.Normalize(currentDestinationDirectory + "/" + Path.GetFileName(childDirectory));
                if (!reservedPaths.Add(childDestinationPath) || ctx.Index.Nodes.ContainsKey(childDestinationPath))
                {
                    throw new InvalidOperationException("Virtual path already exists: " + childDestinationPath);
                }

                CreateDirectoryNode(ctx, childDestinationPath, null);
                directoryCount++;
                Walk(childDirectory, childDestinationPath);
            }

            foreach (string childFile in Directory.EnumerateFiles(currentSourceDirectory).OrderBy(path => path, StringComparer.OrdinalIgnoreCase))
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (SkipLink(new FileInfo(childFile)))
                    continue;
                string childDestinationPath = VfsPath.Normalize(currentDestinationDirectory + "/" + Path.GetFileName(childFile));
                if (!reservedPaths.Add(childDestinationPath) || ctx.Index.Nodes.ContainsKey(childDestinationPath))
                {
                    throw new InvalidOperationException("Virtual path already exists: " + childDestinationPath);
                }

                VfsPath.ValidateNewName(childDestinationPath);
                fileImports.Add(new PreparedBatchFileImport(childFile, childDestinationPath, new FileInfo(childFile).Length, JournalType: null));
                fileCount++;
            }
        }

        Walk(sourceDirectoryPath, destinationPath);
        return (directoryCount, fileCount);
    }

    private static void DeleteUnreferencedObjects(string vaultPath, VaultIndex index, IEnumerable<string> objectNames)
    {
        // With 1:1 node-to-object ownership (copy duplicates blobs) an orphan candidate - the old
        // object of a replaced/moved/deleted file - is never referenced by another node, so it can
        // be deleted directly without scanning the whole (now segmented) node index.
        _ = index;
        foreach (string objectName in objectNames.Where(name => !string.IsNullOrWhiteSpace(name)).Distinct(StringComparer.Ordinal))
        {
            try { DeleteObjectIfPresent(vaultPath, objectName); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                VaultOutput.Warn("The vault was saved, but an unreferenced object could not be removed: " + ex.Message);
            }
        }
    }

    /// <summary>The path of the file object <paramref name="objectName"/>. Names come from metadata anyone with
    /// the vault password can write, so only object file names (32 hex digits + .blob/.json) are accepted:
    /// no other name can point outside the objects folder.</summary>
    private static string GetObjectFilePath(string vaultPath, string objectName)
    {
        if (!VaultObjectStorageService.IsObjectFileName(objectName))
        {
            throw new InvalidDataException("Invalid file object name in the vault state: " + objectName);
        }

        return Path.Combine(vaultPath, "objects", objectName);
    }

    private static async Task<T?> ReadJsonFileAsync<T>(string path, CancellationToken cancellationToken)
    {
        await using FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, FileOptions.Asynchronous | FileOptions.SequentialScan);
        return await JsonSerializer.DeserializeAsync<T>(stream, JsonOptions.Pretty, cancellationToken);
    }

    private static Task WriteJsonFileAsync<T>(string path, T value, CancellationToken cancellationToken)
    {
        return AtomicFile.WriteAsync(
            path,
            stream => JsonSerializer.SerializeAsync(stream, value, JsonOptions.Pretty, cancellationToken),
            cancellationToken);
    }

    private static Task<IAsyncDisposable> AcquireReadAccessAsync(CommandLine cli, CancellationToken cancellationToken)
    {
        return AcquireVaultReadAsync(FullPath(cli.Need("path")), cancellationToken);
    }

    private static Task<IAsyncDisposable> AcquireWriteAccessAsync(CommandLine cli, CancellationToken cancellationToken)
    {
        return AcquireVaultWriteAsync(FullPath(cli.Need("path")), cancellationToken);
    }

    /// <summary>
    /// Takes the vault's write lock and then rolls back an interrupted password rotation, if any. Recovery
    /// rewrites state files, so it must only ever run while this process exclusively owns the vault.
    /// </summary>
    private static async Task<IAsyncDisposable> AcquireVaultWriteAsync(string vaultPath, CancellationToken cancellationToken)
    {
        IAsyncDisposable access = await VaultAccessCoordinator.AcquireWriteAsync(vaultPath, cancellationToken);
        try
        {
            VaultRotationRecovery.RecoverIfNeeded(vaultPath);
            return access;
        }
        catch
        {
            await access.DisposeAsync();
            throw;
        }
    }

    /// <summary>
    /// Takes the vault's read lock. A pending rotation rollback is first completed under a short write
    /// lock, because readers must neither see the half-rotated state nor perform the rollback concurrently.
    /// </summary>
    internal static async Task<IAsyncDisposable> AcquireVaultReadAsync(string vaultPath, CancellationToken cancellationToken)
    {
        if (VaultRotationRecovery.HasPendingRecovery(vaultPath))
        {
            await (await AcquireVaultWriteAsync(vaultPath, cancellationToken)).DisposeAsync();
        }

        return await VaultAccessCoordinator.AcquireReadAsync(vaultPath, cancellationToken);
    }

    private static int ResolveMaxDegreeOfParallelism(VaultExecutionOptions? options, int itemCount) =>
        VaultExecutionOptions.ResolveFileWorkers(options?.MaxDegreeOfParallelism, itemCount);

    private static void TryDeleteUncommittedObject(string vaultPath, string? objectName)
    {
        try { DeleteObjectIfPresent(vaultPath, objectName); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    private static CancellationToken GetCancellationToken(VaultExecutionOptions? options)
    {
        return options?.CancellationToken ?? CancellationToken.None;
    }

    private sealed record PreparedBatchFileImport(
        string SourcePath,
        string DestinationPath,
        long FileSize,
        string? JournalType)
    {
        public long ProgressUnits => Math.Max(FileSize, 1L);
    }

    private sealed record PreparedFileCopy(VfsNode Source, VfsNode Destination);

    private sealed record BatchDirectoryImportJournal(
        string SourcePath,
        string DestinationPath,
        int DirectoryCount,
        int FileCount);

    private sealed record PreparedBatchFileExport(
        string SourcePath,
        string OutputPath,
        VfsNode Node,
        byte[] FileKey)
    {
        public long ProgressUnits => Math.Max(Node.Size, 1L);
    }
}
