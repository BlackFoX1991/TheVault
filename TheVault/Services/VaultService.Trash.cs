namespace TheVault.Services;

public sealed partial class VaultService
{
    // --- Moving into the trash ---------------------------------------------------------------

    /// <summary>
    /// Takes the subtree at <paramref name="path"/> out of the tree into a trash item: nodes with their slots
    /// and ACLs, and the histories of its files. No object is deleted. Items this batch already trashed
    /// below <paramref name="path"/> (a workspace deletes files before their folder) are merged into the new
    /// one, so a deleted folder is one entry. Returns the new item's id.
    /// </summary>
    private static string MoveToTrash(VaultContext ctx, string path, ICollection<string>? batchItems)
    {
        List<VfsNode> nodes = GetSubtreeSnapshot(ctx.Index, path).OrderBy(node => PathDepth(node.Path)).ThenBy(node => node.Path, StringComparer.Ordinal).ToList();
        // Never stamped before the last commit: a machine whose clock is behind would otherwise hand in
        // items that already look expired to everyone else.
        DateTimeOffset deletedAt = LastCommitTime(ctx.Metadata) is { } last && last > UtcNow ? last : UtcNow;
        var item = new TrashItem
        {
            OriginalPath = path,
            DeletedUtc = deletedAt.ToString("O"),
            DeletedBy = ctx.ActorId,
            Nodes = nodes
        };
        foreach (VfsNode node in nodes.Where(node => node.Type == "file"))
        {
            if (ctx.Index.History.Get(node.Id) is { } history)
            {
                item.Histories.Add(history);
                ctx.Index.History.Remove(node.Id);
            }
        }
        foreach (VfsNode node in Enumerable.Reverse(nodes))
            ctx.Index.Nodes.Remove(node.Path);

        if (batchItems is not null && nodes[0].Type == "dir")
        {
            foreach (string id in batchItems.ToList())
            {
                if (ctx.Index.TrashItems.Get(id) is { } earlier && VfsPath.IsChildOf(earlier.OriginalPath, path))
                {
                    item.Nodes.AddRange(earlier.Nodes);
                    item.Histories.AddRange(earlier.Histories);
                    RemoveTrashItem(ctx, id);
                    batchItems.Remove(id);
                }
            }
            item.Nodes = item.Nodes.OrderBy(node => PathDepth(node.Path)).ThenBy(node => node.Path, StringComparer.Ordinal).ToList();
        }

        ctx.Index.TrashItems.Set(item);
        ctx.Index.Trash.Add(Summary(item));
        batchItems?.Add(item.Id);
        AddJournal(ctx, "trash", path, new { type = "trash", path, id = item.Id, items = item.Nodes.Count });
        return item.Id;
    }

    private static TrashSummary Summary(TrashItem item) => new()
    {
        Id = item.Id,
        OriginalPath = item.OriginalPath,
        Type = item.Nodes.FirstOrDefault()?.Type ?? "file",
        DeletedUtc = item.DeletedUtc,
        DeletedBy = item.DeletedBy,
        ItemCount = item.Nodes.Count,
        TotalSize = item.Nodes.Where(node => node.Type == "file").Sum(node => node.Size)
    };

    private static void RemoveTrashItem(VaultContext ctx, string id)
    {
        ctx.Index.TrashItems.Remove(id);
        ctx.Index.Trash.RemoveAll(entry => entry.Id == id);
    }

    /// <summary>Removes a trash item for good; its objects become orphan candidates.</summary>
    private static void PurgeTrashItem(VaultContext ctx, string id, ICollection<string> orphanCandidates)
    {
        if (ctx.Index.TrashItems.Get(id) is { } item)
        {
            foreach (VfsNode node in item.Nodes.Where(node => node.Type == "file" && !string.IsNullOrWhiteSpace(node.ObjectName)))
                orphanCandidates.Add(node.ObjectName!);
            foreach (FileVersion version in item.Histories.SelectMany(history => history.Versions))
                orphanCandidates.Add(version.ObjectName);
        }
        RemoveTrashItem(ctx, id);
    }

    /// <summary>How far this machine's clock may be behind the last commit's before it is not trusted to
    /// expire trash items.</summary>
    private static readonly TimeSpan ClockTolerance = TimeSpan.FromMinutes(10);

    /// <summary>The clock of the machine that made the last commit, if the metadata records it.</summary>
    private static DateTimeOffset? LastCommitTime(VaultMetadata metadata) =>
        metadata.LastCommitUtc is { } text && DateTimeOffset.TryParse(text, System.Globalization.CultureInfo.InvariantCulture,
            System.Globalization.DateTimeStyles.RoundtripKind, out DateTimeOffset time) ? time : null;

    /// <summary>
    /// Before a commit: items older than the retention period leave the trash. Costs a look at the catalog;
    /// only expired items are loaded. Their objects are deleted later (see <see cref="SaveIndexAsync"/>).
    /// A clock that is behind the last commit's is not trusted: nothing expires until the clocks agree, and
    /// the user is told, since either this machine or the one before is set wrong.
    /// </summary>
    private static void PurgeExpiredTrash(VaultContext ctx)
    {
        if (ctx.Index.Trash.Count == 0)
            return;
        DateTimeOffset now = UtcNow;
        if (LastCommitTime(ctx.Metadata) is { } lastCommit && now < lastCommit - ClockTolerance)
        {
            VaultOutput.Warn($"This computer's clock ({now:yyyy-MM-dd HH:mm} UTC) is behind the time of the vault's last change ({lastCommit:yyyy-MM-dd HH:mm} UTC). " +
                "Expired items stay in the trash until the clocks agree. Check the date and time of this computer and of the one that made the last change.");
            return;
        }

        DateTimeOffset cutoff = now - TimeSpan.FromDays(GetRetention(ctx).TrashDays);
        foreach (TrashSummary entry in ctx.Index.Trash.ToList())
        {
            if (DateTimeOffset.TryParse(entry.DeletedUtc, null, System.Globalization.DateTimeStyles.RoundtripKind, out DateTimeOffset deleted) && deleted < cutoff)
            {
                PurgeTrashItem(ctx, entry.Id, ctx.ObjectsToDeleteAfterCommit);
                AddJournal(ctx, "purge", entry.OriginalPath, new { type = "purge", path = entry.OriginalPath, id = entry.Id, reason = "expired" });
            }
        }
    }

    // --- Listing, restoring, purging ---------------------------------------------------------

    /// <summary>The trash entries the caller may see: their own deletions, and items below a folder they may list.</summary>
    public async Task<IReadOnlyList<VaultTrashEntry>> GetTrashAsync(CommandLine cli, CancellationToken cancellationToken = default)
    {
        await using IAsyncDisposable access = await AcquireReadAccessAsync(cli, cancellationToken);
        using VaultContext ctx = await LoadContextAsync(cli, cancellationToken);
        return ctx.Index.Trash.Where(entry => CanSeeTrash(ctx, entry))
            .OrderByDescending(entry => entry.DeletedUtc, StringComparer.Ordinal)
            .Select(entry => new VaultTrashEntry(entry.Id, entry.OriginalPath, VfsPath.NameOf(entry.OriginalPath), entry.Type, entry.DeletedUtc,
                entry.DeletedBy, UserName(ctx, entry.DeletedBy) ?? entry.DeletedBy, entry.ItemCount, entry.TotalSize,
                CanRestoreTo(ctx, VfsPath.ParentOf(entry.OriginalPath)), CanPurge(ctx, entry)))
            .ToList();
    }

    /// <summary>
    /// Puts trash item <c>--id</c> back, into its original folder or <c>--to</c>. A taken name gets
    /// " (restored)". Rights are recomputed for the location as when moving (a user who would gain access
    /// to a file the caller cannot read blocks the restore). Needs the create right in the target folder.
    /// </summary>
    public async Task<string> RestoreFromTrashAsync(CommandLine cli, CancellationToken cancellationToken = default)
    {
        await using IAsyncDisposable access = await AcquireWriteAccessAsync(cli, cancellationToken);
        using VaultContext ctx = await LoadContextAsync(cli, cancellationToken);
        TrashSummary entry = FindTrashEntry(ctx, cli.Need("id"));
        TrashItem item = ctx.Index.TrashItems.Get(entry.Id) ?? throw new InvalidDataException("The trash record is missing.");
        string folder = VfsPath.Normalize(cli.Get("to") ?? VfsPath.ParentOf(entry.OriginalPath));
        if (!ctx.Index.Nodes.TryGetValue(folder, out VfsNode? parent) || parent.Type != "dir")
            throw new InvalidOperationException($"The folder {folder} does not exist anymore. Restore it first or choose another folder.");
        EnsureRight(ctx, folder, "create");

        string target = FreeName(ctx, folder, VfsPath.NameOf(entry.OriginalPath));
        // Trash records are written by anyone with the vault password: every path must lie at or below the
        // deleted entry, so the restored entries land below the target and nowhere else.
        if (!VaultNodeStore.IsStoredPath(entry.OriginalPath) || item.Nodes.Any(node =>
                !VaultNodeStore.IsStoredPath(node.Path) ||
                !(node.Path == entry.OriginalPath || node.Path.StartsWith(entry.OriginalPath + "/", StringComparison.Ordinal))))
            throw new InvalidDataException("The trash record is damaged: it holds a path outside the deleted entry.");
        foreach (VfsNode node in item.Nodes.OrderBy(node => PathDepth(node.Path)))
        {
            string path = target + node.Path[entry.OriginalPath.Length..];
            node.Path = path;
            node.ParentPath = VfsPath.ParentOf(path);
            node.Name = VfsPath.NameOf(path);
            ctx.Index.Nodes[path] = node;
        }
        foreach (FileHistory history in item.Histories)
            ctx.Index.History.Set(history);
        RemoveTrashItem(ctx, entry.Id);
        RecomputeInheritedSlotsInSubtree(ctx, target, addMissing: true);
        // A trash record can be written by anyone with the vault password, so nothing in it is signed again
        // here: what was valid before the delete is valid again in its original place; elsewhere an admin
        // there confirms it.
        WarnUntrustedBelow(ctx, target);

        AddJournal(ctx, "restore", target, new { type = "restore", id = entry.Id, from = entry.OriginalPath, to = target });
        await SaveIndexAsync(ctx, cancellationToken);
        VaultOutput.Write($"Restored {entry.OriginalPath} -> {target}");
        return target;
    }

    /// <summary>Deletes trash item <c>--id</c> for good.</summary>
    public async Task PurgeFromTrashAsync(CommandLine cli, CancellationToken cancellationToken = default)
    {
        await using IAsyncDisposable access = await AcquireWriteAccessAsync(cli, cancellationToken);
        using VaultContext ctx = await LoadContextAsync(cli, cancellationToken);
        TrashSummary entry = FindTrashEntry(ctx, cli.Need("id"));
        if (!CanPurge(ctx, entry))
            throw new UnauthorizedAccessException($"Missing right 'delete' to remove {entry.OriginalPath} from the trash.");
        PurgeTrashItem(ctx, entry.Id, ctx.ObjectsToDeleteAfterCommit);
        AddJournal(ctx, "purge", entry.OriginalPath, new { type = "purge", path = entry.OriginalPath, id = entry.Id });
        await SaveIndexAsync(ctx, cancellationToken);
        VaultOutput.Write($"Deleted {entry.OriginalPath} from the trash for good.");
    }

    /// <summary>Owner only: empties the whole trash.</summary>
    public async Task EmptyTrashAsync(CommandLine cli, CancellationToken cancellationToken = default)
    {
        await using IAsyncDisposable access = await AcquireWriteAccessAsync(cli, cancellationToken);
        using VaultContext ctx = await LoadContextAsync(cli, cancellationToken);
        if (!IsOwner(ctx, ctx.ActorId))
            throw new UnauthorizedAccessException("Only the vault owner can empty the trash.");
        int count = ctx.Index.Trash.Count;
        if (count == 0)
            return;
        foreach (TrashSummary entry in ctx.Index.Trash.ToList())
            PurgeTrashItem(ctx, entry.Id, ctx.ObjectsToDeleteAfterCommit);
        AddJournal(ctx, "purge", "/", new { type = "purge", items = count, reason = "emptied" });
        await SaveIndexAsync(ctx, cancellationToken);
        VaultOutput.Write($"Emptied the trash ({count} item(s)).");
    }

    private static TrashSummary FindTrashEntry(VaultContext ctx, string id)
    {
        List<TrashSummary> matches = ctx.Index.Trash.Where(entry => entry.Id.StartsWith(id.Trim(), StringComparison.OrdinalIgnoreCase)).ToList();
        if (id.Trim().Length < 6 || matches.Count != 1 || !CanSeeTrash(ctx, matches[0]))
            throw new InvalidOperationException($"No trash item matches '{id}'.");
        return matches[0];
    }

    private static bool CanSeeTrash(VaultContext ctx, TrashSummary entry) =>
        IsOwner(ctx, ctx.ActorId) || string.Equals(entry.DeletedBy, ctx.ActorId, StringComparison.OrdinalIgnoreCase)
        || HasRight(ctx, NearestExistingFolder(ctx, entry.OriginalPath), "list");

    private static bool CanPurge(VaultContext ctx, TrashSummary entry) =>
        IsOwner(ctx, ctx.ActorId) || string.Equals(entry.DeletedBy, ctx.ActorId, StringComparison.OrdinalIgnoreCase)
        || HasRight(ctx, NearestExistingFolder(ctx, entry.OriginalPath), "delete");

    private static bool CanRestoreTo(VaultContext ctx, string folder) =>
        ctx.Index.Nodes.TryGetValue(folder, out VfsNode? node) && node.Type == "dir" && HasRight(ctx, folder, "create");

    private static string NearestExistingFolder(VaultContext ctx, string path)
    {
        string folder = VfsPath.ParentOf(path);
        while (folder != "/" && !ctx.Index.Nodes.ContainsKey(folder))
            folder = VfsPath.ParentOf(folder);
        return folder;
    }

    /// <summary><paramref name="name"/> in <paramref name="folder"/>, or "name (restored).ext", "name (restored 2).ext" …</summary>
    /// <summary>A free path for <paramref name="name"/> in <paramref name="folder"/>; also free in another
    /// upper/lower case, so a restore never creates a case-only twin.</summary>
    private static string FreeName(VaultContext ctx, string folder, string name)
    {
        string Combine(string candidate) => folder == "/" ? "/" + candidate : folder + "/" + candidate;
        bool IsFree(string path) => !ctx.Index.Nodes.ContainsKey(path) && FindCaseTwin(ctx.Index, path) is null;
        if (IsFree(Combine(name)))
            return Combine(name);
        string stem = Path.GetFileNameWithoutExtension(name), extension = Path.GetExtension(name);
        for (int number = 1; ; number++)
        {
            string candidate = Combine($"{stem} (restored{(number == 1 ? "" : " " + number)}){extension}");
            if (IsFree(candidate))
                return candidate;
        }
    }

    // --- CLI ---------------------------------------------------------------------------------

    public void Trash(CommandLine cli)
    {
        IReadOnlyList<VaultTrashEntry> entries = GetTrashAsync(cli).GetAwaiter().GetResult();
        if (entries.Count == 0)
        {
            VaultOutput.Write("The trash is empty.");
            return;
        }
        foreach (VaultTrashEntry entry in entries)
            VaultOutput.Write($"{entry.Id[..8]}  {entry.DeletedUtc}  {entry.DeletedByName,-12}  {(entry.Type == "dir" ? "<DIR>" : entry.TotalSize.ToString()),10}  {entry.OriginalPath}");
    }

    public void TrashRestore(CommandLine cli) => RestoreFromTrashAsync(cli).GetAwaiter().GetResult();

    public void TrashPurge(CommandLine cli) => PurgeFromTrashAsync(cli).GetAwaiter().GetResult();

    public void TrashEmpty(CommandLine cli) => EmptyTrashAsync(cli).GetAwaiter().GetResult();
}
