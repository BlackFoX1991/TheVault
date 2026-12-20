using System.Security.Cryptography;

namespace TheVault.Api.Workspace;

/// <summary>Where a new workspace comes from and goes to.</summary>
public sealed class WorkspaceOptions
{
    public required string VaultId { get; init; }
    public required string ActorId { get; init; }
    public required string VaultLocation { get; init; }
    /// <summary>The vault folder to mirror, e.g. <c>/root/project</c>.</summary>
    public required string VaultFolder { get; init; }
    /// <summary>An empty (or missing) local folder that receives the files.</summary>
    public required string LocalPath { get; init; }
    /// <summary>Where the workspace state is kept (outside <see cref="LocalPath"/>).</summary>
    public required string StatePath { get; init; }
    public IReadOnlyList<string>? Ignore { get; init; }
}

/// <summary>
/// A vault folder mirrored, with all its subfolders, into a real folder on disk, so any program can work
/// in it; <see cref="SyncAsync"/> brings both sides together again. Each round compares the local folder
/// and the vault with the baseline of the previous round:
/// <list type="bullet">
/// <item>changed or new locally → written to the vault (guarded by revision, so a concurrent vault change is
/// never overwritten); deleted locally → deleted in the vault; a delete plus a new file with the same
/// content → a move (keeps the file's direct grants);</item>
/// <item>changed or new in the vault → written locally; deleted in the vault → deleted locally;</item>
/// <item>changed on both sides → the vault version stays at the path and the local version is kept beside
/// it as a conflict copy, on both sides.</item>
/// </list>
/// All vault changes of a round go out as one batch with one commit. Entries the user may not read stay
/// out of the folder and are never deleted for being absent. Unusually many local deletions in one round
/// are held back until approved (<see cref="WorkspaceSyncReport.PendingDeletions"/>).
/// </summary>
public sealed class VaultWorkspace
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private WorkspaceIgnore _ignore;

    private VaultWorkspace(WorkspaceState state, string statePath)
    {
        State = state;
        StatePath = statePath;
        _ignore = new WorkspaceIgnore(state.Ignore);
    }

    public WorkspaceState State { get; }
    public string StatePath { get; }

    /// <summary>Name of the local copy kept when both sides changed a file.</summary>
    public Func<string, DateTimeOffset, string> ConflictName { get; set; } = (name, time) =>
        $"{Path.GetFileNameWithoutExtension(name)} (conflict {time.ToLocalTime():yyyy-MM-dd HHmm}){Path.GetExtension(name)}";

    public static VaultWorkspace Load(string statePath) => new(WorkspaceState.Load(statePath), statePath);

    /// <summary>Creates the workspace and fills the (empty) local folder from the vault.</summary>
    public static async Task<(VaultWorkspace Workspace, WorkspaceSyncReport Report)> CreateAsync(IVaultClient client, WorkspaceOptions options,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(options);
        string local = Path.GetFullPath(options.LocalPath);
        if (Directory.Exists(local) && Directory.EnumerateFileSystemEntries(local).Any())
            throw new IOException("The workspace folder must be empty: " + local);
        Directory.CreateDirectory(local);

        var state = new WorkspaceState
        {
            VaultId = options.VaultId,
            ActorId = options.ActorId,
            VaultLocation = options.VaultLocation,
            VaultFolder = VfsPath.Normalize(options.VaultFolder),
            LocalPath = local,
            Ignore = (options.Ignore ?? WorkspaceIgnore.Defaults).ToList()
        };
        var workspace = new VaultWorkspace(state, Path.GetFullPath(options.StatePath));
        state.Save(workspace.StatePath);
        WorkspaceSyncReport report = await workspace.SyncAsync(client, cancellationToken: cancellationToken);
        return (workspace, report);
    }

    /// <summary>Replaces the ignore patterns (applies from the next round).</summary>
    public void SetIgnore(IEnumerable<string> patterns)
    {
        State.Ignore = patterns.ToList();
        _ignore = new WorkspaceIgnore(State.Ignore);
        State.Save(StatePath);
    }

    /// <param name="approveDeletions">Carry out local deletions even beyond the mass-delete limit.</param>
    public async Task<WorkspaceSyncReport> SyncAsync(IVaultClient client, bool approveDeletions = false, CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            return await SyncCoreAsync(client, approveDeletions ? DeletionMode.Approve : DeletionMode.Guard, cancellationToken);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Brings back, from the vault, the local files whose deletion was held back.</summary>
    public async Task<WorkspaceSyncReport> RestorePendingDeletionsAsync(IVaultClient client, CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            return await SyncCoreAsync(client, DeletionMode.Restore, cancellationToken);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>
    /// Whether the folder holds local changes the vault has not received (new, changed or deleted files and
    /// folders against the last round). Needs no vault access; a missing folder counts as no changes.
    /// </summary>
    public bool HasUnsyncedLocalChanges()
    {
        if (!Directory.Exists(State.LocalPath))
            return false;
        Dictionary<string, LocalItem> local = ScanLocal(new WorkspaceSyncReport());
        foreach ((string relative, LocalItem item) in local)
        {
            if (!State.Entries.TryGetValue(relative, out WorkspaceEntry? known) || known.Unavailable || known.IsDirectory != item.IsDirectory)
                return true;
            if (!item.IsDirectory && (item.Size != known.Size || item.Ticks != known.LastWriteTicks))
            {
                string? sha = TryHash(relative, new WorkspaceSyncReport());
                if (sha is null || !string.Equals(sha, known.Sha256, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
        }
        return State.Entries.Any(entry => !entry.Value.Unavailable && !local.ContainsKey(entry.Key));
    }

    public string ToVaultPath(string relative) => State.VaultFolder == "/" ? "/" + relative : State.VaultFolder + "/" + relative;

    /// <summary>The local path of <paramref name="relative"/>. Refuses anything that would leave the workspace
    /// folder (a "..", a rooted path): vault paths come from state that anyone with the vault password can
    /// write.</summary>
    public string ToLocalPath(string relative)
    {
        string root = Path.GetFullPath(State.LocalPath);
        string full = Path.GetFullPath(Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar)));
        string prefix = Path.EndsInDirectorySeparator(root) ? root : root + Path.DirectorySeparatorChar;
        if (!full.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) && !string.Equals(full, root, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException("A vault path points outside the workspace folder: " + relative);
        }

        return full;
    }

    /// <summary>Whether <paramref name="relative"/> is a plain relative path of names (no "..", ".", empty
    /// name or backslash). Names Windows cannot store (a drive letter, a stream ':') are left to the
    /// availability check, which keeps them out of the folder.</summary>
    private static bool IsPlainRelative(string relative) =>
        relative.Length > 0 && !relative.Contains('\\')
        && relative.Split('/').All(name => name.Length > 0 && name != "." && name != "..");

    private enum DeletionMode { Guard, Approve, Restore }

    private sealed record RemoteItem(VaultSnapshotEntry Entry, bool Available);

    private sealed record LocalItem(bool IsDirectory, long Size, long Ticks);

    private sealed record Upload(string Relative, string? ExpectedRevision, LocalItem Local, string Sha256);

    private sealed record PendingMove(string From, string To, WorkspaceEntry Baseline, LocalItem Local, string Sha256);

    private async Task<WorkspaceSyncReport> SyncCoreAsync(IVaultClient client, DeletionMode deletionMode, CancellationToken cancellationToken)
    {
        var report = new WorkspaceSyncReport();
        if (!Directory.Exists(State.LocalPath))
        {
            // Never read a missing folder as "everything was deleted".
            report.Warnings.Add("The workspace folder is missing: " + State.LocalPath);
            return report;
        }

        VaultSnapshot snapshot = await client.GetSnapshotAsync(State.VaultFolder, cancellationToken);
        Dictionary<string, RemoteItem> remote = ReadRemote(snapshot, report);
        Dictionary<string, LocalItem> local = ScanLocal(report);
        Dictionary<string, WorkspaceEntry> baseline = State.Entries;

        var createInVault = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        var uploads = new List<Upload>();
        var deleteFilesInVault = new List<(string Relative, string? Revision)>();
        var deleteFoldersInVault = new List<string>();
        var pulls = new List<string>();
        var createLocally = new List<string>();
        var deleteFilesLocally = new List<string>();
        var deleteFoldersLocally = new List<string>();
        var foldersGoneInVault = new List<string>();
        var newLocalFiles = new List<(string Relative, LocalItem Local, string Sha256)>();
        var deletedLocalFiles = new List<(string Relative, WorkspaceEntry Baseline, RemoteItem Remote)>();

        var keys = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        keys.UnionWith(baseline.Keys);
        keys.UnionWith(remote.Keys);
        keys.UnionWith(local.Keys);

        foreach (string relative in keys)
        {
            cancellationToken.ThrowIfCancellationRequested();
            baseline.TryGetValue(relative, out WorkspaceEntry? known);
            remote.TryGetValue(relative, out RemoteItem? inVault);
            local.TryGetValue(relative, out LocalItem? onDisk);

            if (inVault is { Available: false })
            {
                baseline[relative] = new WorkspaceEntry { IsDirectory = inVault.Entry.IsDirectory, Unavailable = true, Revision = inVault.Entry.Revision };
                if (onDisk is not null)
                    report.Warnings.Add($"{relative}: exists in the vault but cannot be synced (no access or a name Windows cannot use).");
                continue;
            }
            if (known?.Unavailable == true)
            {
                baseline.Remove(relative);
                known = null;
                if (inVault is null && onDisk is null)
                    continue;
            }

            bool directory = onDisk?.IsDirectory ?? inVault?.Entry.IsDirectory ?? known!.IsDirectory;
            if (onDisk is not null && inVault is not null && onDisk.IsDirectory != inVault.Entry.IsDirectory)
            {
                report.Failed.Add((relative, "A file and a folder have the same name on the two sides."));
                continue;
            }

            if (directory)
            {
                if (onDisk is not null && inVault is not null)
                    baseline[relative] = new WorkspaceEntry { IsDirectory = true, Revision = inVault.Entry.Revision };
                else if (onDisk is not null)
                {
                    if (known is null) createInVault.Add(relative);
                    else foldersGoneInVault.Add(relative);
                }
                else if (inVault is not null)
                {
                    if (known is null) createLocally.Add(relative);
                    else deleteFoldersInVault.Add(relative);
                }
                else
                    baseline.Remove(relative);
                continue;
            }

            // Files.
            string? sha = null;
            bool localChanged = false;
            if (onDisk is not null && known is not null && !known.IsDirectory &&
                (onDisk.Size != known.Size || onDisk.Ticks != known.LastWriteTicks))
            {
                sha = TryHash(relative, report);
                if (sha is null)
                    continue; // busy: next round
                localChanged = !string.Equals(sha, known.Sha256, StringComparison.OrdinalIgnoreCase);
                if (!localChanged)
                    known.LastWriteTicks = onDisk.Ticks; // touched, not changed
            }
            bool vaultChanged = known is not null && inVault is not null && inVault.Entry.Revision != known.Revision;

            if (onDisk is not null && inVault is not null && known is not null)
            {
                if (localChanged && vaultChanged)
                    await KeepBothAsync(relative, onDisk, report, uploads, pulls, local, remote);
                else if (localChanged)
                {
                    if (known.ReadOnly || !inVault.Entry.CanWrite)
                        report.Denied.Add((relative, "The file is read-only in the vault; the local change was not sent."));
                    else
                        uploads.Add(new Upload(relative, known.Revision, onDisk, sha!));
                }
                else if (vaultChanged)
                    pulls.Add(relative);
            }
            else if (onDisk is not null && inVault is not null)
            {
                // Both sides have a file the baseline does not know (first round after a crash, or created twice).
                sha ??= TryHash(relative, report);
                if (sha is null)
                    continue;
                if (onDisk.Size == inVault.Entry.Size && string.Equals(sha, await RemoteHashAsync(client, relative, cancellationToken), StringComparison.OrdinalIgnoreCase))
                    baseline[relative] = FileEntry(inVault.Entry, onDisk, sha);
                else
                    await KeepBothAsync(relative, onDisk, report, uploads, pulls, local, remote);
            }
            else if (onDisk is not null && known is not null)
            {
                // Deleted in the vault.
                if (localChanged)
                {
                    uploads.Add(new Upload(relative, null, onDisk, sha!));
                    report.Warnings.Add($"{relative}: deleted in the vault but changed here; it was created again.");
                }
                else
                    deleteFilesLocally.Add(relative);
            }
            else if (onDisk is not null)
            {
                sha ??= TryHash(relative, report);
                if (sha is not null)
                    newLocalFiles.Add((relative, onDisk, sha));
            }
            else if (inVault is not null && known is not null)
            {
                // Deleted here.
                if (vaultChanged)
                {
                    pulls.Add(relative);
                    report.Warnings.Add($"{relative}: deleted here but changed in the vault; the vault version was restored.");
                }
                else if (!inVault.Entry.CanDelete)
                {
                    pulls.Add(relative);
                    report.Denied.Add((relative, "Deleting is not allowed; the file was restored."));
                }
                else
                    deletedLocalFiles.Add((relative, known, inVault));
            }
            else if (inVault is not null)
                pulls.Add(relative);
            else
                baseline.Remove(relative);
        }

        // A local delete plus a new local file with the same content is a move (keeps direct grants).
        var moves = new List<PendingMove>();
        foreach (var added in newLocalFiles)
        {
            int match = deletedLocalFiles.FindIndex(gone => gone.Baseline.Size == added.Local.Size &&
                string.Equals(gone.Baseline.Sha256, added.Sha256, StringComparison.OrdinalIgnoreCase));
            if (match >= 0)
            {
                moves.Add(new PendingMove(deletedLocalFiles[match].Relative, added.Relative, deletedLocalFiles[match].Baseline, added.Local, added.Sha256));
                deletedLocalFiles.RemoveAt(match);
            }
            else
                uploads.Add(new Upload(added.Relative, null, added.Local, added.Sha256));
        }

        // Mass-delete guard.
        int tracked = baseline.Values.Count(entry => !entry.IsDirectory && !entry.Unavailable);
        bool holdBack = deletedLocalFiles.Count > Math.Max(20, tracked / 4);
        if (deletionMode == DeletionMode.Restore || (holdBack && deletionMode == DeletionMode.Guard))
        {
            foreach (var gone in deletedLocalFiles)
            {
                if (deletionMode == DeletionMode.Restore)
                    pulls.Add(gone.Relative);
                else
                    report.PendingDeletions.Add(gone.Relative);
            }
            deletedLocalFiles.Clear();
            deleteFoldersInVault.Clear();
        }
        deleteFilesInVault.AddRange(deletedLocalFiles.Select(gone => (gone.Relative, gone.Baseline.Revision)));

        // A folder deleted in the vault comes back if something new or changed lives in it locally.
        foreach (string folder in foldersGoneInVault)
        {
            string prefix = folder + "/";
            bool keep = uploads.Any(upload => upload.Relative.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) ||
                moves.Any(move => move.To.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) ||
                createInVault.Any(created => created.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));
            if (keep) createInVault.Add(folder);
            else deleteFoldersLocally.Add(folder);
        }
        // Parents of anything created in the vault must exist there.
        foreach (string target in uploads.Select(upload => upload.Relative).Concat(moves.Select(move => move.To)).ToList())
            for (string parent = ParentOf(target); parent.Length > 0; parent = ParentOf(parent))
                if (!remote.ContainsKey(parent)) createInVault.Add(parent);

        // One batch: folders (parents first), moves, writes, file deletes, folder deletes (deepest first).
        var changes = new List<VaultChange>();
        changes.AddRange(createInVault.OrderBy(Depth).Select(folder => VaultChange.CreateDirectory(ToVaultPath(folder))));
        changes.AddRange(moves.Select(move => VaultChange.Move(ToVaultPath(move.From), ToVaultPath(move.To), move.Baseline.Revision)));
        changes.AddRange(uploads.Select(upload => VaultChange.WriteFile(ToVaultPath(upload.Relative), ToLocalPath(upload.Relative), upload.ExpectedRevision)));
        changes.AddRange(deleteFilesInVault.Select(gone => VaultChange.Delete(ToVaultPath(gone.Relative), gone.Revision)));
        changes.AddRange(deleteFoldersInVault.OrderByDescending(Depth).Select(folder => VaultChange.Delete(ToVaultPath(folder), null)));

        IReadOnlyList<VaultChangeResult> results = changes.Count == 0 ? [] : await ApplyAsync(client, changes, cancellationToken);
        int index = 0;
        foreach (string folder in createInVault.OrderBy(Depth))
        {
            VaultChangeResult result = results[index++];
            if (result.Applied)
            {
                baseline[folder] = new WorkspaceEntry { IsDirectory = true, Revision = result.Revision };
                report.FoldersCreated++;
            }
            else Record(report, folder, result);
        }
        foreach (PendingMove move in moves)
        {
            VaultChangeResult result = results[index++];
            if (result.Applied)
            {
                baseline.Remove(move.From);
                baseline[move.To] = new WorkspaceEntry
                {
                    Revision = result.Revision, Size = move.Local.Size, LastWriteTicks = move.Local.Ticks, Sha256 = move.Sha256
                };
                report.Moved++;
            }
            else Record(report, move.To, result);
        }
        foreach (Upload upload in uploads)
        {
            VaultChangeResult result = results[index++];
            if (result.Applied)
            {
                baseline[upload.Relative] = new WorkspaceEntry
                {
                    Revision = result.Revision, Size = upload.Local.Size, LastWriteTicks = upload.Local.Ticks, Sha256 = upload.Sha256
                };
                report.Uploaded++;
            }
            else Record(report, upload.Relative, result);
        }
        foreach (var gone in deleteFilesInVault)
        {
            VaultChangeResult result = results[index++];
            if (result.Applied)
            {
                baseline.Remove(gone.Relative);
                report.DeletedInVault++;
            }
            else
            {
                Record(report, gone.Relative, result);
                if (result.Status == VaultChangeStatus.Denied) pulls.Add(gone.Relative);
            }
        }
        foreach (string folder in deleteFoldersInVault.OrderByDescending(Depth))
        {
            VaultChangeResult result = results[index++];
            if (result.Applied) baseline.Remove(folder);
            else if (result.Status != VaultChangeStatus.Conflict) Record(report, folder, result);
        }

        // The vault side is committed: record it now, so a round cut short below (a lock that disposes the
        // client) does not mistake its own uploads for changes on both sides.
        State.Save(StatePath);

        // Local side: new folders, downloads, deletions.
        foreach (string folder in createLocally.OrderBy(Depth))
        {
            Directory.CreateDirectory(ToLocalPath(folder));
            if (remote.TryGetValue(folder, out RemoteItem? item))
                baseline[folder] = new WorkspaceEntry { IsDirectory = true, Revision = item.Entry.Revision };
        }
        await PullAsync(client, pulls, remote, local, report, cancellationToken);
        foreach (string relative in deleteFilesLocally)
        {
            if (TryDeleteLocalFile(relative, local, report))
            {
                baseline.Remove(relative);
                report.DeletedLocally++;
            }
        }
        foreach (string folder in deleteFoldersLocally.OrderByDescending(Depth))
        {
            string path = ToLocalPath(folder);
            try
            {
                if (Directory.Exists(path) && !Directory.EnumerateFileSystemEntries(path).Any())
                    Directory.Delete(path);
                baseline.Remove(folder);
            }
            catch (IOException ex) { report.Failed.Add((folder, ex.Message)); }
        }

        State.LastSyncUtc = DateTimeOffset.UtcNow;
        State.Save(StatePath);
        return report;
    }

    /// <summary>Applies the batch; if the vault aborts it, the changes are retried one by one so a single bad
    /// change cannot block the others.</summary>
    private static async Task<IReadOnlyList<VaultChangeResult>> ApplyAsync(IVaultClient client, List<VaultChange> changes,
        CancellationToken cancellationToken)
    {
        try
        {
            return await client.ApplyChangesAsync(changes, new VaultExecutionOptions { CancellationToken = cancellationToken });
        }
        catch (Exception ex) when (ex is not OperationCanceledException && changes.Count > 1)
        {
            var results = new List<VaultChangeResult>(changes.Count);
            foreach (VaultChange change in changes)
            {
                try
                {
                    results.AddRange(await client.ApplyChangesAsync([change], new VaultExecutionOptions { CancellationToken = cancellationToken }));
                }
                catch (Exception single) when (single is not OperationCanceledException)
                {
                    results.Add(new VaultChangeResult(change, single is UnauthorizedAccessException ? VaultChangeStatus.Denied : VaultChangeStatus.Failed,
                        null, single.Message));
                }
            }
            return results;
        }
    }

    /// <summary>Both sides changed: the local file moves aside under a conflict name (and is uploaded as a new
    /// file), and the vault version is downloaded to the original path.</summary>
    private Task KeepBothAsync(string relative, LocalItem onDisk, WorkspaceSyncReport report, List<Upload> uploads, List<string> pulls,
        Dictionary<string, LocalItem> local, Dictionary<string, RemoteItem> remote)
    {
        string parent = ParentOf(relative);
        string name = relative[(relative.LastIndexOf('/') + 1)..];
        DateTimeOffset now = DateTimeOffset.Now;
        string copy = Join(parent, ConflictName(name, now));
        for (int number = 2; local.ContainsKey(copy) || remote.ContainsKey(copy); number++)
            copy = Join(parent, Path.GetFileNameWithoutExtension(ConflictName(name, now)) + $" {number}" + Path.GetExtension(name));
        try
        {
            string source = ToLocalPath(relative);
            File.SetAttributes(source, File.GetAttributes(source) & ~FileAttributes.ReadOnly);
            File.Move(source, ToLocalPath(copy));
        }
        catch (IOException ex)
        {
            report.Failed.Add((relative, ex.Message));
            return Task.CompletedTask;
        }
        local.Remove(relative);
        var moved = new LocalItem(false, onDisk.Size, File.GetLastWriteTimeUtc(ToLocalPath(copy)).Ticks);
        local[copy] = moved;
        string? sha = TryHash(copy, report);
        if (sha is not null)
            uploads.Add(new Upload(copy, null, moved, sha));
        pulls.Add(relative);
        report.Conflicts.Add((relative, copy));
        return Task.CompletedTask;
    }

    /// <summary>
    /// Downloads in batches (one vault access per batch); a batch that fails is retried file by file, so one
    /// busy file does not hold back the others. Each file is exported into a staging folder at the workspace
    /// root first (a ".tmp-" name the scan skips; short paths, whatever the depth of the target) and only then
    /// moved in place, right after checking that the local file is still what the scan saw: an edit saved
    /// while the batch was exporting is kept, not overwritten.
    /// </summary>
    private async Task PullAsync(IVaultClient client, List<string> pulls, Dictionary<string, RemoteItem> remote,
        Dictionary<string, LocalItem> scanned, WorkspaceSyncReport report, CancellationToken cancellationToken)
    {
        if (pulls.Count == 0)
            return;
        string staging = Path.Combine(State.LocalPath, StagingFolder);
        try
        {
            Directory.CreateDirectory(staging);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            foreach (string relative in pulls)
                report.Failed.Add((relative, ex.Message));
            return;
        }

        try
        {
            await PullStagedAsync(client, pulls, remote, scanned, staging, report, cancellationToken);
        }
        finally
        {
            try
            {
                if (!Directory.EnumerateFileSystemEntries(staging).Any())
                    Directory.Delete(staging);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }

    /// <summary>The staging folder of downloads, at the workspace root.</summary>
    private const string StagingFolder = ".thevault.tmp-pull";

    private async Task PullStagedAsync(IVaultClient client, List<string> pulls, Dictionary<string, RemoteItem> remote,
        Dictionary<string, LocalItem> scanned, string staging, WorkspaceSyncReport report, CancellationToken cancellationToken)
    {
        var ready = new List<(string Relative, RemoteItem Item, string Staged)>();
        foreach (string relative in pulls.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (!remote.TryGetValue(relative, out RemoteItem? item))
                continue;
            string path = ToLocalPath(relative);
            // Only overwrite what the scan saw: a file edited since then waits for the next round.
            if (!IsAsScanned(relative, scanned))
            {
                report.Failed.Add((relative, ChangedLocally));
                continue;
            }
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                ready.Add((relative, item, Path.Combine(staging, Guid.NewGuid().ToString("N"))));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                report.Failed.Add((relative, ex.Message));
            }
        }

        var options = new VaultExecutionOptions { CancellationToken = cancellationToken };
        foreach (var batch in ready.Chunk(200))
        {
            var exported = new List<(string Relative, RemoteItem Item, string Staged)>();
            try
            {
                try
                {
                    await client.ExportManyAsync(batch.Select(pull => new VaultExportRequest(ToVaultPath(pull.Relative), pull.Staged)).ToList(), options);
                    exported.AddRange(batch);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    foreach (var pull in batch)
                    {
                        try
                        {
                            DeleteStaged(pull.Staged);
                            await client.ExportFileAsync(ToVaultPath(pull.Relative), pull.Staged, options);
                            exported.Add(pull);
                        }
                        catch (Exception single) when (single is IOException or UnauthorizedAccessException or InvalidOperationException or InvalidDataException)
                        {
                            report.Failed.Add((pull.Relative, single.Message));
                        }
                    }
                }

                var done = new List<(string Relative, RemoteItem Item)>();
                foreach (var (relative, item, staged) in exported)
                {
                    if (TryPlacePulledFile(relative, staged, scanned, report))
                        done.Add((relative, item));
                }

                RecordPulled(done, report);
            }
            finally
            {
                foreach (var pull in batch)
                    DeleteStaged(pull.Staged);
            }
        }
    }

    private const string ChangedLocally = "Changed locally during the round; retried next time.";

    /// <summary>Whether the local file at <paramref name="relative"/> is still exactly what the scan saw
    /// (absent, or the same size and time stamp).</summary>
    private bool IsAsScanned(string relative, Dictionary<string, LocalItem> scanned)
    {
        string path = ToLocalPath(relative);
        scanned.TryGetValue(relative, out LocalItem? seen);
        var info = new FileInfo(path);
        if (!info.Exists)
            return seen is null && !Directory.Exists(path);
        return seen is { IsDirectory: false } && info.Length == seen.Size && info.LastWriteTimeUtc.Ticks == seen.Ticks;
    }

    /// <summary>Puts a downloaded file in place unless the local file changed since the scan. The check and
    /// the rename follow each other directly; a new file never replaces one created meanwhile.</summary>
    private bool TryPlacePulledFile(string relative, string staged, Dictionary<string, LocalItem> scanned, WorkspaceSyncReport report)
    {
        string path = ToLocalPath(relative);
        try
        {
            if (!IsAsScanned(relative, scanned))
            {
                report.Failed.Add((relative, ChangedLocally));
                return false;
            }

            bool exists = File.Exists(path);
            if (exists)
                File.SetAttributes(path, File.GetAttributes(path) & ~FileAttributes.ReadOnly);
            File.Move(staged, path, overwrite: exists);
            return true;
        }
        catch (IOException) when (File.Exists(path) && !scanned.ContainsKey(relative))
        {
            report.Failed.Add((relative, ChangedLocally));
            return false;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            report.Failed.Add((relative, ex.Message));
            return false;
        }
    }

    private static void DeleteStaged(string staged)
    {
        try
        {
            if (File.Exists(staged))
            {
                File.SetAttributes(staged, FileAttributes.Normal);
                File.Delete(staged);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    private void RecordPulled(List<(string Relative, RemoteItem Item)> done, WorkspaceSyncReport report)
    {
        foreach (var (relative, item) in done)
        {
            string path = ToLocalPath(relative);
            try
            {
                var info = new FileInfo(path);
                State.Entries[relative] = new WorkspaceEntry
                {
                    Revision = item.Entry.Revision, Size = info.Length, LastWriteTicks = info.LastWriteTimeUtc.Ticks, Sha256 = HashFile(path),
                    ReadOnly = !item.Entry.CanWrite
                };
                if (!item.Entry.CanWrite)
                    File.SetAttributes(path, File.GetAttributes(path) | FileAttributes.ReadOnly);
                report.Downloaded++;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                report.Failed.Add((relative, ex.Message));
            }
        }
    }

    private bool TryDeleteLocalFile(string relative, Dictionary<string, LocalItem> scanned, WorkspaceSyncReport report)
    {
        string path = ToLocalPath(relative);
        try
        {
            if (!File.Exists(path))
                return true;
            var info = new FileInfo(path);
            if (!scanned.TryGetValue(relative, out LocalItem? seen) || info.Length != seen.Size || info.LastWriteTimeUtc.Ticks != seen.Ticks)
            {
                report.Failed.Add((relative, ChangedLocally));
                return false;
            }
            File.SetAttributes(path, info.Attributes & ~FileAttributes.ReadOnly);
            File.Delete(path);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            report.Failed.Add((relative, ex.Message));
            return false;
        }
    }

    /// <summary>The vault side, keyed by path relative to the workspace. Ignored names are left out; entries the
    /// workspace cannot hold (no access, a name Windows rejects, a case-only twin) are kept as unavailable.</summary>
    private Dictionary<string, RemoteItem> ReadRemote(VaultSnapshot snapshot, WorkspaceSyncReport report)
    {
        var remote = new Dictionary<string, RemoteItem>(StringComparer.OrdinalIgnoreCase);
        var skipped = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        string root = snapshot.RootPath;
        foreach (VaultSnapshotEntry entry in snapshot.Entries)
        {
            if (entry.Path == root)
                continue;
            string prefix = root == "/" ? "/" : root + "/";
            string relative = entry.Path.StartsWith(prefix, StringComparison.Ordinal) ? entry.Path[prefix.Length..] : "";
            if (!IsPlainRelative(relative))
            {
                report.Warnings.Add($"{entry.Path}: not a plain path below the workspace folder; it is not synced.");
                continue;
            }
            string parent = ParentOf(relative);
            if (parent.Length > 0 && skipped.Contains(parent))
            {
                if (entry.IsDirectory) skipped.Add(relative);
                continue;
            }
            // The local file is named after the path, so the checks look at the path's last name rather
            // than the node's separate name field.
            string name = relative[(relative.LastIndexOf('/') + 1)..];
            if (_ignore.IsIgnored(name, entry.IsDirectory))
            {
                if (entry.IsDirectory) skipped.Add(relative);
                continue;
            }
            bool available = VaultExportPlan.SafeName(name) == name &&
                (entry.IsDirectory ? entry.CanList : entry.CanRead);
            if (remote.ContainsKey(relative))
            {
                report.Warnings.Add($"{relative}: another entry differs only in upper/lower case and cannot be synced.");
                available = false;
            }
            if (!available && entry.IsDirectory)
                skipped.Add(relative);
            remote[relative] = new RemoteItem(entry, available);
        }
        return remote;
    }

    private Dictionary<string, LocalItem> ScanLocal(WorkspaceSyncReport report)
    {
        var local = new Dictionary<string, LocalItem>(StringComparer.OrdinalIgnoreCase);
        var pending = new Stack<(string Path, string Relative)>();
        pending.Push((State.LocalPath, ""));
        while (pending.Count > 0)
        {
            (string directory, string relative) = pending.Pop();
            IEnumerable<FileSystemInfo> children;
            try
            {
                children = new DirectoryInfo(directory).EnumerateFileSystemInfos().ToList();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                report.Failed.Add((relative, ex.Message));
                continue;
            }
            foreach (FileSystemInfo child in children)
            {
                bool isDirectory = child is DirectoryInfo;
                string childRelative = Join(relative, child.Name);
                if (child.Attributes.HasFlag(FileAttributes.ReparsePoint))
                {
                    report.Warnings.Add($"{childRelative}: links are not synced.");
                    continue;
                }
                if (_ignore.IsIgnored(child.Name, isDirectory) || child.Name.Contains(".tmp-", StringComparison.Ordinal))
                    continue;
                if (isDirectory)
                {
                    local[childRelative] = new LocalItem(true, 0, 0);
                    pending.Push((child.FullName, childRelative));
                }
                else
                {
                    var file = (FileInfo)child;
                    local[childRelative] = new LocalItem(false, file.Length, file.LastWriteTimeUtc.Ticks);
                }
            }
        }
        return local;
    }

    private string? TryHash(string relative, WorkspaceSyncReport report)
    {
        try
        {
            return HashFile(ToLocalPath(relative));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            report.Failed.Add((relative, "The file is in use; retried next time."));
            return null;
        }
    }

    private static string HashFile(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 81920, FileOptions.SequentialScan);
        return Convert.ToHexStringLower(SHA256.HashData(stream));
    }

    private async Task<string> RemoteHashAsync(IVaultClient client, string relative, CancellationToken cancellationToken)
    {
        using var hashing = new HashingStream();
        // Only compared with the local file, never handed out: content no valid signature covers counts too.
        await client.ExportToStreamAsync(ToVaultPath(relative), hashing,
            new VaultExecutionOptions { CancellationToken = cancellationToken, AllowUnverifiedContent = true });
        return hashing.Finish();
    }

    private static WorkspaceEntry FileEntry(VaultSnapshotEntry entry, LocalItem local, string sha) => new()
    {
        Revision = entry.Revision, Size = local.Size, LastWriteTicks = local.Ticks, Sha256 = sha, ReadOnly = !entry.CanWrite
    };

    private static void Record(WorkspaceSyncReport report, string relative, VaultChangeResult result)
    {
        switch (result.Status)
        {
            case VaultChangeStatus.Denied:
                report.Denied.Add((relative, result.Message ?? "Not allowed."));
                break;
            case VaultChangeStatus.Conflict:
                report.Warnings.Add($"{relative}: {result.Message ?? "changed in the vault meanwhile"}; synced in the next round.");
                break;
            default:
                report.Failed.Add((relative, result.Message ?? "Failed."));
                break;
        }
    }

    private static string ParentOf(string relative)
    {
        int slash = relative.LastIndexOf('/');
        return slash < 0 ? "" : relative[..slash];
    }

    private static string Join(string parent, string name) => parent.Length == 0 ? name : parent + "/" + name;

    private static int Depth(string relative) => relative.Count(c => c == '/');

    /// <summary>A write-only stream that only hashes what it is given.</summary>
    private sealed class HashingStream : Stream
    {
        private readonly IncrementalHash _hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        public string Finish() => Convert.ToHexStringLower(_hash.GetHashAndReset());
        public override void Write(byte[] buffer, int offset, int count) => _hash.AppendData(buffer, offset, count);
        public override void Write(ReadOnlySpan<byte> buffer) => _hash.AppendData(buffer);
        public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
        {
            _hash.AppendData(buffer.Span);
            return ValueTask.CompletedTask;
        }
        public override bool CanRead => false;
        public override bool CanSeek => false;
        public override bool CanWrite => true;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        protected override void Dispose(bool disposing)
        {
            if (disposing) _hash.Dispose();
            base.Dispose(disposing);
        }
    }
}
