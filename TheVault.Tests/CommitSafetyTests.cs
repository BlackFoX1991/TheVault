using TheVault.Api;
using TheVault.Models;
using TheVault.Services;
using Xunit;

namespace TheVault.Tests;

/// <summary>
/// A commit deletes what the state before it used only with the next commit (a medium that loses the
/// metadata write still finds every file the previous metadata names), and the trash and version rules
/// do not trust a clock that runs behind the vault's last change.
/// </summary>
public sealed class CommitSafetyTests
{
    [Fact]
    public async Task AnObjectNoLongerUsed_IsDeletedWithTheNextCommit()
    {
        using TestVault vault = await TestVault.CreateInitializedAsync();
        using VaultClient client = vault.Client();
        await vault.ImportTextAsync("/root/a.txt", "alpha");
        string objectFile = Assert.Single(Directory.GetFiles(Path.Combine(vault.VaultPath, "objects")));

        await client.DeletePermanentlyAsync("/root/a.txt");

        Assert.True(File.Exists(objectFile));
        Assert.Equal([Path.GetFileName(objectFile)], vault.ReadDecryptedMetadata().PendingObjectDeletes);
        Assert.Empty(vault.LiveObjectFiles());
        Assert.True((await client.VerifyReportAsync()).IsComplete);

        await vault.RunAsync("mkdir", ("vpath", "/root/next"));

        Assert.False(File.Exists(objectFile));
        Assert.Null(vault.ReadDecryptedMetadata().PendingObjectDeletes);
    }

    [Fact]
    public async Task TheStateBeforeACommit_StaysReadableUntilTheNextCommit()
    {
        using TestVault vault = await TestVault.CreateInitializedAsync();
        await vault.ImportTextAsync("/root/a.txt", "v1");
        string before = await File.ReadAllTextAsync(Path.Combine(vault.VaultPath, "vault.json"));
        HashSet<string> previous = vault.CommittedStateFiles();

        await vault.WriteTextAsync("/root/a.txt", "v2");

        // A medium that lost the metadata write: the previous vault.json comes back, and all it names is there.
        Assert.All(previous, file => Assert.True(File.Exists(Path.Combine(vault.VaultPath, file)), file));
        await File.WriteAllTextAsync(Path.Combine(vault.VaultPath, "vault.json"), before);
        await new VaultToolkit().ResetRollbackAnchorAsync(new VaultConnectionOptions(vault.VaultPath, TestVault.Password, vault.KeyPath, TestVault.Password));
        Assert.Equal("v1", await vault.ReadTextAsync("/root/a.txt"));
        Assert.Contains(await vault.RunAsync("verify"), line => line.Contains("1 file(s) authenticated", StringComparison.Ordinal));
    }

    [Fact]
    public async Task AClockBehindTheLastChange_IsReported_AndDeletionTimesDoNotGoBack()
    {
        var clock = new ManualClock { Now = new DateTimeOffset(2027, 3, 1, 9, 0, 0, TimeSpan.Zero) };
        VaultService.ClockOverride.Value = clock;
        try
        {
            using TestVault vault = await TestVault.CreateInitializedAsync();
            using VaultClient client = vault.Client();
            await vault.ImportTextAsync("/root/b.txt", "b");
            await vault.ImportTextAsync("/root/c.txt", "c");
            // A computer whose clock runs a day ahead deletes c.txt...
            clock.Advance(TimeSpan.FromDays(1));
            await vault.RunAsync("delete", ("vpath", "/root/c.txt"));
            DateTimeOffset lastChange = clock.Now;
            clock.Advance(TimeSpan.FromDays(-1));

            // ...then one with the right time deletes b.txt: it is told that the clocks disagree, and b.txt
            // does not count as deleted before c.txt (which would let it expire early elsewhere).
            List<string> output = await vault.RunAsync("delete", ("vpath", "/root/b.txt"));

            Assert.Contains(output, line => line.Contains("clock", StringComparison.Ordinal) && line.Contains("behind", StringComparison.Ordinal));
            VaultTrashEntry b = Assert.Single(await client.GetTrashAsync(), entry => entry.Name == "b.txt");
            Assert.Equal(lastChange, DateTimeOffset.Parse(b.DeletedUtc, System.Globalization.CultureInfo.InvariantCulture));
            Assert.Equal(2, (await client.GetTrashAsync()).Count);
        }
        finally
        {
            VaultService.ClockOverride.Value = null;
        }
    }

    [Fact]
    public async Task AVersionStampedInTheFuture_DoesNotSwallowTheNextOne()
    {
        var clock = new ManualClock { Now = new DateTimeOffset(2027, 3, 1, 9, 0, 0, TimeSpan.Zero) };
        VaultService.ClockOverride.Value = clock;
        try
        {
            using TestVault vault = await TestVault.CreateInitializedAsync();
            using VaultClient client = vault.Client();
            // Written on a computer whose clock ran a day ahead...
            clock.Advance(TimeSpan.FromDays(1));
            await vault.ImportTextAsync("/root/a.txt", "v1");
            clock.Advance(TimeSpan.FromDays(-1));

            // ...then changed twice, more than the version interval apart, on one with the right time.
            await vault.WriteTextAsync("/root/a.txt", "v2");
            clock.Advance(TimeSpan.FromMinutes(20));
            await vault.WriteTextAsync("/root/a.txt", "v3");

            Assert.Equal(2, (await client.GetHistoryAsync("/root/a.txt")).Versions.Count);
        }
        finally
        {
            VaultService.ClockOverride.Value = null;
        }
    }

    [Fact]
    public async Task ObjectNamesFromTheMetadata_CannotDeleteFilesOutsideTheObjectsFolder()
    {
        using TestVault vault = await TestVault.CreateInitializedAsync();
        await vault.ImportTextAsync("/root/a.txt", "alpha");
        string victim = Path.Combine(vault.Root, "victim.txt");
        await File.WriteAllTextAsync(victim, "not part of the vault");

        // A member with the vault password writes names of other files into the list of objects to delete.
        VaultMetadata metadata = vault.ReadDecryptedMetadata();
        metadata.PendingObjectDeletes = [victim, "..\\vault.json", "../keys/owner.key.pub.pem", "0123456789abcdef0123456789abcdef.blob"];
        byte[] vaultKey = TheVault.Security.CryptoService.DeriveKey(TestVault.Password, metadata.Kdf);
        await VaultService.SaveMetadataAsync(vault.VaultPath, metadata, vaultKey, CancellationToken.None);

        await vault.RunAsync("mkdir", ("vpath", "/root/next"));

        Assert.True(File.Exists(victim));
        Assert.True(File.Exists(Path.Combine(vault.VaultPath, "keys", "owner.key.pub.pem")));
        Assert.Equal("alpha", await vault.ReadTextAsync("/root/a.txt"));
    }

    [Theory]
    [InlineData("0123456789abcdef0123456789abcdef.blob", true)]
    [InlineData("0123456789abcdef0123456789abcdef.blob.json", true)] // objects of the first versions
    [InlineData("0123456789ABCDEF0123456789ABCDEF.blob", false)]
    [InlineData("..\\vault.json", false)]
    [InlineData("../keys/owner.key.json", false)]
    [InlineData("C:\\Users\\someone\\0123456789abcdef0123456789abcdef.blob", false)]
    [InlineData("0123456789abcdef0123456789abcdef.blob.tmp-1234", false)]
    public void ObjectFileNames_AreRecognizedStrictly(string name, bool expected)
    {
        Assert.Equal(expected, VaultObjectStorageService.IsObjectFileName(name));
    }
}
