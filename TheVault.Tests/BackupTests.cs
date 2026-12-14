using System.Security.Cryptography;
using System.Text;
using TheVault.Api;
using TheVault.Cli;
using TheVault.Models;
using TheVault.Services;
using Xunit;

namespace TheVault.Tests;

/// <summary>
/// Backups copy the encrypted vault files without a password, incrementally, and thin out older backups.
/// Restoring goes into a new folder only, checks every file and records a signed journal entry.
/// </summary>
public sealed class BackupTests
{
    private const string NewPassword = "a brand new vault password";

    private static readonly VaultToolkit Toolkit = new();

    private static async Task<TestVault> CreateAsync()
    {
        TestVault vault = await TestVault.CreateInitializedAsync();
        await vault.RunAsync("mkdir", ("vpath", "/root/docs"));
        await vault.ImportTextAsync("/root/docs/a.txt", "alpha");
        return vault;
    }

    private static string Target(TestVault vault) => Path.Combine(vault.Root, "backups");

    private static string StoreFolder(TestVault vault) =>
        Path.Combine(Target(vault), VaultBackupService.RootFolderName, vault.ReadMetadata().VaultId, "store");

    private static int StoreCount(TestVault vault) => Directory.GetFiles(StoreFolder(vault), "*", SearchOption.AllDirectories).Length;

    [Fact]
    public async Task Backup_NeedsNoPassword_AndCopiesEveryEncryptedFile()
    {
        using TestVault vault = await CreateAsync();
        var service = new VaultService();
        var output = new List<string>();

        using (VaultOutput.Redirect(output.Add))
            service.Backup(CommandLine.From("backup", new Dictionary<string, string> { ["path"] = vault.VaultPath, ["to"] = Target(vault) }));

        VaultBackupSet set = Assert.Single(await Toolkit.ListBackupsAsync(Target(vault)));
        int vaultFiles = Directory.GetFiles(vault.VaultPath, "*", SearchOption.AllDirectories)
            .Count(file => !file.EndsWith(".anchors.json", StringComparison.Ordinal) && Path.GetFileName(file) != ".lock");
        Assert.Equal(vaultFiles, set.FileCount);
        Assert.Contains(output, line => line.StartsWith("Backup " + set.Id, StringComparison.Ordinal));
        // Nothing in the backup is readable without the key: the plain text appears nowhere.
        foreach (string file in Directory.GetFiles(Target(vault), "*", SearchOption.AllDirectories))
            Assert.DoesNotContain("alpha", Encoding.UTF8.GetString(await File.ReadAllBytesAsync(file)), StringComparison.Ordinal);
    }

    [Fact]
    public async Task SecondBackup_StoresOnlyWhatChanged_AndAppendsToTheJournalCopy()
    {
        using TestVault vault = await CreateAsync();
        VaultBackupResult first = await Toolkit.BackupAsync(vault.VaultPath, Target(vault));
        int stored = StoreCount(vault);
        string journalCopy = Assert.Single(Directory.GetFiles(Path.Combine(first.Folder, "journal")));
        long journalLength = new FileInfo(journalCopy).Length;

        await vault.ImportTextAsync("/root/docs/b.txt", "bravo");
        var clock = new ManualClock { Now = VaultService.UtcNow.AddMinutes(1) };
        VaultService.ClockOverride.Value = clock;
        VaultBackupResult second;
        try
        {
            second = await Toolkit.BackupAsync(vault.VaultPath, Target(vault));
        }
        finally
        {
            VaultService.ClockOverride.Value = null;
        }

        Assert.NotEqual(first.Set.Id, second.Set.Id);
        Assert.Equal(stored + second.FilesAdded, StoreCount(vault));
        Assert.True(second.FilesAdded < second.Set.FileCount / 2, $"{second.FilesAdded} of {second.Set.FileCount} files stored again");
        Assert.Equal(journalCopy, Assert.Single(Directory.GetFiles(Path.Combine(second.Folder, "journal"))));
        Assert.True(new FileInfo(journalCopy).Length > journalLength);
        Assert.True((await Toolkit.VerifyBackupAsync(Target(vault), setId: first.Set.Id)).IsValid);
        Assert.True((await Toolkit.VerifyBackupAsync(Target(vault))).IsValid);
    }

    [Fact]
    public async Task FullBackup_RechecksStoredObjectsAndJournalBeforePublishing()
    {
        using TestVault vault = await CreateAsync();
        VaultBackupResult first = await Toolkit.BackupAsync(vault.VaultPath, Target(vault));
        string source = Assert.Single(Directory.GetFiles(Path.Combine(vault.VaultPath, "objects")));
        string hash = Convert.ToHexStringLower(SHA256.HashData(await File.ReadAllBytesAsync(source)));
        string stored = Path.Combine(StoreFolder(vault), hash[..2], hash);
        string oldJournal = Assert.Single(Directory.GetFiles(Path.Combine(first.Folder, "journal")));
        await DamageFileAsync(stored);
        await DamageFileAsync(oldJournal);
        Assert.False((await Toolkit.VerifyBackupAsync(Target(vault), setId: first.Set.Id)).IsValid);

        await vault.ImportTextAsync("/root/docs/b.txt", "bravo");
        VaultBackupResult second = await Toolkit.BackupAsync(vault.VaultPath, Target(vault), fullCheck: true);

        Assert.Equal(await File.ReadAllBytesAsync(source), await File.ReadAllBytesAsync(stored));
        Assert.Equal(2, Directory.GetFiles(Path.Combine(second.Folder, "journal")).Length);
        Assert.True((await Toolkit.VerifyBackupAsync(Target(vault), setId: second.Set.Id)).IsValid);
        VaultBackupVerification firstCheck = await Toolkit.VerifyBackupAsync(Target(vault), setId: first.Set.Id);
        Assert.Contains("journal/", Assert.Single(firstCheck.Problems), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Backup_ExcludesUnrelatedFilesAndPlaintextKeys()
    {
        using TestVault vault = await CreateAsync();
        await File.WriteAllTextAsync(Path.Combine(vault.VaultPath, "notes.txt"), "unrelated plaintext");
        await File.WriteAllTextAsync(Path.Combine(vault.VaultPath, "objects", "unrelated.txt"), "unrelated plaintext");
        await File.WriteAllTextAsync(Path.Combine(vault.VaultPath, "keys", "raw.key.json"), "unencrypted key material");
        string unrelatedSidecar = Path.Combine(vault.VaultPath, "keys", "other.pub.pem");
        await File.WriteAllTextAsync(unrelatedSidecar, "unrelated plaintext");

        VaultBackupResult backup = await Toolkit.BackupAsync(vault.VaultPath, Target(vault));
        string staged = Path.Combine(vault.Root, "files");
        await VaultBackupService.MaterializeAsync(Target(vault), backup.Set.VaultId, backup.Set.Id, staged, null, default);

        Assert.False(File.Exists(Path.Combine(staged, "notes.txt")));
        Assert.False(File.Exists(Path.Combine(staged, "objects", "unrelated.txt")));
        Assert.Equal(["owner.key.json", "owner.key.pub.pem"], Directory.GetFiles(Path.Combine(staged, "keys"))
            .Select(Path.GetFileName).Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task CancelledBackup_LeavesThePreviousSetAvailable()
    {
        using TestVault vault = await CreateAsync();
        VaultBackupResult first = await Toolkit.BackupAsync(vault.VaultPath, Target(vault));
        await vault.ImportTextAsync("/root/docs/b.txt", "bravo");
        using var cancellation = new CancellationTokenSource();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Toolkit.BackupAsync(
            vault.VaultPath, Target(vault), new CancellingProgress(cancellation), cancellation.Token));

        Assert.Equal(first.Set.Id, Assert.Single(await Toolkit.ListBackupsAsync(Target(vault))).Id);
        Assert.True((await Toolkit.VerifyBackupAsync(Target(vault), setId: first.Set.Id)).IsValid);
    }

    [Fact]
    public async Task Generation_IsRecordedOnlyWhileTheVaultIsStillInTheKnownState()
    {
        using TestVault vault = await CreateAsync();
        using TheVault.Api.VaultClient client = vault.Client();
        VaultOverview overview = await client.GetOverviewAsync();
        VaultStateStamp stamp = Assert.IsType<VaultStateStamp>(overview.StateStamp);
        VaultBackupResult current = await Toolkit.BackupAsync(vault.VaultPath, Target(vault), knownState: stamp);
        Assert.Equal(overview.Generation, current.Set.Generation);

        // Changed elsewhere after the overview was read: the old generation must not be recorded.
        await vault.ImportTextAsync("/root/docs/later.txt", "later");
        VaultService.ClockOverride.Value = new ManualClock { Now = VaultService.UtcNow.AddMinutes(1) };
        try
        {
            VaultBackupResult stale = await Toolkit.BackupAsync(vault.VaultPath, Target(vault), knownState: stamp);
            Assert.Null(stale.Set.Generation);
            Assert.Null(Assert.Single(await Toolkit.ListBackupsAsync(Target(vault)), set => set.Id == stale.Set.Id).Generation);
        }
        finally
        {
            VaultService.ClockOverride.Value = null;
        }
    }

    [Fact]
    public async Task Restore_GivesTheSameVault_WithVersionsAndTrash_AndASignedEntry()
    {
        var clock = new ManualClock();
        VaultService.ClockOverride.Value = clock;
        try
        {
            using TestVault vault = await CreateAsync();
            clock.Advance(TimeSpan.FromMinutes(20));
            await vault.WriteTextAsync("/root/docs/a.txt", "alpha 2");
            await vault.ImportTextAsync("/root/docs/gone.txt", "deleted");
            await vault.RunAsync("delete", ("vpath", "/root/docs/gone.txt"));
            await Toolkit.BackupAsync(vault.VaultPath, Target(vault));
            string destination = Path.Combine(vault.Root, "restored");

            VaultBackupRestoreResult result = await Toolkit.RestoreBackupAsync(Target(vault), new VaultConnectionOptions(destination, TestVault.Password));

            Assert.True(result.Report.IsComplete);
            using VaultClient client = Toolkit.CreateClient(new VaultConnectionOptions(destination, TestVault.Password)) as VaultClient
                ?? throw new InvalidOperationException();
            Assert.Equal("alpha 2", Encoding.UTF8.GetString(await client.ReadFileBytesAsync("/root/docs/a.txt")));
            VaultFileHistoryView history = await client.GetHistoryAsync("/root/docs/a.txt");
            Assert.Single(history.Versions);
            Assert.Equal("/root/docs/gone.txt", Assert.Single(await client.GetTrashAsync()).OriginalPath);
            VaultJournalView journal = await client.GetJournalAsync();
            VaultJournalEntryView restore = Assert.Single(journal.Entries, entry => entry.Type == "restore-backup");
            Assert.True(restore.SignatureValid);
            Assert.True(journal.ChainValid);
            // The original vault is untouched.
            Assert.Equal("alpha 2", await vault.ReadTextAsync("/root/docs/a.txt"));
        }
        finally
        {
            VaultService.ClockOverride.Value = null;
        }
    }

    [Fact]
    public async Task Restore_RefusesAFolderThatIsNotEmpty()
    {
        using TestVault vault = await CreateAsync();
        await Toolkit.BackupAsync(vault.VaultPath, Target(vault));
        string destination = Path.Combine(vault.Root, "occupied");
        Directory.CreateDirectory(destination);
        await File.WriteAllTextAsync(Path.Combine(destination, "keep.txt"), "mine");

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Toolkit.RestoreBackupAsync(Target(vault), new VaultConnectionOptions(destination, TestVault.Password)));
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Toolkit.RestoreBackupAsync(Target(vault), new VaultConnectionOptions(vault.VaultPath, TestVault.Password)));

        Assert.Equal(["keep.txt"], Directory.GetFileSystemEntries(destination).Select(Path.GetFileName));
    }

    [Fact]
    public async Task Restore_WithTheWrongPassword_LeavesNoFilesBehind()
    {
        using TestVault vault = await CreateAsync();
        await Toolkit.BackupAsync(vault.VaultPath, Target(vault));
        string destination = Path.Combine(vault.Root, "restored");

        await Assert.ThrowsAnyAsync<Exception>(() =>
            Toolkit.RestoreBackupAsync(Target(vault), new VaultConnectionOptions(destination, "not the password")));

        Assert.False(Directory.Exists(destination));
    }

    [Fact]
    public async Task Restore_WithWrongExternalKeyPassword_LeavesTheAnchorAndEmptyDestinationAlone()
    {
        using TestVault vault = await CreateAsync();
        VaultBackupResult old = await Toolkit.BackupAsync(vault.VaultPath, Target(vault));
        await vault.ImportTextAsync("/root/docs/b.txt", "newer");
        string anchor = Path.Combine(vault.VaultPath, "keys", "owner.key.anchors.json");
        byte[] before = await File.ReadAllBytesAsync(anchor);
        string destination = Path.Combine(vault.Root, "empty-restore");
        Directory.CreateDirectory(destination);

        await Assert.ThrowsAnyAsync<KeyPasswordException>(() => Toolkit.RestoreBackupAsync(Target(vault),
            new VaultConnectionOptions(destination, vault.VaultPassword, vault.KeyPath, "incorrect key password"), setId: old.Set.Id));

        Assert.Empty(Directory.GetFileSystemEntries(destination));
        Assert.Equal(before, await File.ReadAllBytesAsync(anchor));
        await Toolkit.RestoreBackupAsync(Target(vault),
            new VaultConnectionOptions(destination, vault.VaultPassword, vault.KeyPath), setId: old.Set.Id);
        using var restored = new VaultClient(new VaultConnectionOptions(destination, vault.VaultPassword, vault.KeyPath));
        Assert.Equal("alpha", Encoding.UTF8.GetString(await restored.ReadFileBytesAsync("/root/docs/a.txt")));
        Assert.Contains((await restored.GetJournalAsync()).Entries, entry => entry.Type == "restore-backup" && entry.SignatureValid);
    }

    [Fact]
    public async Task Restore_WithDamagedVaultContentOrCancellation_DoesNotPublishOrChangeTheAnchor()
    {
        using TestVault vault = await CreateAsync();
        await DamageFileAsync(Assert.Single(Directory.GetFiles(Path.Combine(vault.VaultPath, "objects"))));
        VaultBackupResult backup = await Toolkit.BackupAsync(vault.VaultPath, Target(vault));
        Assert.True((await Toolkit.VerifyBackupAsync(Target(vault), setId: backup.Set.Id)).IsValid);
        string anchor = Path.Combine(vault.VaultPath, "keys", "owner.key.anchors.json");
        byte[] before = await File.ReadAllBytesAsync(anchor);
        string destination = Path.Combine(vault.Root, "restore");
        var connection = new VaultConnectionOptions(destination, vault.VaultPassword, vault.KeyPath);

        using var cancellation = new CancellationTokenSource();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Toolkit.RestoreBackupAsync(Target(vault), connection,
            setId: backup.Set.Id, progress: new CancellingProgress(cancellation), cancellationToken: cancellation.Token));
        await Assert.ThrowsAnyAsync<Exception>(() => Toolkit.RestoreBackupAsync(Target(vault), connection, setId: backup.Set.Id));

        Assert.False(Directory.Exists(destination));
        Assert.Empty(Directory.GetDirectories(vault.Root, ".thevault-restore-*"));
        Assert.Equal(before, await File.ReadAllBytesAsync(anchor));
    }

    private static async Task DamageFileAsync(string path)
    {
        byte[] bytes = await File.ReadAllBytesAsync(path);
        bytes[^1] ^= 1;
        await File.WriteAllBytesAsync(path, bytes);
    }

    private sealed class CancellingProgress(CancellationTokenSource cancellation) : IProgress<VaultOperationProgress>
    {
        public void Report(VaultOperationProgress value) => cancellation.Cancel();
    }

    [Fact]
    public async Task AfterAPasswordChange_EachBackupRestoresWithThePasswordOfItsTime()
    {
        using TestVault vault = await CreateAsync();
        VaultBackupResult before = await Toolkit.BackupAsync(vault.VaultPath, Target(vault));
        await vault.RunAsync("change-password", ("new-pass", NewPassword));
        var clock = new ManualClock { Now = VaultService.UtcNow.AddMinutes(1) };
        VaultService.ClockOverride.Value = clock;
        VaultBackupResult after;
        try
        {
            after = await Toolkit.BackupAsync(vault.VaultPath, Target(vault));
        }
        finally
        {
            VaultService.ClockOverride.Value = null;
        }

        // The rotation wrote the journal to a new file, so the backup started a second journal copy.
        Assert.Equal(2, Directory.GetFiles(Path.Combine(after.Folder, "journal")).Length);
        string old = Path.Combine(vault.Root, "old");
        string current = Path.Combine(vault.Root, "current");
        await Toolkit.RestoreBackupAsync(Target(vault), new VaultConnectionOptions(old, TestVault.Password, KeyPassword: TestVault.Password), setId: before.Set.Id);
        await Toolkit.RestoreBackupAsync(Target(vault), new VaultConnectionOptions(current, NewPassword, KeyPassword: TestVault.Password), setId: after.Set.Id);
        await Assert.ThrowsAnyAsync<Exception>(() => Toolkit.RestoreBackupAsync(Target(vault),
            new VaultConnectionOptions(Path.Combine(vault.Root, "wrong"), TestVault.Password, KeyPassword: TestVault.Password), setId: after.Set.Id));
    }

    [Fact]
    public async Task DamagedBackupFile_IsReported_AndNotRestored()
    {
        using TestVault vault = await CreateAsync();
        await Toolkit.BackupAsync(vault.VaultPath, Target(vault));
        string victim = Directory.GetFiles(StoreFolder(vault), "*", SearchOption.AllDirectories).OrderByDescending(file => new FileInfo(file).Length).First();
        byte[] bytes = await File.ReadAllBytesAsync(victim);
        bytes[bytes.Length / 2] ^= 1;
        await File.WriteAllBytesAsync(victim, bytes);

        VaultBackupVerification check = await Toolkit.VerifyBackupAsync(Target(vault));

        Assert.False(check.IsValid);
        Assert.StartsWith("Damaged: ", Assert.Single(check.Problems));
        string destination = Path.Combine(vault.Root, "restored");
        await Assert.ThrowsAsync<InvalidDataException>(() =>
            Toolkit.RestoreBackupAsync(Target(vault), new VaultConnectionOptions(destination, TestVault.Password)));
        Assert.False(Directory.Exists(destination));
    }

    [Fact]
    public async Task DeepCheck_VerifiesTheRestoredVault_WithoutTouchingTheAnchor()
    {
        using TestVault vault = await CreateAsync();
        await Toolkit.BackupAsync(vault.VaultPath, Target(vault));
        string anchor = Path.Combine(vault.VaultPath, "keys", "owner.key.anchors.json");
        byte[] anchorBefore = await File.ReadAllBytesAsync(anchor);

        VaultBackupVerification check = await Toolkit.VerifyBackupAsync(Target(vault),
            deepCheck: new VaultConnectionOptions(vault.VaultPath, TestVault.Password, vault.KeyPath, TestVault.Password));

        Assert.True(check.IsValid, string.Join("; ", check.Problems));
        Assert.NotNull(check.Deep);
        Assert.Equal(1, check.Deep!.FilesAuthenticated);
        Assert.Equal(anchorBefore, await File.ReadAllBytesAsync(anchor));
    }

    [Fact]
    public async Task OtherUsers_AreToldAboutTheRestore_WhenTheirAnchorSeesTheOlderState()
    {
        using TestVault vault = await CreateAsync();
        TestVault.UserKey bob = await vault.CreateUserKeyAsync("bob");
        await vault.RunAsync("grant", ("vpath", "/root/docs"), ("user-public", bob.PublicKeyPath), ("rights", "read,list"));
        VaultBackupResult backup = await Toolkit.BackupAsync(vault.VaultPath, Target(vault));
        await vault.WriteTextAsync("/root/docs/a.txt", "newer");
        await vault.ImportTextAsync("/root/docs/c.txt", "charlie");
        Assert.Equal("newer", await vault.ReadTextAsAsync(bob, "/root/docs/a.txt"));
        string destination = Path.Combine(vault.Root, "restored");
        await Toolkit.RestoreBackupAsync(Target(vault), new VaultConnectionOptions(destination, TestVault.Password));

        using VaultClient bobClient = Toolkit.CreateClient(new VaultConnectionOptions(destination, TestVault.Password, bob.KeyPath, bob.Password)) as VaultClient
            ?? throw new InvalidOperationException();
        InvalidDataException error = await Assert.ThrowsAsync<InvalidDataException>(() => bobClient.ReadFileBytesAsync("/root/docs/a.txt"));

        Assert.Contains("Rollback detected", error.Message);
        Assert.Contains("restored from the backup of", error.Message);
        Assert.Contains("restore-backup", error.Message);
        _ = backup;
    }

    [Fact]
    public async Task Backup_LetsAWriterWaitUntilItIsDone()
    {
        using TestVault vault = await CreateAsync();
        using var started = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var progress = new BlockingProgress(started, release);

        Task<VaultBackupResult> backup = Task.Run(() => Toolkit.BackupAsync(vault.VaultPath, Target(vault), progress));
        Assert.True(started.Wait(TimeSpan.FromSeconds(30)));
        Task write = Task.Run(() => vault.ImportTextAsync("/root/docs/late.txt", "late"));
        await Task.Delay(500);
        Assert.False(write.IsCompleted);
        release.Set();
        VaultBackupResult result = await backup;
        await write;

        // The backup holds the state before the write.
        string destination = Path.Combine(vault.Root, "restored");
        await Toolkit.RestoreBackupAsync(Target(vault), new VaultConnectionOptions(destination, TestVault.Password), setId: result.Set.Id);
        using VaultClient client = Toolkit.CreateClient(new VaultConnectionOptions(destination, TestVault.Password)) as VaultClient
            ?? throw new InvalidOperationException();
        Assert.DoesNotContain((await client.BrowseDirectoryAsync("/root/docs")).Entries, entry => entry.Name == "late.txt");
    }

    [Fact]
    public async Task Backup_RefusesATargetInsideTheVault()
    {
        using TestVault vault = await CreateAsync();

        await Assert.ThrowsAsync<InvalidOperationException>(() => Toolkit.BackupAsync(vault.VaultPath, Path.Combine(vault.VaultPath, "backups")));
    }

    [Fact]
    public async Task OlderBackups_AreThinnedOut_AndTheirFilesRemoved()
    {
        using TestVault vault = await CreateAsync();
        var clock = new ManualClock { Now = new DateTimeOffset(2027, 1, 2, 9, 0, 0, TimeSpan.Zero) };
        VaultService.ClockOverride.Value = clock;
        try
        {
            VaultBackupResult first = await Toolkit.BackupAsync(vault.VaultPath, Target(vault));
            await vault.ImportTextAsync("/root/docs/b.txt", "bravo");
            clock.Advance(TimeSpan.FromDays(1));
            VaultBackupResult second = await Toolkit.BackupAsync(vault.VaultPath, Target(vault));
            int storedBefore = StoreCount(vault);

            clock.Now = new DateTimeOffset(2027, 2, 20, 9, 0, 0, TimeSpan.Zero);
            VaultBackupResult third = await Toolkit.BackupAsync(vault.VaultPath, Target(vault));

            // Both January backups are older than five weeks: only the newest of that month stays.
            Assert.Equal([first.Set.Id], third.RemovedSets);
            Assert.Equal([second.Set.Id, third.Set.Id], (await Toolkit.ListBackupsAsync(Target(vault))).Select(set => set.Id));
            Assert.True(StoreCount(vault) < storedBefore + third.FilesAdded);
            Assert.True((await Toolkit.VerifyBackupAsync(Target(vault), setId: second.Set.Id)).IsValid);
        }
        finally
        {
            VaultService.ClockOverride.Value = null;
        }
    }

    [Fact]
    public void Retention_KeepsDaysThenWeeksThenMonths()
    {
        var now = new DateTimeOffset(2027, 6, 30, 12, 0, 0, TimeSpan.Zero);
        List<string> ids = Enumerable.Range(0, 500).Select(day => now.AddDays(-day).ToString("yyyyMMdd-HHmmss")).Reverse().ToList();

        HashSet<string> kept = VaultBackupService.SelectKept(ids, now);

        static DateTimeOffset Time(string id) => DateTimeOffset.ParseExact(id, "yyyyMMdd-HHmmss", null, System.Globalization.DateTimeStyles.AssumeUniversal);
        Assert.Contains(ids[^1], kept);
        Assert.All(ids.Where(id => now - Time(id) <= TimeSpan.FromDays(7)), id => Assert.Contains(id, kept));
        var weekly = kept.Where(id => now - Time(id) > TimeSpan.FromDays(7) && now - Time(id) <= TimeSpan.FromDays(35)).ToList();
        // The newest of each week; the newest of a month may add one more.
        Assert.InRange(weekly.Select(id => System.Globalization.ISOWeek.GetWeekOfYear(Time(id).UtcDateTime)).Distinct().Count(), 4, 5);
        Assert.InRange(weekly.Count, 4, 6);
        var monthly = kept.Where(id => now - Time(id) > TimeSpan.FromDays(35)).ToList();
        Assert.InRange(monthly.Count, 10, 12);
        Assert.All(monthly, id => Assert.True(now - Time(id) <= TimeSpan.FromDays(365)));
        Assert.Equal(monthly.Count, monthly.Select(id => id[..6]).Distinct().Count());
    }

    /// <summary>Blocks the backup at its first progress report until the test releases it.</summary>
    private sealed class BlockingProgress(ManualResetEventSlim started, ManualResetEventSlim release) : IProgress<VaultOperationProgress>
    {
        public void Report(VaultOperationProgress value)
        {
            if (started.IsSet)
                return;
            started.Set();
            release.Wait(TimeSpan.FromSeconds(30));
        }
    }

    [Fact]
    public async Task Backup_TakesUnchangedObjectsFromThePreviousBackup_WithoutReadingThem()
    {
        using TestVault vault = await CreateAsync();
        await Toolkit.BackupAsync(vault.VaultPath, Target(vault));
        string source = Assert.Single(Directory.GetFiles(Path.Combine(vault.VaultPath, "objects")));
        await vault.ImportTextAsync("/root/docs/b.txt", "bravo");

        VaultBackupResult second;
        // Nobody may read the unchanged object while this backup runs; it must not need to.
        using (new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.None))
            second = await Toolkit.BackupAsync(vault.VaultPath, Target(vault));

        Assert.True((await Toolkit.VerifyBackupAsync(Target(vault), setId: second.Set.Id)).IsValid);
        await Assert.ThrowsAnyAsync<IOException>(async () =>
        {
            using (new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.None))
                await Toolkit.BackupAsync(vault.VaultPath, Target(vault), fullCheck: true);
        });
    }

    [Fact]
    public async Task VerifyBackup_WaitsForABackupThatHoldsTheFolder()
    {
        using TestVault vault = await CreateAsync();
        await Toolkit.BackupAsync(vault.VaultPath, Target(vault));
        string root = Directory.GetParent(StoreFolder(vault))!.FullName;
        Task<VaultBackupVerification> verify;
        using (new FileStream(Path.Combine(root, ".lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None))
        {
            verify = Task.Run(() => Toolkit.VerifyBackupAsync(Target(vault)));
            await Task.Delay(500);
            Assert.False(verify.IsCompleted);
        }

        Assert.True((await verify.WaitAsync(TimeSpan.FromSeconds(30))).IsValid);
    }

    [Fact]
    public async Task Backup_FindsAndReplacesADamagedStoredCopy()
    {
        using TestVault vault = await CreateAsync();
        await Toolkit.BackupAsync(vault.VaultPath, Target(vault));
        string source = Assert.Single(Directory.GetFiles(Path.Combine(vault.VaultPath, "objects")));
        string sha = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(source))).ToLowerInvariant();
        string stored = Path.Combine(StoreFolder(vault), sha[..2], sha);
        byte[] bytes = File.ReadAllBytes(stored);
        bytes[bytes.Length / 2] ^= 0x55; // bit rot: same length, other content
        File.WriteAllBytes(stored, bytes);
        Assert.False((await Toolkit.VerifyBackupAsync(Target(vault))).IsValid);

        // A plain backup trusts copies by length, but its rotating check re-reads them and repairs this one.
        var output = new List<string>();
        using (VaultOutput.Redirect(output.Add))
            await Toolkit.BackupAsync(vault.VaultPath, Target(vault));

        Assert.Contains(output, line => line.Contains("was damaged and has been written again", StringComparison.Ordinal));
        Assert.Equal(sha, Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(stored))).ToLowerInvariant());
        Assert.True((await Toolkit.VerifyBackupAsync(Target(vault))).IsValid);
    }

    private sealed class InlineProgress(Action<VaultOperationProgress> report) : IProgress<VaultOperationProgress>
    {
        public void Report(VaultOperationProgress value) => report(value);
    }

    [Fact]
    public async Task Backup_ChecksStoredCopiesWithTheVaultUnlocked()
    {
        using TestVault vault = await CreateAsync();
        await Toolkit.BackupAsync(vault.VaultPath, Target(vault));
        bool checkedCopies = false, writable = true;
        var progress = new InlineProgress(report =>
        {
            if (report.Status != "Checking backup copies" || checkedCopies)
                return;
            checkedCopies = true;
            // A writer gets the vault while the copies are read.
            Task<IAsyncDisposable> write = VaultAccessCoordinator.AcquireWriteAsync(vault.VaultPath);
            writable = write.Wait(TimeSpan.FromSeconds(5));
            if (writable)
                write.Result.DisposeAsync().AsTask().Wait();
        });

        await VaultBackupService.BackupAsync(vault.VaultPath, Target(vault), progress);

        Assert.True(checkedCopies);
        Assert.True(writable);
    }
}
