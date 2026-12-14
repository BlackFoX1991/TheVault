using System.Globalization;
namespace TheVault.Services;

/// <summary>
/// Backups. Copying and checking need no password (<see cref="VaultBackupService"/>); restoring and the deep
/// check open the restored vault with the user's password and key.
/// </summary>
public sealed partial class VaultService
{
    private const string RestoreBackupAction = "restore-backup";

    /// <summary>CLI <c>backup --path &lt;vault&gt; --to &lt;target&gt;</c>; needs no password.</summary>
    public void Backup(CommandLine cli)
    {
        VaultBackupResult result = VaultBackupService.BackupAsync(FullPath(cli.Need("path")), FullPath(cli.Need("to"))).GetAwaiter().GetResult();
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
    /// temporary folder and verified there with the password and key; the key is copied for that, so the
    /// check leaves the user's anti-rollback anchor alone.
    /// </summary>
    public async Task<VaultBackupVerification> VerifyBackupAsync(CommandLine cli, IProgress<VaultOperationProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        string target = FullPath(cli.Need("from"));
        string? vaultId = cli.Get("vault-id");
        VaultBackupVerification result = await VaultBackupService.VerifyAsync(target, vaultId, cli.Get("set"), progress, cancellationToken);
        if (!cli.Flag("deep") || !result.IsValid)
            return result;

        string temp = Path.Combine(Path.GetTempPath(), "TheVault-backup-check-" + Guid.NewGuid().ToString("N"));
        try
        {
            string restored = Path.Combine(temp, "vault");
            await VaultBackupService.MaterializeAsync(target, vaultId, result.Set.Id, restored, progress, cancellationToken);
            string keyPath = cli.Get("key") is string key ? FullPath(key) : Path.Combine(restored, "keys", "owner.key.json");
            string keyCopy = Path.Combine(temp, "key", Path.GetFileName(keyPath));
            Directory.CreateDirectory(Path.GetDirectoryName(keyCopy)!);
            File.Copy(keyPath, keyCopy);
            VaultVerificationReport report = await QuietlyAsync(() => VerifyReportAsync(RestoredVaultCli("verify", cli, restored, keyCopy), cancellationToken));
            return result with { Deep = report };
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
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
    /// Restores a backup into a new or empty folder (<c>--to</c>) and opens it with the restoring user's
    /// password and key: re-trusts it in that user's anti-rollback anchor (a restore goes back in time on
    /// purpose), records a signed <c>restore-backup</c> entry and verifies the vault. When the vault cannot
    /// be opened with these credentials, the restored files are removed again. Other users are told about
    /// the restore when their anchor reports the older state.
    /// </summary>
    public async Task<VaultBackupRestoreResult> RestoreBackupAsync(CommandLine cli, IProgress<VaultOperationProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        string target = FullPath(cli.Need("from"));
        string destination = FullPath(cli.Need("to"));
        cli.Need("pass");
        bool created = !Directory.Exists(destination);
        VaultBackupSet set = await VaultBackupService.MaterializeAsync(target, cli.Get("vault-id"), cli.Get("set"), destination, progress, cancellationToken);
        CommandLine vault = RestoredVaultCli(RestoreBackupAction, cli, destination, cli.Get("key") is string key ? FullPath(key) : null);
        try
        {
            await QuietlyAsync(async () =>
            {
                await ResetAnchorAsync(vault, cancellationToken);
                return true;
            });
        }
        catch
        {
            if (created)
                TryDeleteDirectory(destination);
            else
                TryClearDirectory(destination);
            throw;
        }

        await RecordRestoreAsync(vault, set, cancellationToken);
        VaultVerificationReport report = await QuietlyAsync(() => VerifyReportAsync(vault, cancellationToken));
        return new VaultBackupRestoreResult(set, destination, report);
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

    private async Task RecordRestoreAsync(CommandLine cli, VaultBackupSet set, CancellationToken cancellationToken)
    {
        await using IAsyncDisposable access = await AcquireWriteAccessAsync(cli, cancellationToken);
        using VaultContext ctx = await LoadContextAsync(cli, cancellationToken);
        string now = UtcNow.ToString("O");
        ctx.Metadata.LastRestore = new VaultRestoreInfo
        {
            BackupId = set.Id,
            BackupUtc = set.CreatedUtc.ToString("O"),
            RestoredUtc = now,
            RestoredBy = ctx.ActorId,
            RestoredByName = UserName(ctx, ctx.ActorId)
        };
        AddJournal(ctx, RestoreBackupAction, "/", new { type = RestoreBackupAction, backup = set.Id, backupUtc = set.CreatedUtc.ToString("O"), machine = set.Machine });
        await SaveIndexAsync(ctx, CancellationToken.None);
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

    private static void TryClearDirectory(string path)
    {
        try
        {
            foreach (string entry in Directory.EnumerateFileSystemEntries(path).ToList())
            {
                if (Directory.Exists(entry))
                    Directory.Delete(entry, recursive: true);
                else
                    File.Delete(entry);
            }
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}
