namespace TheVault.Services;

public sealed partial class VaultService
{
    /// <summary>
    /// Applies a batch of changes under one write lock with one commit. Each change is checked first
    /// (revision, rights, name, destination); a change that does not pass is reported as Conflict, Denied or
    /// Failed and leaves the vault untouched, and the rest still apply. If applying a checked change fails
    /// unexpectedly, nothing is committed, the objects written by the batch are deleted, and the exception
    /// propagates, so a caller can retry the changes one by one.
    /// </summary>
    public async Task<IReadOnlyList<VaultChangeResult>> ApplyChangesAsync(CommandLine cli, IReadOnlyList<VaultChange> changes,
        VaultExecutionOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(changes);
        CancellationToken cancellationToken = GetCancellationToken(options);
        await using IAsyncDisposable access = await AcquireWriteAccessAsync(cli, cancellationToken);
        using VaultContext ctx = await LoadContextAsync(cli, cancellationToken);

        List<VaultChangeResult> results = new(changes.Count);
        HashSet<string> orphanCandidates = ctx.ObjectsToDeleteAfterCommit;
        List<string> writtenObjects = new();
        List<string> batchTrashItems = new();
        bool mutated = false;
        try
        {
            foreach (VaultChange change in changes)
            {
                cancellationToken.ThrowIfCancellationRequested();
                (VaultChangeResult result, bool changed) = await ApplyChangeAsync(ctx, change, orphanCandidates, writtenObjects,
                    batchTrashItems, cancellationToken, options?.MaxDegreeOfParallelism);
                results.Add(result);
                mutated |= changed;
            }

            if (mutated)
            {
                await SaveIndexAsync(ctx, cancellationToken);
            }
        }
        catch when (!ctx.StateCommitted)
        {
            foreach (string objectName in writtenObjects)
            {
                TryDeleteUncommittedObject(ctx.VaultPath, objectName);
            }
            throw;
        }

        return results;
    }

    /// <returns>The result, and whether the in-memory index changed.</returns>
    private static async Task<(VaultChangeResult Result, bool Changed)> ApplyChangeAsync(VaultContext ctx, VaultChange change,
        ISet<string> orphanCandidates, List<string> writtenObjects, List<string> batchTrashItems, CancellationToken cancellationToken, int? maxWorkers)
    {
        string path;
        try
        {
            path = VfsPath.Normalize(change.Path);
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidDataException)
        {
            return (Result(change, VaultChangeStatus.Failed, null, ex.Message), false);
        }

        VaultChangeResult? refused = Check(ctx, change, path);
        if (refused is not null)
        {
            return (refused, false);
        }

        // Checked: from here on the change mutates the in-memory index. An exception now aborts the batch.
        switch (change.Kind)
        {
            case VaultChangeKind.CreateDirectory:
                if (ctx.Index.Nodes.TryGetValue(path, out VfsNode? existing))
                {
                    return (Result(change, VaultChangeStatus.Applied, Revision(existing), null), false);
                }
                CreateDirectoryNode(ctx, path, "mkdir");
                return (Result(change, VaultChangeStatus.Applied, Revision(ctx.Index.Nodes[path]), null), true);

            case VaultChangeKind.WriteFile:
                await WriteFileFromSourceCoreAsync(ctx, path, FullPath(change.SourcePath!), cancellationToken, orphanCandidates, maxWorkers);
                VfsNode written = ctx.Index.Nodes[path];
                if (written.ObjectName is { } objectName)
                {
                    writtenObjects.Add(objectName);
                }
                return (Result(change, VaultChangeStatus.Applied, Revision(written), null), true);

            case VaultChangeKind.Delete:
                if (!ctx.Index.Nodes.ContainsKey(path))
                {
                    return (Result(change, VaultChangeStatus.Applied, null, "Already deleted."), false);
                }
                // Deletions go to the trash; a folder deleted after its files becomes one trash entry.
                if (!await DeleteNodeAsync(ctx, path, requireRights: false, cancellationToken, null, orphanCandidates, batchTrashItems: batchTrashItems))
                    AddJournal(ctx, "delete", path, new { type = "delete", path });
                return (Result(change, VaultChangeStatus.Applied, null, null), true);

            case VaultChangeKind.Move:
                string destination = VfsPath.Normalize(change.Destination!);
                await MoveNodeAsync(ctx, path, destination, cancellationToken, new OperationProgressTracker(null, 1, "items"),
                    orphanCandidates, maxWorkers);
                AddJournal(ctx, "move", destination, new { type = "move", from = path, to = destination });
                return (Result(change, VaultChangeStatus.Applied, Revision(ctx.Index.Nodes[destination]), null), true);

            default:
                return (Result(change, VaultChangeStatus.Failed, null, "Unknown change kind."), false);
        }
    }

    /// <summary>Everything a change needs, checked without touching the index. <c>null</c> when it may run.</summary>
    private static VaultChangeResult? Check(VaultContext ctx, VaultChange change, string path)
    {
        try
        {
            ctx.Index.Nodes.TryGetValue(path, out VfsNode? node);
            switch (change.Kind)
            {
                case VaultChangeKind.CreateDirectory:
                    if (node is not null)
                    {
                        return node.Type == "dir" ? null : Result(change, VaultChangeStatus.Conflict, null, "A file exists at this path.");
                    }
                    return CheckNewEntry(ctx, change, path);

                case VaultChangeKind.WriteFile:
                    if (string.IsNullOrWhiteSpace(change.SourcePath) || !File.Exists(FullPath(change.SourcePath)))
                    {
                        return Result(change, VaultChangeStatus.Failed, null, "The source file is missing.");
                    }
                    if (change.ExpectedRevision is null)
                    {
                        return node is not null
                            ? Result(change, VaultChangeStatus.Conflict, node.Type == "file" ? Revision(node) : null, "The path already exists.")
                            : CheckNewEntry(ctx, change, path);
                    }
                    if (node is null || node.Type != "file")
                    {
                        return Result(change, VaultChangeStatus.Conflict, null, "The file no longer exists.");
                    }
                    if (Revision(node) != change.ExpectedRevision)
                    {
                        return Result(change, VaultChangeStatus.Conflict, Revision(node), "The file was changed in the vault.");
                    }
                    EnsureRight(ctx, path, "write");
                    return null;

                case VaultChangeKind.Delete:
                    if (node is null)
                    {
                        return null;
                    }
                    if (path == "/")
                    {
                        return Result(change, VaultChangeStatus.Failed, null, "The virtual root cannot be deleted.");
                    }
                    if (node.Type == "file" && change.ExpectedRevision is not null && Revision(node) != change.ExpectedRevision)
                    {
                        return Result(change, VaultChangeStatus.Conflict, Revision(node), "The file was changed in the vault.");
                    }
                    if (node.Type == "dir" && EnumerateChildren(ctx.Index, path).Any())
                    {
                        return Result(change, VaultChangeStatus.Conflict, Revision(node), "The folder is not empty in the vault.");
                    }
                    EnsureRight(ctx, path, "delete");
                    if (node.Type == "dir")
                    {
                        EnsureRight(ctx, path, "list");
                    }
                    return null;

                case VaultChangeKind.Move:
                    if (node is null)
                    {
                        return Result(change, VaultChangeStatus.Conflict, null, "The source no longer exists.");
                    }
                    if (node.Type == "file" && change.ExpectedRevision is not null && Revision(node) != change.ExpectedRevision)
                    {
                        return Result(change, VaultChangeStatus.Conflict, Revision(node), "The file was changed in the vault.");
                    }
                    if (string.IsNullOrWhiteSpace(change.Destination))
                    {
                        return Result(change, VaultChangeStatus.Failed, null, "The destination is missing.");
                    }
                    string destination = VfsPath.Normalize(change.Destination);
                    if (path == "/" || VfsPath.IsChildOf(destination, path) || destination == path)
                    {
                        return Result(change, VaultChangeStatus.Failed, null, "Invalid move destination.");
                    }
                    if (ctx.Index.Nodes.ContainsKey(destination))
                    {
                        return Result(change, VaultChangeStatus.Conflict, null, "The destination already exists.");
                    }
                    VaultChangeResult? target = CheckNewEntry(ctx, change, destination, movingFrom: path);
                    if (target is not null)
                    {
                        return target;
                    }
                    EnsureRight(ctx, path, "delete");
                    if (node.Type == "dir")
                    {
                        EnsureRight(ctx, path, "list");
                    }
                    return null;

                default:
                    return Result(change, VaultChangeStatus.Failed, null, "Unknown change kind.");
            }
        }
        catch (UnauthorizedAccessException ex)
        {
            return Result(change, VaultChangeStatus.Denied, null, ex.Message);
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidDataException)
        {
            return Result(change, VaultChangeStatus.Failed, null, ex.Message);
        }
    }

    /// <summary>A new entry at <paramref name="path"/>: valid name, an existing parent folder, the create right there.</summary>
    private static VaultChangeResult? CheckNewEntry(VaultContext ctx, VaultChange change, string path, string? movingFrom = null)
    {
        VfsPath.ValidateNewName(path);
        string parent = VfsPath.ParentOf(path);
        if (!ctx.Index.Nodes.TryGetValue(parent, out VfsNode? folder) || folder.Type != "dir")
        {
            return Result(change, VaultChangeStatus.Conflict, null, "The parent folder no longer exists.");
        }
        if (FindCaseTwin(ctx.Index, path) is { } twin && !string.Equals(twin, movingFrom, StringComparison.Ordinal))
        {
            return Result(change, VaultChangeStatus.Conflict, null, $"{twin} already exists in another upper/lower case.");
        }
        EnsureRight(ctx, parent, "create");
        return null;
    }

    private static VaultChangeResult Result(VaultChange change, VaultChangeStatus status, string? revision, string? message) =>
        new(change, status, revision, message);
}
