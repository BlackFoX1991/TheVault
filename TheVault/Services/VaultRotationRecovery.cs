namespace TheVault.Services;

/// <summary>
/// Crash-safety for the vault-password rotation, which rewrites several files (metadata, index, every
/// segment, journal) non-atomically. Before the rewrite we snapshot exactly those files into a
/// <c>.rotatebak</c> folder inside the vault and drop a marker; on success the snapshot is discarded,
/// on failure (or on the next open after a crash) the snapshot is rolled back so the vault opens with
/// the old password again. Everything lives inside the vault folder, so portability is preserved.
/// </summary>
internal static class VaultRotationRecovery
{
    private const string BackupDirName = ".rotatebak";
    private const string MarkerName = "rotation.marker";

    private static string BackupDir(string vaultPath) => Path.Combine(vaultPath, BackupDirName);

    private static string MarkerPath(string vaultPath) => Path.Combine(BackupDir(vaultPath), MarkerName);

    /// <summary>The vault-key-encrypted state files (relative paths) that a rotation rewrites.</summary>
    private static IEnumerable<string> StateFiles(string vaultPath)
    {
        yield return "vault.json";
        yield return "index.enc";
        yield return Path.Combine("journal", "journal.log");

        string segments = Path.Combine(vaultPath, "segments");
        if (Directory.Exists(segments))
        {
            foreach (string file in Directory.EnumerateFiles(segments, "*.seg"))
            {
                yield return Path.Combine("segments", Path.GetFileName(file));
            }
        }
    }

    /// <summary>Snapshots the current state files and writes the marker. After this returns, a crash is
    /// recoverable via <see cref="RecoverIfNeeded"/>.</summary>
    public static void Backup(string vaultPath)
    {
        string backupDir = BackupDir(vaultPath);
        if (Directory.Exists(backupDir))
        {
            Directory.Delete(backupDir, recursive: true);
        }

        Directory.CreateDirectory(backupDir);
        foreach (string relative in StateFiles(vaultPath))
        {
            string source = Path.Combine(vaultPath, relative);
            if (!File.Exists(source))
            {
                continue;
            }

            string destination = Path.Combine(backupDir, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            File.Copy(source, destination, overwrite: true);
        }

        // The marker is written last: its presence means "snapshot complete, rotation may be in flight".
        File.WriteAllText(MarkerPath(vaultPath), DateTimeOffset.UtcNow.ToString("O"), Encoding.UTF8);
    }

    /// <summary>Discards the snapshot after a successful rotation.</summary>
    public static void Commit(string vaultPath)
    {
        string backupDir = BackupDir(vaultPath);
        if (Directory.Exists(backupDir))
        {
            Directory.Delete(backupDir, recursive: true);
        }
    }

    /// <summary>Rolls the canonical state files back to the snapshot, then discards it.</summary>
    public static void Restore(string vaultPath)
    {
        string backupDir = BackupDir(vaultPath);
        if (!Directory.Exists(backupDir))
        {
            return;
        }

        foreach (string source in Directory.EnumerateFiles(backupDir, "*", SearchOption.AllDirectories))
        {
            string relative = Path.GetRelativePath(backupDir, source);
            if (string.Equals(relative, MarkerName, StringComparison.Ordinal))
            {
                continue;
            }

            string destination = Path.Combine(vaultPath, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            File.Copy(source, destination, overwrite: true);
        }

        Directory.Delete(backupDir, recursive: true);
    }

    /// <summary>
    /// Called on every open. If a snapshot with a marker is present, a previous rotation was interrupted
    /// and is rolled back. A snapshot without a marker means the crash happened during the snapshot
    /// itself (canonical files untouched), so it is simply discarded.
    /// </summary>
    public static void RecoverIfNeeded(string vaultPath)
    {
        string backupDir = BackupDir(vaultPath);
        if (!Directory.Exists(backupDir))
        {
            return;
        }

        if (File.Exists(MarkerPath(vaultPath)))
        {
            Restore(vaultPath);
        }
        else
        {
            Directory.Delete(backupDir, recursive: true);
        }
    }
}
