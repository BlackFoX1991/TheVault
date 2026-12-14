using TheVault.Api;
using TheVault.Models;
using TheVault.Services;
using Xunit;

namespace TheVault.Tests;

/// <summary>
/// The anti-rollback anchor next to the key guards every operation that opens the vault, including the
/// maintenance ones (password rotation, repair); it only ever moves forward; v3 anchors survive a password
/// rotation; and a restored copy keeps its own line of states.
/// </summary>
public sealed class RollbackGuardTests
{
    private const string NewPassword = "a brand new vault password";

    /// <summary>Copies the vault folder without its key folder (where the owner's anchor lives).</summary>
    private static string Snapshot(TestVault vault)
    {
        string snapshot = Path.Combine(vault.Root, "snapshot-" + Guid.NewGuid().ToString("N"));
        CopyExceptKeys(vault.VaultPath, snapshot);
        return snapshot;
    }

    /// <summary>Puts <paramref name="snapshot"/> back in place of the vault folder (keeping the key folder).</summary>
    private static void RollBack(TestVault vault, string snapshot)
    {
        foreach (string directory in Directory.GetDirectories(vault.VaultPath).Where(dir => Path.GetFileName(dir) != "keys"))
            Directory.Delete(directory, recursive: true);
        foreach (string file in Directory.GetFiles(vault.VaultPath))
            File.Delete(file);
        CopyExceptKeys(snapshot, vault.VaultPath);
    }

    private static void CopyExceptKeys(string source, string destination)
    {
        Directory.CreateDirectory(destination);
        foreach (string file in Directory.GetFiles(source).Where(file => Path.GetFileName(file) != ".lock"))
            File.Copy(file, Path.Combine(destination, Path.GetFileName(file)), overwrite: true);
        foreach (string directory in Directory.GetDirectories(source).Where(dir => Path.GetFileName(dir) != "keys"))
            CopyExceptKeys(directory, Path.Combine(destination, Path.GetFileName(directory)));
    }

    private static async Task<TestVault> RolledBackVaultAsync()
    {
        TestVault vault = await TestVault.CreateInitializedAsync();
        await vault.ImportTextAsync("/root/a.txt", "v1");
        string snapshot = Snapshot(vault);
        await vault.WriteTextAsync("/root/a.txt", "v2");
        await vault.ImportTextAsync("/root/b.txt", "bravo");
        RollBack(vault, snapshot);
        return vault;
    }

    [Fact]
    public async Task ChangePassword_RefusesARolledBackVault_AndDoesNotLaunderTheAnchor()
    {
        using TestVault vault = await RolledBackVaultAsync();

        InvalidDataException error = await Assert.ThrowsAsync<InvalidDataException>(() => vault.RunAsync("change-password", ("new-pass", NewPassword)));

        Assert.Contains("Rollback detected", error.Message);
        // Nothing changed: the old password still opens (and still reports) the rolled-back state.
        InvalidDataException again = await Assert.ThrowsAsync<InvalidDataException>(() => vault.ReadTextAsync("/root/a.txt"));
        Assert.Contains("Rollback detected", again.Message);
    }

    [Fact]
    public async Task Repair_RefusesARolledBackVault_AndDeletesNothing()
    {
        using TestVault vault = await RolledBackVaultAsync();
        string[] objects = Directory.GetFiles(Path.Combine(vault.VaultPath, "objects"));

        await Assert.ThrowsAsync<InvalidDataException>(() => vault.RunAsync("verify", ("repair", "true")));

        Assert.Equal(objects, Directory.GetFiles(Path.Combine(vault.VaultPath, "objects")));
    }

    [Fact]
    public async Task ResetAnchor_AcceptsTheRolledBackState()
    {
        using TestVault vault = await RolledBackVaultAsync();

        await new VaultToolkit().ResetRollbackAnchorAsync(new VaultConnectionOptions(vault.VaultPath, TestVault.Password, vault.KeyPath, TestVault.Password));

        Assert.Equal("v1", await vault.ReadTextAsync("/root/a.txt"));
    }

    [Fact]
    public async Task ChangePassword_IsJournaled()
    {
        using TestVault vault = await TestVault.CreateInitializedAsync();
        await vault.ImportTextAsync("/root/a.txt", "v1");

        await vault.RunAsync("change-password", ("new-pass", NewPassword));

        using var client = (VaultClient)new VaultToolkit().CreateClient(new VaultConnectionOptions(vault.VaultPath, NewPassword, vault.KeyPath, TestVault.Password));
        VaultJournalView journal = await client.GetJournalAsync();
        Assert.True(journal.ChainValid);
        VaultJournalEntryView entry = journal.Entries[0];
        Assert.Equal("change-password", entry.Type);
        Assert.True(entry.SignatureValid);
    }

    [Fact]
    public async Task PasswordRotation_KeepsTheAnchorsOfOtherMembersValid()
    {
        using TestVault vault = await TestVault.CreateInitializedAsync();
        TestVault.UserKey bob = await vault.CreateUserKeyAsync("bob");
        await vault.ImportTextAsync("/root/a.txt", "alpha");
        await vault.RunAsync("grant", ("vpath", "/root/a.txt"), ("user-public", bob.PublicKeyPath), ("rights", "read"));
        Assert.Equal("alpha", await vault.ReadTextAsAsync(bob, "/root/a.txt")); // bob's anchor is recorded

        await vault.RunAsync("change-password", ("new-pass", NewPassword));

        var options = new VaultConnectionOptions(vault.VaultPath, NewPassword, bob.KeyPath, bob.Password);
        using var bobClient = (VaultClient)new VaultToolkit().CreateClient(options);
        var output = new List<string>();
        using (VaultOutput.Redirect(output.Add))
        {
            using var buffer = new MemoryStream();
            await bobClient.ExportToStreamAsync("/root/a.txt", buffer);
            Assert.Equal("alpha", System.Text.Encoding.UTF8.GetString(buffer.ToArray()));
        }
        Assert.DoesNotContain(output, line => line.Contains("could not be verified", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Anchor_OnlyMovesForward()
    {
        string folder = Path.Combine(Path.GetTempPath(), "thevault-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            string keyPath = Path.Combine(folder, "owner.key.json");
            byte[] vaultKey = TheVault.Security.CryptoService.RandomBytes(32);
            string secret = Convert.ToBase64String(TheVault.Security.CryptoService.RandomBytes(32));
            VaultMetadata State(long generation) => new() { VaultId = "v", Generation = generation, JournalHeadHash = "h" + generation, OwnerId = "o", AnchorSecret = secret };

            Assert.True(await VaultAnchorStore.TryRecordAsync(keyPath, vaultKey, State(5)));
            Assert.False(await VaultAnchorStore.TryRecordAsync(keyPath, vaultKey, State(3)));

            Assert.Throws<InvalidDataException>(() => VaultAnchorStore.VerifyNoRollback(keyPath, vaultKey, State(3)));
            Assert.True(await VaultAnchorStore.TryRecordAsync(keyPath, vaultKey, State(3), allowRegression: true));
            VaultAnchorStore.VerifyNoRollback(keyPath, vaultKey, State(3));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public async Task AnchorUpdate_WaitsForTheLockWithoutHoldingTheCaller()
    {
        string folder = Path.Combine(Path.GetTempPath(), "thevault-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            string keyPath = Path.Combine(folder, "owner.key.json");
            byte[] vaultKey = TheVault.Security.CryptoService.RandomBytes(32);
            var state = new VaultMetadata { VaultId = "v", Generation = 4, JournalHeadHash = "h4", OwnerId = "o" };
            Task<bool> pending;
            using (new FileStream(Path.Combine(folder, "owner.key.anchors.json.lock"), FileMode.Create, FileAccess.ReadWrite, FileShare.None))
            {
                // Another process holds the lock: the call returns a pending task instead of blocking here.
                pending = VaultAnchorStore.TryRecordAsync(keyPath, vaultKey, state);
                await Task.Delay(150);
                Assert.False(pending.IsCompleted);
            }

            Assert.True(await pending);
            Assert.Throws<InvalidDataException>(() => VaultAnchorStore.VerifyNoRollback(keyPath, vaultKey,
                new VaultMetadata { VaultId = "v", Generation = 3, JournalHeadHash = "h3", OwnerId = "o" }));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public async Task UnreadableAnchorFile_IsKeptAside_AndReplaced()
    {
        string folder = Path.Combine(Path.GetTempPath(), "thevault-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            string keyPath = Path.Combine(folder, "owner.key.json");
            string anchorPath = Path.Combine(folder, "owner.key.anchors.json");
            byte[] vaultKey = TheVault.Security.CryptoService.RandomBytes(32);
            var state = new VaultMetadata { VaultId = "v", Generation = 2, JournalHeadHash = "h", OwnerId = "o" };
            File.WriteAllText(anchorPath, "{ not json");

            var output = new List<string>();
            using (VaultOutput.Redirect(output.Add))
                VaultAnchorStore.VerifyNoRollback(keyPath, vaultKey, state);
            Assert.Contains(output, line => line.Contains("cannot be read", StringComparison.Ordinal));

            Assert.True(await VaultAnchorStore.TryRecordAsync(keyPath, vaultKey, state));
            Assert.Single(Directory.GetFiles(folder, "owner.key.anchors.json.unreadable-*"));
            Assert.Throws<InvalidDataException>(() => VaultAnchorStore.VerifyNoRollback(keyPath, vaultKey,
                new VaultMetadata { VaultId = "v", Generation = 1, JournalHeadHash = "h1", OwnerId = "o" }));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public async Task RestoredCopy_AndOriginal_StayUsableSideBySide()
    {
        using TestVault vault = await TestVault.CreateInitializedAsync();
        var toolkit = new VaultToolkit();
        await vault.ImportTextAsync("/root/a.txt", "v1");
        string target = Path.Combine(vault.Root, "backups");
        await toolkit.BackupAsync(vault.VaultPath, target);
        await vault.WriteTextAsync("/root/a.txt", "v2");
        string restoredPath = Path.Combine(vault.Root, "restored");

        await toolkit.RestoreBackupAsync(target, new VaultConnectionOptions(restoredPath, TestVault.Password));

        // This key saw a newer state of the original than the backup holds: it is told once, and accepts it.
        var restored = new VaultConnectionOptions(restoredPath, TestVault.Password, vault.KeyPath, TestVault.Password);
        using (var first = (VaultClient)toolkit.CreateClient(restored))
        {
            InvalidDataException notice = await Assert.ThrowsAsync<InvalidDataException>(() => first.ExportToStreamAsync("/root/a.txt", Stream.Null));
            Assert.Contains("restored from the backup of", notice.Message);
        }
        await toolkit.ResetRollbackAnchorAsync(restored);

        // From then on the copy and the original are separate lines of states: neither reports the other.
        for (int round = 0; round < 2; round++)
        {
            Assert.Equal("v2", await vault.ReadTextAsync("/root/a.txt"));
            using var client = (VaultClient)toolkit.CreateClient(restored);
            using var buffer = new MemoryStream();
            await client.ExportToStreamAsync("/root/a.txt", buffer);
            Assert.Equal("v1", System.Text.Encoding.UTF8.GetString(buffer.ToArray()));
            await client.WriteTextAsync("/root/restored.txt", "round " + round);
        }
        Assert.Equal("v2", await vault.ReadTextAsync("/root/a.txt"));
    }
}
