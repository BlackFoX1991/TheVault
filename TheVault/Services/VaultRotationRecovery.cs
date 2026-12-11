namespace TheVault.Services;

/// <summary>
/// Legacy (layout 1): since v0.9 a password rotation commits atomically through the metadata and never
/// creates a snapshot. This class remains so that a rotation which v0.8 left interrupted is still rolled
/// back on the next open.
///
/// <para>v0.8 rotated the vault password by rewriting several files (metadata, index, every segment,
/// journal) non-atomically. Before the rewrite it snapshotted exactly those files into a
/// <c>.rotatebak</c> folder inside the vault and dropped a marker; on success the snapshot was
/// discarded, on failure (or on the next open after a crash) it is rolled back so the vault opens with
/// the old password again.</para>
///
/// <para>The marker is the single source of truth: it is written (durably) only after every snapshot
/// file is durable, and it is deleted first when the snapshot is discarded or consumed. A crash at any
/// point therefore leaves either "marker + complete snapshot" or "no marker", never a marker next to a
/// partially deleted snapshot. Callers must hold the vault's write lock.</para>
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

    /// <summary>
    /// Whether a restore may write <paramref name="relative"/> back into the vault. Only the files a
    /// rotation rewrites qualify; anything else found in the snapshot folder (keys, anchors, arbitrary
    /// paths planted there) is ignored, because the snapshot is read before any authentication.
    /// </summary>
    internal static bool IsRestorableStateFile(string relative)
    {
        string normalized = relative.Replace('\\', '/');
        if (normalized is "vault.json" or "index.enc" or "journal/journal.log")
        {
            return true;
        }

        if (!normalized.StartsWith("segments/", StringComparison.Ordinal) || !normalized.EndsWith(".seg", StringComparison.Ordinal))
        {
            return false;
        }

        // Layout-1 segment file names are the lowercase hex SHA-256 of the directory path.
        string name = normalized["segments/".Length..^".seg".Length];
        return name.Length == 64 && name.All(char.IsAsciiHexDigitLower);
    }

    /// <summary>Whether an interrupted rotation is waiting to be rolled back (cheap, lock-free probe).</summary>
    public static bool HasPendingRecovery(string vaultPath)
    {
        return Directory.Exists(BackupDir(vaultPath));
    }

    /// <summary>Snapshots the current state files and writes the marker. After this returns, a crash is
    /// recoverable via <see cref="RecoverIfNeeded"/>.</summary>
    public static void Backup(string vaultPath)
    {
        string backupDir = BackupDir(vaultPath);
        if (Directory.Exists(backupDir))
        {
            DeleteSnapshot(vaultPath);
        }

        Directory.CreateDirectory(backupDir);
        foreach (string relative in StateFiles(vaultPath))
        {
            string source = Path.Combine(vaultPath, relative);
            if (!File.Exists(source))
            {
                continue;
            }

            AtomicFile.CopyDurable(source, Path.Combine(backupDir, relative));
        }

        // The marker is written last and durably: its presence means "snapshot complete, rotation may be in flight".
        AtomicFile.WriteAllText(MarkerPath(vaultPath), DateTimeOffset.UtcNow.ToString("O"), Encoding.UTF8);
    }

    /// <summary>Discards the snapshot after a successful rotation.</summary>
    public static void Commit(string vaultPath)
    {
        DeleteSnapshot(vaultPath);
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
            if (!IsRestorableStateFile(relative))
            {
                continue;
            }

            AtomicFile.CopyDurable(source, Path.Combine(vaultPath, relative));
        }

        // Only once every file is durably restored does the snapshot stop being authoritative.
        DeleteSnapshot(vaultPath);
    }

    /// <summary>
    /// Called on open (under the write lock). If a snapshot with a marker is present, a previous rotation
    /// was interrupted and is rolled back. A snapshot without a marker means the crash happened while the
    /// snapshot was being taken or discarded (canonical files consistent), so it is simply removed.
    /// </summary>
    public static void RecoverIfNeeded(string vaultPath)
    {
        if (!HasPendingRecovery(vaultPath))
        {
            return;
        }

        if (File.Exists(MarkerPath(vaultPath)))
        {
            Restore(vaultPath);
        }
        else
        {
            Directory.Delete(BackupDir(vaultPath), recursive: true);
        }
    }

    /// <summary>Deletes the marker FIRST (the commit point of discarding the snapshot), then the rest.</summary>
    private static void DeleteSnapshot(string vaultPath)
    {
        string marker = MarkerPath(vaultPath);
        if (File.Exists(marker))
        {
            File.Delete(marker);
        }

        string backupDir = BackupDir(vaultPath);
        if (Directory.Exists(backupDir))
        {
            Directory.Delete(backupDir, recursive: true);
        }
    }
}
