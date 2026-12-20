namespace TheVault.Services;

public sealed partial class VaultService
{
    private const string RetentionAction = "retention-policy";

    // --- CLI ---------------------------------------------------------------------------------

    /// <summary>CLI <c>history --vpath</c>: prints the earlier versions, newest first.</summary>
    public void History(CommandLine cli)
    {
        VaultFileHistoryView view = GetHistoryAsync(cli).GetAwaiter().GetResult();
        VaultOutput.Write($"{view.Path}: current {view.CurrentSize} bytes, written {view.CurrentWrittenUtc} by {view.CurrentWrittenByName ?? view.CurrentWrittenBy ?? "?"}"
            + (view.PermissionsSigned ? $" [{DescribeStatus(view.CurrentContentStatus)}]" : string.Empty));
        if (view.Versions.Count == 0)
        {
            VaultOutput.Write("No earlier versions.");
            return;
        }
        foreach (VaultVersionView version in view.Versions)
            VaultOutput.Write($"{version.Number,3}  {version.WrittenUtc}  {version.Size,10}  {version.WrittenByName ?? version.WrittenBy ?? "?"}"
                + (view.PermissionsSigned ? $"  [{DescribeStatus(version.ContentStatus)}]" : string.Empty)
                + (version.CanRead ? "" : "  (not readable for this key)"));
    }

    private static string DescribeStatus(VaultContentStatus status) => status switch
    {
        VaultContentStatus.Valid => "signed",
        VaultContentStatus.Endorsed => "confirmed",
        VaultContentStatus.Unsigned => "unsigned",
        _ => "signature invalid"
    };

    public void ExportVersion(CommandLine cli) => ExportVersionAsync(cli).GetAwaiter().GetResult();

    public void RestoreVersion(CommandLine cli) => RestoreVersionAsync(cli).GetAwaiter().GetResult();

    public void DeleteVersion(CommandLine cli) => DeleteVersionAsync(cli).GetAwaiter().GetResult();

    /// <summary>CLI <c>retention [--versions N] [--interval MIN] [--trash-days D]</c>: shows or (owner) changes the policy.</summary>
    public void Retention(CommandLine cli)
    {
        VaultRetentionPolicy current = GetRetentionAsync(cli).GetAwaiter().GetResult().Policy;
        if (cli.Get("versions") is null && cli.Get("interval") is null && cli.Get("trash-days") is null)
        {
            VaultOutput.Write($"Versions kept per file: {current.MaxVersions}; new version at most every {current.VersionIntervalMinutes} min; trash kept {current.TrashDays} days.");
            return;
        }
        static int Number(string? value, int fallback, string name) =>
            value is null ? fallback : int.TryParse(value, out int number) ? number : throw new ArgumentException($"--{name} must be a number.");
        var policy = new VaultRetentionPolicy(Number(cli.Get("versions"), current.MaxVersions, "versions"),
            Number(cli.Get("interval"), current.VersionIntervalMinutes, "interval"), Number(cli.Get("trash-days"), current.TrashDays, "trash-days"));
        SetRetentionAsync(cli, policy).GetAwaiter().GetResult();
        VaultOutput.Write($"Retention changed: {policy.MaxVersions} versions, {policy.VersionIntervalMinutes} min interval, {policy.TrashDays} days trash.");
    }

    // --- Retention policy --------------------------------------------------------------------

    /// <summary>The owner-signed retention policy of the vault, or the defaults. A policy whose signature does
    /// not verify is ignored with a warning. The result is kept for the context, so a batch that writes many
    /// files checks the signature (and warns) once.</summary>
    private static VaultRetentionPolicy GetRetention(VaultContext ctx)
    {
        if (ctx.TryGetCachedRetention(out VaultRetentionPolicy? cached))
            return cached;
        VaultRetentionPolicy result = CheckRetention(ctx);
        ctx.CacheRetention(result);
        return result;
    }

    private static VaultRetentionPolicy CheckRetention(VaultContext ctx)
    {
        if (ctx.Index.Retention is not { } stored)
            return VaultRetentionPolicy.Default;
        var policy = new VaultRetentionPolicy(stored.MaxVersions, stored.VersionIntervalMinutes, stored.TrashDays);
        bool valid = policy.IsValid && string.Equals(stored.SignedBy, ctx.Metadata.OwnerId, StringComparison.OrdinalIgnoreCase);
        if (valid)
        {
            using VaultIdentity owner = VaultIdentity.ImportPublicKey(ctx.Metadata.OwnerPublicPem);
            valid = owner.Verify(RetentionPayload(ctx.Metadata.VaultId, policy), stored.SignatureBase64);
        }
        if (valid)
            return policy;
        VaultOutput.Warn("The retention policy of this vault is not signed by its owner; the defaults apply.");
        return VaultRetentionPolicy.Default;
    }

    private static string RetentionPayload(string vaultId, VaultRetentionPolicy policy) =>
        $"TheVault.Retention:v1:{vaultId}:{policy.MaxVersions}:{policy.VersionIntervalMinutes}:{policy.TrashDays}";

    public async Task<VaultRetentionStatus> GetRetentionAsync(CommandLine cli, CancellationToken cancellationToken = default)
    {
        await using IAsyncDisposable access = await AcquireReadAccessAsync(cli, cancellationToken);
        using VaultContext ctx = await LoadContextAsync(cli, cancellationToken);
        return new VaultRetentionStatus(GetRetention(ctx), IsOwner(ctx, ctx.ActorId));
    }

    /// <summary>Owner only. A smaller version limit trims the existing histories at once.</summary>
    public async Task SetRetentionAsync(CommandLine cli, VaultRetentionPolicy policy, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(policy);
        if (!policy.IsValid)
            throw new ArgumentOutOfRangeException(nameof(policy));
        await using IAsyncDisposable access = await AcquireWriteAccessAsync(cli, cancellationToken);
        using VaultContext ctx = await LoadContextAsync(cli, cancellationToken);
        if (!IsOwner(ctx, ctx.ActorId))
            throw new UnauthorizedAccessException("Only the vault owner can change how long versions and deleted items are kept.");

        ctx.Index.Retention = new SignedRetentionPolicy
        {
            MaxVersions = policy.MaxVersions,
            VersionIntervalMinutes = policy.VersionIntervalMinutes,
            TrashDays = policy.TrashDays,
            SignedBy = ctx.ActorId,
            SignatureBase64 = ctx.Identity.Sign(RetentionPayload(ctx.Metadata.VaultId, policy))
        };
        ctx.InvalidateRetention();
        ISet<string> orphans = ctx.ObjectsToDeleteAfterCommit;
        foreach (string nodeId in ctx.Index.History.Keys)
        {
            FileHistory history = ctx.Index.History.Get(nodeId)!;
            if (Trim(history, policy.MaxVersions, orphans))
                SetOrRemoveHistory(ctx, history);
        }
        AddJournal(ctx, RetentionAction, "/", new { type = RetentionAction, policy.MaxVersions, policy.VersionIntervalMinutes, policy.TrashDays });
        await SaveIndexAsync(ctx, CancellationToken.None);
    }

    // --- Keeping versions --------------------------------------------------------------------

    /// <summary>
    /// The current content of <paramref name="node"/> is about to be replaced: keep it as an earlier version,
    /// unless the same user wrote it within the version interval (rapid saves keep one version, not many) or
    /// the vault keeps no versions. A write time in the future (a clock that differs between machines) does
    /// not count as recent: the version is kept. Whatever is not kept, and versions beyond the limit, become orphan
    /// candidates (deleted after the commit). <paramref name="always"/> keeps it regardless of the interval
    /// (restoring an old version must not lose the current one).
    /// </summary>
    private static void ArchiveCurrentVersion(VaultContext ctx, VfsNode node, ISet<string> orphanCandidates, bool always = false)
    {
        if (string.IsNullOrWhiteSpace(node.ObjectName))
            return;
        VaultRetentionPolicy policy = GetRetention(ctx);
        // Legacy objects (bound to their path, no binding id) are not kept as versions.
        bool keepable = !string.IsNullOrWhiteSpace(node.ObjectBindingId) && !VaultObjectStorageService.IsLegacyObjectName(node.ObjectName);
        string written = node.WrittenUtc ?? node.ModifiedUtc;
        bool recentSameWriter = !always && policy.VersionIntervalMinutes > 0 &&
            string.Equals(node.ModifiedBy, ctx.ActorId, StringComparison.OrdinalIgnoreCase) &&
            DateTimeOffset.TryParse(written, null, System.Globalization.DateTimeStyles.RoundtripKind, out DateTimeOffset at) &&
            UtcNow - at is { } age && age >= TimeSpan.Zero && age < TimeSpan.FromMinutes(policy.VersionIntervalMinutes);
        if (!keepable || policy.MaxVersions == 0 || recentSameWriter)
        {
            TrackOrphanCandidate(orphanCandidates, node.ObjectName);
            return;
        }

        FileHistory history = ctx.Index.History.Get(node.Id) ?? new FileHistory { NodeId = node.Id };
        history.Versions.Add(new FileVersion
        {
            ObjectName = node.ObjectName,
            ObjectBindingId = node.ObjectBindingId!,
            Size = node.Size,
            ModifiedUtc = written,
            ModifiedBy = node.ModifiedBy,
            // The content statement goes with the content, so the version keeps its writer's signature.
            WrittenUtc = node.WrittenUtc,
            ObjectSha256 = node.ObjectSha256,
            ContentSignature = node.ContentSignature,
            ContentEndorsements = node.ContentEndorsements?.ToList(),
            KeySlots = node.KeySlots.ToDictionary(slot => slot.Key, slot => CloneSlot(slot.Value), StringComparer.OrdinalIgnoreCase)
        });
        Trim(history, policy.MaxVersions, orphanCandidates);
        SetOrRemoveHistory(ctx, history);
    }

    /// <summary>Drops the oldest versions beyond <paramref name="maxVersions"/>. Returns whether any went.</summary>
    private static bool Trim(FileHistory history, int maxVersions, ISet<string> orphanCandidates)
    {
        bool trimmed = false;
        while (history.Versions.Count > maxVersions)
        {
            orphanCandidates.Add(history.Versions[0].ObjectName);
            history.Versions.RemoveAt(0);
            trimmed = true;
        }
        return trimmed;
    }

    private static void SetOrRemoveHistory(VaultContext ctx, FileHistory history)
    {
        if (history.Versions.Count == 0)
            ctx.Index.History.Remove(history.NodeId);
        else
            ctx.Index.History.Set(history);
    }

    /// <summary>
    /// Versions only ever lose readers: whoever no longer holds a slot on the current file (revoke, a move
    /// away from shared folders) also loses it on every earlier version. The owner always keeps access.
    /// </summary>
    private static void ConstrainVersionSlots(VaultContext ctx, VfsNode node)
    {
        if (node.Type != "file" || !ctx.Index.History.Contains(node.Id))
            return;
        FileHistory history = ctx.Index.History.Get(node.Id)!;
        bool changed = false;
        foreach (FileVersion version in history.Versions)
        {
            foreach (string userId in version.KeySlots.Keys.ToList())
            {
                if (!IsOwner(ctx, userId) && !node.KeySlots.ContainsKey(userId))
                {
                    version.KeySlots.Remove(userId);
                    changed = true;
                }
            }
        }
        if (changed)
            ctx.Index.History.Touch(node.Id);
    }

    /// <summary>A file is deleted for good: its history goes with it.</summary>
    private static void DropHistory(VaultContext ctx, VfsNode node, ISet<string>? orphanCandidates)
    {
        if (node.Type != "file" || ctx.Index.History.Get(node.Id) is not { } history)
            return;
        foreach (FileVersion version in history.Versions)
            orphanCandidates?.Add(version.ObjectName);
        ctx.Index.History.Remove(node.Id);
    }

    private static KeySlot CloneSlot(KeySlot slot) => new()
    {
        Algorithm = slot.Algorithm, WrappedKeyBase64 = slot.WrappedKeyBase64, Rights = slot.Rights.ToList(), Origin = slot.Origin
    };

    // --- Reading and restoring versions ------------------------------------------------------

    /// <summary>The earlier versions of the file <c>--vpath</c>, newest first (number 1 = the one before the
    /// current content). Needs the read right on the file.</summary>
    public async Task<VaultFileHistoryView> GetHistoryAsync(CommandLine cli, CancellationToken cancellationToken = default)
    {
        await using IAsyncDisposable access = await AcquireReadAccessAsync(cli, cancellationToken);
        using VaultContext ctx = await LoadContextAsync(cli, cancellationToken);
        VfsNode node = GetExistingFile(ctx, VfsPath.Normalize(cli.Need("vpath")));
        EnsureRight(ctx, node.Path, "read");
        List<FileVersion> versions = ctx.Index.History.Get(node.Id)?.Versions ?? [];
        var views = new List<VaultVersionView>(versions.Count);
        for (int number = 1; number <= versions.Count; number++)
        {
            FileVersion version = versions[^number];
            views.Add(new VaultVersionView(number, version.ModifiedUtc, version.ModifiedBy, UserName(ctx, version.ModifiedBy), version.Size,
                version.KeySlots.ContainsKey(ctx.ActorId))
            {
                ContentStatus = GetVersionStatus(ctx, node, version)
            });
        }
        return new VaultFileHistoryView(node.Path, node.Size, node.WrittenUtc ?? node.ModifiedUtc, node.ModifiedBy, UserName(ctx, node.ModifiedBy), views)
        {
            CurrentContentStatus = GetContentStatus(ctx, node),
            PermissionsSigned = ctx.Metadata.PermissionsSigned
        };
    }

    /// <summary>Decrypts version <c>--version</c> of <c>--vpath</c> into the file <c>--out</c>.</summary>
    public async Task ExportVersionAsync(CommandLine cli, VaultExecutionOptions? options = null)
    {
        CancellationToken cancellationToken = GetCancellationToken(options);
        await using IAsyncDisposable access = await AcquireReadAccessAsync(cli, cancellationToken);
        using VaultContext ctx = await LoadContextAsync(cli, cancellationToken);
        (VfsNode node, FileVersion version) = GetReadableVersion(ctx, cli, options);
        string outputPath = FullPath(cli.Need("out"));
        byte[] fileKey = ctx.Identity.UnwrapFileKey(version.KeySlots[ctx.ActorId]);
        try
        {
            await VaultObjectStorageService.ReadObjectToFileAsync(GetObjectFilePath(ctx.VaultPath, version.ObjectName), outputPath,
                version.ObjectBindingId, fileKey, version.Size, cancellationToken, null, options?.MaxDegreeOfParallelism, version.ObjectSha256);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(fileKey);
        }
        VaultOutput.Write($"Exported version {cli.Need("version")} of {node.Path} -> {outputPath}");
    }

    /// <summary>Decrypts version <c>--version</c> of <c>--vpath</c> into <paramref name="destination"/> (left open).</summary>
    public async Task ExportVersionToStreamAsync(CommandLine cli, Stream destination, VaultExecutionOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(destination);
        CancellationToken cancellationToken = GetCancellationToken(options);
        await using IAsyncDisposable access = await AcquireReadAccessAsync(cli, cancellationToken);
        using VaultContext ctx = await LoadContextAsync(cli, cancellationToken);
        (_, FileVersion version) = GetReadableVersion(ctx, cli, options);
        byte[] fileKey = ctx.Identity.UnwrapFileKey(version.KeySlots[ctx.ActorId]);
        try
        {
            await VaultObjectStorageService.ReadObjectToStreamAsync(GetObjectFilePath(ctx.VaultPath, version.ObjectName), destination,
                version.ObjectBindingId, fileKey, version.Size, cancellationToken, null, options?.MaxDegreeOfParallelism, version.ObjectSha256);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(fileKey);
        }
    }

    /// <summary>
    /// Makes version <c>--version</c> the current content again, as a new version under a fresh file key for
    /// today's readers; the current content is kept as an earlier version. Needs the write right on the
    /// file and the ability to read that version.
    /// </summary>
    public async Task RestoreVersionAsync(CommandLine cli, VaultExecutionOptions? options = null)
    {
        CancellationToken cancellationToken = GetCancellationToken(options);
        await using IAsyncDisposable access = await AcquireWriteAccessAsync(cli, cancellationToken);
        using VaultContext ctx = await LoadContextAsync(cli, cancellationToken);
        (VfsNode node, FileVersion version) = GetReadableVersion(ctx, cli, options);
        EnsureRight(ctx, node.Path, "write");

        ISet<string> orphans = ctx.ObjectsToDeleteAfterCommit;
        string objectName = NewObjectName();
        string bindingId = VaultObjectStorageService.CreateBindingId();
        byte[] versionKey = ctx.Identity.UnwrapFileKey(version.KeySlots[ctx.ActorId]);
        byte[] newKey = CryptoService.RandomBytes(32);
        try
        {
            Dictionary<string, KeySlot> slots = RewrapSlotsWithNewKey(ctx, node, newKey);
            string sha256 = await VaultObjectStorageService.CopyObjectAsync(GetObjectFilePath(ctx.VaultPath, version.ObjectName), GetObjectFilePath(ctx.VaultPath, objectName),
                version.ObjectBindingId, bindingId, node.Path, version.Size, versionKey, newKey, ctx.Metadata.ContentCompression, cancellationToken,
                (_, _) => { }, options?.MaxDegreeOfParallelism, version.ObjectSha256);
            ArchiveCurrentVersion(ctx, node, orphans, always: true);
            node.KeySlots = slots;
            node.ObjectName = objectName;
            node.ObjectBindingId = bindingId;
            node.Size = version.Size;
            node.ModifiedUtc = node.WrittenUtc = UtcNow.ToString("O");
            // Restoring is writing: the restoring user signs the restored content as its writer.
            SignContent(ctx, node, sha256);
            AddJournal(ctx, "restore-version", node.Path, new { type = "restore-version", path = node.Path, version = version.ModifiedUtc, objectName, size = version.Size });
            await SaveIndexAsync(ctx, CancellationToken.None);
        }
        catch when (!ctx.StateCommitted)
        {
            TryDeleteUncommittedObject(ctx.VaultPath, objectName);
            throw;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(versionKey);
            CryptographicOperations.ZeroMemory(newKey);
        }
        VaultOutput.Write($"Restored version {cli.Need("version")} of {node.Path} (from {version.ModifiedUtc}).");
    }

    /// <summary>Deletes version <c>--version</c> of <c>--vpath</c> for good. Needs the delete right on the file.</summary>
    public async Task DeleteVersionAsync(CommandLine cli, VaultExecutionOptions? options = null)
    {
        CancellationToken cancellationToken = GetCancellationToken(options);
        await using IAsyncDisposable access = await AcquireWriteAccessAsync(cli, cancellationToken);
        using VaultContext ctx = await LoadContextAsync(cli, cancellationToken);
        VfsNode node = GetExistingFile(ctx, VfsPath.Normalize(cli.Need("vpath")));
        EnsureRight(ctx, node.Path, "delete");
        FileHistory history = ctx.Index.History.Get(node.Id) ?? throw new InvalidOperationException("The file has no earlier versions.");
        int index = VersionIndex(history, cli);
        FileVersion version = history.Versions[index];
        history.Versions.RemoveAt(index);
        SetOrRemoveHistory(ctx, history);
        AddJournal(ctx, "delete-version", node.Path, new { type = "delete-version", path = node.Path, version = version.ModifiedUtc });
        ctx.ObjectsToDeleteAfterCommit.Add(version.ObjectName);
        await SaveIndexAsync(ctx, cancellationToken);
        VaultOutput.Write($"Deleted version {cli.Need("version")} of {node.Path}.");
    }

    private static (VfsNode Node, FileVersion Version) GetReadableVersion(VaultContext ctx, CommandLine cli, VaultExecutionOptions? options)
    {
        VfsNode node = GetExistingFile(ctx, VfsPath.Normalize(cli.Need("vpath")));
        EnsureRight(ctx, node.Path, "read");
        FileHistory history = ctx.Index.History.Get(node.Id) ?? throw new InvalidOperationException("The file has no earlier versions.");
        FileVersion version = history.Versions[VersionIndex(history, cli)];
        if (!version.KeySlots.ContainsKey(ctx.ActorId))
            throw new UnauthorizedAccessException("This version was not readable for your key when it was written.");
        EnsureTrustedVersion(ctx, node, version, AllowUnverified(cli, options));
        return (node, version);
    }

    /// <summary><c>--version N</c>: 1 is the version before the current content, 2 the one before that …</summary>
    private static int VersionIndex(FileHistory history, CommandLine cli)
    {
        if (!int.TryParse(cli.Need("version"), out int number) || number < 1 || number > history.Versions.Count)
            throw new ArgumentException($"--version must be between 1 and {history.Versions.Count}.");
        return history.Versions.Count - number;
    }

    private static VfsNode GetExistingFile(VaultContext ctx, string path)
    {
        VfsNode node = GetExistingNode(ctx.Index, path);
        return node.Type == "file" ? node : throw new InvalidOperationException("Virtual path is not a file: " + path);
    }

    private static string? UserName(VaultContext ctx, string? userId) =>
        userId is not null && ctx.Index.Users.TryGetValue(userId, out UserEntry? user) ? user.Name : null;
}
