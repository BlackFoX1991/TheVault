using System.Globalization;
namespace TheVault.Services;

/// <summary>
/// Backups. Copying and checking need no password (<see cref="VaultBackupService"/>); restoring and the deep
/// check open the restored vault with the user's password and key.
/// </summary>
public sealed partial class VaultService
{
    private const string RestoreBackupAction = "restore-backup";

    /// <summary>CLI <c>backup --path &lt;vault&gt; --to &lt;target&gt; [--full]</c>; needs no password. <c>--full</c>
    /// reads every vault file and every stored copy again instead of trusting the previous backup.</summary>
    public void Backup(CommandLine cli)
    {
        VaultBackupResult result = VaultBackupService.BackupAsync(FullPath(cli.Need("path")), FullPath(cli.Need("to")), fullCheck: cli.Flag("full"))
            .GetAwaiter().GetResult();
        VaultOutput.Write($"Backup {result.Set.Id} written to {result.Folder}: {result.FilesAdded} new file(s), {FormatBackupBytes(result.BytesAdded)} added.");
        if (result.RemovedSets.Count > 0)
            VaultOutput.Write($"Removed {result.RemovedSets.Count} older backup(s): {string.Join(", ", result.RemovedSets)}");
    }

    /// <summary>CLI <c>backup-list --from &lt;target&gt; [--vault-id &lt;id&gt;]</c>.</summary>
    public void BackupList(CommandLine cli)
    {
        string target = FullPath(cli.Need("from"));
        IReadOnlyList<string> vaults = cli.Get("vault-id") is string vaultId ? [vaultId] : VaultBackupService.ListVaults(target);
        if (vaults.Count == 0)
        {
            VaultOutput.Write("No vault backups found under " + target);
            return;
        }
        foreach (string id in vaults)
        {
            VaultOutput.Write("Vault " + id + ":");
            foreach (VaultBackupSet set in VaultBackupService.ListAsync(target, id).GetAwaiter().GetResult())
            {
                VaultOutput.Write($"  {set.Id}  {set.CreatedUtc.ToLocalTime():yyyy-MM-dd HH:mm}  {set.Machine,-15}  {set.FileCount,6} file(s)  " +
                    $"{FormatBackupBytes(set.TotalBytes),10}  +{FormatBackupBytes(set.AddedBytes)}" +
                    (set.Generation is { } generation ? $"  generation {generation.ToString(CultureInfo.InvariantCulture)}" : string.Empty));
            }
        }
    }

    /// <summary>CLI <c>backup-verify --from &lt;target&gt; [--set &lt;id&gt;] [--deep --pass …]</c>.</summary>
    public void BackupVerify(CommandLine cli)
    {
        VaultBackupVerification result = VerifyBackupAsync(cli).GetAwaiter().GetResult();
        foreach (string problem in result.Problems)
            VaultOutput.Write(problem);
        if (!result.IsValid)
            throw new InvalidDataException($"Backup {result.Set.Id} is damaged: {result.Problems.Count} problem(s).");
        VaultOutput.Write($"Backup {result.Set.Id} OK: {result.FilesChecked} file(s) present and unchanged." +
            (result.Deep is { } deep ? $" The restored vault verifies: {deep.FilesAuthenticated} file(s) authenticated." : string.Empty));
    }

    /// <summary>
    /// Checks a backup: every file present and unchanged. With <c>--deep</c> it is also restored into a
    /// temporary folder and verified there with the password and key, without using the user's anchor.
    /// </summary>
    public async Task<VaultBackupVerification> VerifyBackupAsync(CommandLine cli, IProgress<VaultOperationProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        string target = FullPath(cli.Need("from"));
        string? vaultId = cli.Get("vault-id");
        if (!cli.Flag("deep"))
            return await VaultBackupService.VerifyAsync(target, vaultId, cli.Get("set"), progress, cancellationToken);

        string temp = Path.Combine(Path.GetTempPath(), "TheVault-backup-check-" + Guid.NewGuid().ToString("N"));
        VaultBackupVerification? result = null;
        try
        {
            string restored = Path.Combine(temp, "vault");
            result = await VaultBackupService.VerifyAndMaterializeAsync(target, vaultId, cli.Get("set"), restored, progress, cancellationToken);
            if (!result.IsValid)
                return result;
            string? keyPath = cli.Get("key") is string key ? FullPath(key) : null;
            if (keyPath is not null && cli.Get("path") is { } sourceVault)
            {
                string recoveredKey = RelocateBackupKey(keyPath, FullPath(sourceVault), restored);
                if (File.Exists(recoveredKey))
                    keyPath = recoveredKey;
            }
            using VaultOutput.WarningCollector warnings = VaultOutput.CollectWarnings();
            VaultVerificationReport report = await QuietlyAsync(() =>
                VerifyStateAsync(RestoredVaultCli("verify", cli, restored, keyPath), cancellationToken, maxWorkers: null, useRollbackAnchor: false));
            return result with { Deep = report with { Warnings = warnings.ToList() } };
        }
        catch (Exception ex) when (ex is not OperationCanceledException && result is not null)
        {
            return result with { Problems = [.. result.Problems, "The vault restored from this backup does not verify: " + ex.Message] };
        }
        finally
        {
            TryDeleteDirectory(temp);
        }
    }

    /// <summary>CLI <c>backup-restore --from &lt;target&gt; [--set &lt;id&gt;] --to &lt;folder&gt; --pass …</c>.</summary>
    public void BackupRestore(CommandLine cli)
    {
        VaultBackupRestoreResult result = RestoreBackupAsync(cli).GetAwaiter().GetResult();
        VaultOutput.Write($"Backup {result.Set.Id} of {result.Set.CreatedUtc.ToLocalTime():yyyy-MM-dd HH:mm} restored to {result.VaultPath}; " +
            $"{result.Report.FilesAuthenticated} file(s) authenticated.");
    }

    /// <summary>
    /// Verifies and signs the restore in a staging folder on the destination volume. The user's portable
    /// anchor is updated only after the verified vault has been published to the requested folder.
    /// </summary>
    public async Task<VaultBackupRestoreResult> RestoreBackupAsync(CommandLine cli, IProgress<VaultOperationProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        string target = FullPath(cli.Need("from"));
        string destination = FullPath(cli.Need("to"));
        cli.Need("pass");
        string? vaultId = cli.Get("vault-id");
        VaultBackupService.EnsureOutsideBackup(target, vaultId, destination);
        bool existing = Directory.Exists(destination);
        if (File.Exists(destination) || (existing && Directory.EnumerateFileSystemEntries(destination).Any()))
            throw new InvalidOperationException("A backup can only be restored into a new or empty folder: " + destination);

        string stageParent = existing ? destination : Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(destination))
            ?? throw new InvalidOperationException("A backup cannot be restored into a file-system root.");
        string stage = Path.Combine(stageParent, ".thevault-restore-" + Guid.NewGuid().ToString("N"));
        string keyPath = FullPath(GetKeyPath(cli, destination));
        string stageKey = RelocateBackupKey(keyPath, destination, stage);
        CommandLine vault = RestoredVaultCli(RestoreBackupAction, cli, stage, stageKey);
        VaultContext? restored = null;
        using VaultOutput.WarningCollector warnings = VaultOutput.CollectWarnings();
        try
        {
            VaultBackupSet set = await VaultBackupService.MaterializeAsync(target, vaultId, cli.Get("set"), stage, progress, cancellationToken);
            VaultVerificationReport report;
            await using (IAsyncDisposable access = await AcquireWriteAccessAsync(vault, cancellationToken))
            {
                VaultVerificationReport content;
                using (VaultContext snapshot = await LoadContextAsync(vault, cancellationToken, useRollbackAnchor: false))
                {
                    content = await QuietlyAsync(() => VerifyContextAsync(snapshot, cancellationToken));
                    RecordRestore(snapshot, set);
                    await SaveIndexAsync(snapshot, cancellationToken);
                }

                // The restore commit changed the state and the journal, not the file objects (beyond deleting
                // ones nothing referred to): check the committed state again, the objects for presence only.
                restored = await LoadContextAsync(vault, cancellationToken, useRollbackAnchor: false);
                VaultVerificationReport state = await QuietlyAsync(() => VerifyContextAsync(restored, cancellationToken, checkContent: false));
                report = state with
                {
                    FilesAuthenticated = content.FilesAuthenticated,
                    FilesPresenceOnly = content.FilesPresenceOnly,
                    VersionsAuthenticated = content.VersionsAuthenticated
                };
            }

            cancellationToken.ThrowIfCancellationRequested();
            File.Delete(Path.Combine(stage, ".lock"));
            if (existing)
                PublishIntoEmptyFolder(stage, destination);
            else
                Directory.Move(stage, Path.TrimEndingDirectorySeparator(destination));

            if (!await VaultAnchorStore.TryRecordAsync(keyPath, restored.VaultKey, restored.Metadata))
                VaultOutput.Warn("The vault was restored, but the rollback anchor could not be updated next to " + keyPath);
            return new VaultBackupRestoreResult(set, destination, report with { Warnings = warnings.ToList() });
        }
        finally
        {
            restored?.Dispose();
            TryDeleteDirectory(stage);
        }
    }

    /// <summary>Runs <paramref name="action"/> without its status lines; warnings are passed on.</summary>
    private static async Task<T> QuietlyAsync<T>(Func<Task<T>> action)
    {
        var lines = new List<string>();
        T result;
        using (VaultOutput.Redirect(lines.Add))
            result = await action();
        foreach (string warning in lines.Where(line => line.StartsWith("WARNING: ", StringComparison.Ordinal)))
            VaultOutput.Write(warning);
        return result;
    }

    /// <summary>Marks the restored vault: who restored which backup when (metadata and a signed journal
    /// entry), and a new line of states, so its anti-rollback anchor is kept apart from the original's.</summary>
    private static void RecordRestore(VaultContext ctx, VaultBackupSet set)
    {
        string now = UtcNow.ToString("O");
        string? sourceLineage = ctx.Metadata.Lineage;
        ctx.Metadata.Lineage = Guid.NewGuid().ToString("N");
        ctx.Metadata.LastRestore = new VaultRestoreInfo
        {
            BackupId = set.Id,
            BackupUtc = set.CreatedUtc.ToString("O"),
            RestoredUtc = now,
            RestoredBy = ctx.ActorId,
            RestoredByName = UserName(ctx, ctx.ActorId),
            SourceGeneration = ctx.Metadata.Generation,
            SourceLineage = sourceLineage
        };
        AddJournal(ctx, RestoreBackupAction, "/", new { type = RestoreBackupAction, backup = set.Id, backupUtc = set.CreatedUtc.ToString("O"), machine = set.Machine });
    }

    private static string RelocateBackupKey(string keyPath, string from, string to)
    {
        string relative = Path.GetRelativePath(from, keyPath);
        return Path.IsPathRooted(relative) || relative == ".." || relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal)
            ? keyPath : Path.Combine(to, relative);
    }

    /// <summary>A command line for the restored vault: its path and key plus the caller's credentials.</summary>
    private static CommandLine RestoredVaultCli(string command, CommandLine cli, string vaultPath, string? keyPath)
    {
        var options = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["path"] = vaultPath };
        if (keyPath is not null)
            options["key"] = keyPath;
        foreach (string name in new[] { "pass", "key-pass", "allow-unencrypted-key" })
        {
            if (cli.Options.TryGetValue(name, out string? value))
                options[name] = value;
        }
        return CommandLine.From(command, options);
    }

    internal static string FormatBackupBytes(long bytes) => bytes switch
    {
        >= 1L << 30 => (bytes / (double)(1L << 30)).ToString("0.0 GB", System.Globalization.CultureInfo.InvariantCulture),
        >= 1L << 20 => (bytes / (double)(1L << 20)).ToString("0.0 MB", System.Globalization.CultureInfo.InvariantCulture),
        >= 1L << 10 => (bytes / 1024d).ToString("0.0 KB", System.Globalization.CultureInfo.InvariantCulture),
        _ => bytes + " B"
    };

    private static void TryDeleteDirectory(string path)
    {
        try
        {
            if (Directory.Exists(path))
                Directory.Delete(path, recursive: true);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    private static void PublishIntoEmptyFolder(string stage, string destination)
    {
        if (Directory.EnumerateFileSystemEntries(destination).Any(path => !string.Equals(path, stage, StringComparison.Ordinal)))
            throw new InvalidOperationException("The restore destination is no longer empty: " + destination);

        var directories = new List<string>();
        var files = new List<string>();
        string metadata = Path.Combine(stage, "vault.json");
        try
        {
            foreach (string folder in Directory.GetDirectories(stage, "*", SearchOption.AllDirectories).OrderBy(path => path.Length))
            {
                string path = Path.Combine(destination, Path.GetRelativePath(stage, folder));
                if (Directory.Exists(path))
                    throw new IOException("The restore destination already contains " + path);
                Directory.CreateDirectory(path);
                directories.Add(path);
            }
            foreach (string file in Directory.GetFiles(stage, "*", SearchOption.AllDirectories))
            {
                if (string.Equals(file, metadata, StringComparison.Ordinal))
                    continue;
                string path = Path.Combine(destination, Path.GetRelativePath(stage, file));
                File.Move(file, path);
                files.Add(path);
            }
            File.Move(metadata, Path.Combine(destination, "vault.json"));
        }
        catch
        {
            foreach (string path in files)
            {
                try { File.Delete(path); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            }
            foreach (string path in directories.AsEnumerable().Reverse())
            {
                try { Directory.Delete(path); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            }
            throw;
        }
    }
}
