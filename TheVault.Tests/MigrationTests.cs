using TheVault.Cli;
using TheVault.Models;
using TheVault.Services;
using Xunit;

namespace TheVault.Tests;

/// <summary>
/// A vault written by v0.8 (layout 1, Fixtures/v0.8) must stay readable as it is and move to layout 2
/// on its first write, keeping content, permissions and the journal.
/// </summary>
public sealed class MigrationTests
{
    private const string NewPassword = "a brand new vault password";

    private static int JournalEntries(List<string> verifyOutput)
    {
        string line = Assert.Single(verifyOutput, l => l.StartsWith("Journal integrity OK", StringComparison.Ordinal));
        return int.Parse(line.Split(' ')[3]);
    }

    private static void AssertLayout2Files(TestVault vault)
    {
        Assert.False(File.Exists(Path.Combine(vault.VaultPath, "index.enc")));
        Assert.Matches("^index-[0-9a-f]{32}\\.enc$", vault.ReadMetadata().IndexFile);
        Assert.All(Directory.GetFiles(Path.Combine(vault.VaultPath, "segments")),
            file => Assert.Matches("^[0-9a-f]{64}-[0-9a-f]{32}\\.seg$", Path.GetFileName(file)));
    }

    [Fact]
    public async Task LegacyVault_IsReadAsIs_WithoutBeingRewritten()
    {
        using TestVault vault = TestVault.CreateFromFixture("v0.8");

        Assert.Equal("shared text", await vault.ReadTextAsync("/root/shared/a.txt"));
        Assert.Equal("top secret", await vault.ReadTextAsync("/root/private/secret.txt"));
        Assert.Equal("nested text", await vault.ReadTextAsync("/root/shared/deep/er/nested.txt"));
        Assert.Equal("shared text", await vault.ReadTextAsAsync(vault.FixtureBob, "/root/shared/a.txt"));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => vault.ReadTextAsAsync(vault.FixtureBob, "/root/private/secret.txt"));
        Assert.Equal(8, JournalEntries(await vault.RunAsync("verify")));

        Assert.Equal(VaultMetadata.RsaGcmSivVersion, vault.ReadMetadata().Version);
        Assert.True(File.Exists(Path.Combine(vault.VaultPath, "index.enc")));
    }

    [Fact]
    public async Task FirstWrite_MigratesToLayout2_KeepingContentPermissionsAndJournal()
    {
        using TestVault vault = TestVault.CreateFromFixture("v0.8");

        await vault.RunAsync("mkdir", ("vpath", "/root/new"));

        Assert.Equal(VaultMetadata.RsaCurrentVersion, vault.ReadMetadata().Version);
        AssertLayout2Files(vault);
        Assert.Equal("shared text", await vault.ReadTextAsync("/root/shared/a.txt"));
        Assert.Equal("nested text", await vault.ReadTextAsAsync(vault.FixtureBob, "/root/shared/deep/er/nested.txt"));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => vault.ReadTextAsAsync(vault.FixtureBob, "/root/private/secret.txt"));

        List<string> verify = await vault.RunAsync("verify");
        Assert.Equal(9, JournalEntries(verify));
        Assert.Contains(verify, line => line.Contains("3 file(s) authenticated", StringComparison.Ordinal));
        VaultOverview overview = await vault.GetOverviewAsync();
        Assert.Equal(10, overview.NodeCount);
        Assert.Equal(9, overview.JournalCount);

        // Later writes keep working on the migrated vault, including permission changes.
        await vault.RunAsync("move", ("from", "/root/shared/a.txt"), ("to", "/root/private/a.txt"));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => vault.ReadTextAsAsync(vault.FixtureBob, "/root/private/a.txt"));
        Assert.Equal(10, JournalEntries(await vault.RunAsync("verify")));
    }

    [Theory]
    [InlineData("index")]
    [InlineData("segments")]
    [InlineData("journal")]
    public async Task CrashDuringMigration_LeavesTheLegacyVaultIntact(string step)
    {
        using TestVault vault = TestVault.CreateFromFixture("v0.8");

        VaultService.CommitStepHook.Value = completed =>
        {
            if (completed == step)
            {
                throw new IOException("Simulated crash after " + step);
            }
        };
        try
        {
            await Assert.ThrowsAsync<IOException>(() => vault.RunAsync("mkdir", ("vpath", "/root/new")));
        }
        finally
        {
            VaultService.CommitStepHook.Value = null;
        }

        Assert.Equal(VaultMetadata.RsaGcmSivVersion, vault.ReadMetadata().Version);
        Assert.Equal("top secret", await vault.ReadTextAsync("/root/private/secret.txt"));
        Assert.Equal(8, JournalEntries(await vault.RunAsync("verify")));

        // The retried write migrates and removes what the interrupted attempt left behind.
        await vault.RunAsync("mkdir", ("vpath", "/root/new"));
        AssertLayout2Files(vault);
        Assert.Single(Directory.GetFiles(vault.VaultPath, "index*.enc"));
        Assert.Matches("^journal-[0-9a-f]{32}\\.log$", Path.GetFileName(Assert.Single(Directory.GetFiles(Path.Combine(vault.VaultPath, "journal")))));
        Assert.Equal(9, JournalEntries(await vault.RunAsync("verify")));
    }

    [Fact]
    public async Task PasswordRotation_MigratesALegacyVault_InOneAtomicStep()
    {
        using TestVault vault = TestVault.CreateFromFixture("v0.8");

        await vault.RunAsync("change-password", ("new-pass", NewPassword));

        Assert.Equal(VaultMetadata.RsaCurrentVersion, vault.ReadMetadata().Version);
        AssertLayout2Files(vault);
        string journal = Assert.Single(Directory.GetFiles(Path.Combine(vault.VaultPath, "journal")));
        Assert.Matches("^journal-[0-9a-f]{32}\\.log$", Path.GetFileName(journal));

        CommandLine cat = vault.Cli("cat", ("vpath", "/root/shared/deep/er/nested.txt"));
        cat.Options["pass"] = NewPassword;
        cat.Options["key-pass"] = TestVault.FixturePassword;
        Assert.Equal("nested text", System.Text.Encoding.UTF8.GetString(await new VaultService().ReadFileBytesAsync(cat)));

        CommandLine verify = vault.Cli("verify");
        verify.Options["pass"] = NewPassword;
        verify.Options["key-pass"] = TestVault.FixturePassword;
        List<string> output = new();
        using (VaultOutput.Redirect(output.Add))
        {
            await new VaultService().VerifyAsync(verify);
        }

        Assert.Equal(8, JournalEntries(output));
    }

    [Fact]
    public async Task LegacyRepair_StillReblessesLayout1()
    {
        using TestVault vault = TestVault.CreateFromFixture("v0.8");

        List<string> output = await vault.RunAsync("verify", ("repair", "true"));

        Assert.Contains(output, line => line.Contains("re-blesses", StringComparison.Ordinal));
        Assert.Equal(VaultMetadata.RsaGcmSivVersion, vault.ReadMetadata().Version);
        Assert.Equal(8, JournalEntries(await vault.RunAsync("verify")));
    }
}
