namespace TheVault.Services;

/// <summary>Bringing existing file objects to the current object format (v5: size hidden and padded).</summary>
public sealed partial class VaultService
{
    private const string UpgradeObjectsAction = "upgrade-objects";

    /// <summary>CLI <c>upgrade-objects</c> (owner).</summary>
    public void UpgradeObjects(CommandLine cli)
    {
        VaultObjectUpgradeResult result = UpgradeObjectsAsync(cli).GetAwaiter().GetResult();
        VaultOutput.Write(result.Upgraded == 0
            ? "All file objects already use the current format."
            : $"Re-encrypted {result.Upgraded} file object(s) in the current format.");
        if (result.Skipped > 0)
            VaultOutput.Write($"{result.Skipped} object(s) were left as they are (unbound legacy objects in the trash, or no key slot for the owner).");
    }

    /// <summary>
    /// Owner only. Re-encrypts every file object that predates format v5 - current files, their earlier
    /// versions, and items in the trash - in the current format, with the same file key under a new binding,
    /// so key slots stay as they are and no version is added. One commit; the old objects are deleted after it.
    /// Unbound legacy objects of current files get a fresh file key, as on their next write.
    /// </summary>
    public async Task<VaultObjectUpgradeResult> UpgradeObjectsAsync(CommandLine cli, VaultExecutionOptions? options = null)
    {
        CancellationToken cancellationToken = GetCancellationToken(options);
        int? maxWorkers = options?.MaxDegreeOfParallelism;
        await using IAsyncDisposable access = await AcquireWriteAccessAsync(cli, cancellationToken);
        using VaultContext ctx = await LoadContextAsync(cli, cancellationToken);
        if (!IsOwner(ctx, ctx.ActorId))
            throw new UnauthorizedAccessException("Only the vault owner can re-encrypt the file objects of the vault.");

        var orphans = new HashSet<string>(StringComparer.Ordinal);
        var written = new List<string>();
        int upgraded = 0, skipped = 0;
        try
        {
            foreach (VfsNode node in ctx.Index.Nodes.All().Where(node => node.Type == "file" && node.ObjectName is not null).ToList())
            {
                if (string.IsNullOrWhiteSpace(node.ObjectBindingId) || VaultObjectStorageService.IsLegacyObjectName(node.ObjectName!))
                {
                    if (await EnsureModernObjectBindingAsync(ctx, node, cancellationToken, orphans, maxWorkers) is string created)
                    {
                        written.Add(created);
                        upgraded++;
                    }
                    continue;
                }
                UpgradeOutcome outcome = await UpgradeObjectAsync(ctx, node.Path, node.ObjectName!, node.ObjectBindingId, node.Size, node.KeySlots, orphans, written, cancellationToken, maxWorkers);
                if (outcome.ObjectName is not null)
                {
                    node.ObjectName = outcome.ObjectName;
                    node.ObjectBindingId = outcome.BindingId;
                    upgraded++;
                }
                else if (outcome.Skipped)
                {
                    skipped++;
                }
            }

            foreach (string nodeId in ctx.Index.History.Keys.ToList())
            {
                FileHistory history = ctx.Index.History.Get(nodeId)!;
                (int done, int left) = await UpgradeVersionsAsync(ctx, history, orphans, written, cancellationToken, maxWorkers);
                if (done > 0)
                    ctx.Index.History.Set(history);
                upgraded += done;
                skipped += left;
            }

            foreach (string id in ctx.Index.TrashItems.Keys.ToList())
            {
                TrashItem item = ctx.Index.TrashItems.Get(id)!;
                int changed = 0;
                foreach (VfsNode node in item.Nodes.Where(node => node.Type == "file" && node.ObjectName is not null))
                {
                    if (string.IsNullOrWhiteSpace(node.ObjectBindingId) || VaultObjectStorageService.IsLegacyObjectName(node.ObjectName!))
                    {
                        skipped++;
                        continue;
                    }
                    UpgradeOutcome outcome = await UpgradeObjectAsync(ctx, node.Path, node.ObjectName!, node.ObjectBindingId, node.Size, node.KeySlots, orphans, written, cancellationToken, maxWorkers);
                    if (outcome.ObjectName is not null)
                    {
                        node.ObjectName = outcome.ObjectName;
                        node.ObjectBindingId = outcome.BindingId;
                        changed++;
                    }
                    else if (outcome.Skipped)
                    {
                        skipped++;
                    }
                }
                foreach (FileHistory history in item.Histories)
                {
                    (int done, int left) = await UpgradeVersionsAsync(ctx, history, orphans, written, cancellationToken, maxWorkers);
                    changed += done;
                    skipped += left;
                }
                if (changed > 0)
                    ctx.Index.TrashItems.Set(item);
                upgraded += changed;
            }

            if (upgraded > 0)
            {
                AddJournal(ctx, UpgradeObjectsAction, "/", new { type = UpgradeObjectsAction, upgraded });
                await SaveIndexAsync(ctx, CancellationToken.None);
            }
        }
        catch when (!ctx.StateCommitted)
        {
            foreach (string objectName in written)
                TryDeleteUncommittedObject(ctx.VaultPath, objectName);
            throw;
        }

        DeleteUnreferencedObjects(ctx.VaultPath, ctx.Index, orphans);
        return new VaultObjectUpgradeResult(upgraded, skipped);
    }

    private static async Task<(int Upgraded, int Skipped)> UpgradeVersionsAsync(VaultContext ctx, FileHistory history, ISet<string> orphans,
        List<string> written, CancellationToken cancellationToken, int? maxWorkers)
    {
        int upgraded = 0, skipped = 0;
        foreach (FileVersion version in history.Versions)
        {
            UpgradeOutcome outcome = await UpgradeObjectAsync(ctx, "/", version.ObjectName, version.ObjectBindingId, version.Size, version.KeySlots, orphans, written, cancellationToken, maxWorkers);
            if (outcome.ObjectName is not null)
            {
                version.ObjectName = outcome.ObjectName;
                version.ObjectBindingId = outcome.BindingId!;
                upgraded++;
            }
            else if (outcome.Skipped)
            {
                skipped++;
            }
        }
        return (upgraded, skipped);
    }

    /// <param name="ObjectName">The new object, or <c>null</c> when nothing was written.</param>
    /// <param name="Skipped">An old-format object the owner holds no slot for.</param>
    private readonly record struct UpgradeOutcome(string? ObjectName, string? BindingId, bool Skipped);

    /// <summary>
    /// Re-encrypts one bound object as v5 under a new name and binding with the same file key. Writes nothing
    /// when it already uses the current format, or (skipped) when the owner holds no slot for it.
    /// </summary>
    private static async Task<UpgradeOutcome> UpgradeObjectAsync(VaultContext ctx, string virtualPath, string objectName,
        string bindingId, long size, IReadOnlyDictionary<string, KeySlot> slots, ISet<string> orphans, List<string> written,
        CancellationToken cancellationToken, int? maxWorkers)
    {
        if (await IsCurrentAsync(ctx, objectName, cancellationToken))
            return default;
        if (!slots.TryGetValue(ctx.ActorId, out KeySlot? slot))
            return new UpgradeOutcome(null, null, Skipped: true);

        string newObjectName = NewObjectName();
        string newBindingId = VaultObjectStorageService.CreateBindingId();
        byte[] fileKey = ctx.Identity.UnwrapFileKey(slot);
        try
        {
            written.Add(newObjectName);
            await VaultObjectStorageService.CopyObjectAsync(GetObjectFilePath(ctx.VaultPath, objectName), GetObjectFilePath(ctx.VaultPath, newObjectName),
                bindingId, newBindingId, virtualPath, size, fileKey, fileKey, ctx.Metadata.ContentCompression, cancellationToken, (_, _) => { }, maxWorkers);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(fileKey);
        }
        TrackOrphanCandidate(orphans, objectName);
        return new UpgradeOutcome(newObjectName, newBindingId, Skipped: false);
    }

    private static Task<bool> IsCurrentAsync(VaultContext ctx, string objectName, CancellationToken cancellationToken) =>
        VaultObjectStorageService.IsCurrentFormatAsync(GetObjectFilePath(ctx.VaultPath, objectName), cancellationToken);
}
