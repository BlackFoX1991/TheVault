using TheVault.Api;
using TheVault.Cli;
using TheVault.Models;
using TheVault.Services;
using Xunit;

namespace TheVault.Tests;

/// <summary>
/// Shadow paging: state files are never overwritten and vault.json is the single commit point. A crash
/// (simulated by throwing from the commit-step hook) before the metadata write must leave the previous
/// state fully valid without any repair; a crash after it leaves the new state, and the next commit
/// removes whatever the crash left behind.
/// </summary>
public sealed class ShadowCommitTests
{
    private const string NewPassword = "a brand new vault password";

    private sealed class SimulatedCrash : Exception
    {
        public SimulatedCrash(string step) : base("Simulated crash after commit step " + step)
        {
        }
    }

    /// <summary>Runs <paramref name="action"/> with a hook that "crashes" right after <paramref name="step"/>.</summary>
    private static async Task CrashAfterAsync(string step, Func<Task> action)
    {
        VaultService.CommitStepHook.Value = completed =>
        {
            if (completed == step)
            {
                throw new SimulatedCrash(step);
            }
        };
        try
        {
            await Assert.ThrowsAsync<SimulatedCrash>(action);
        }
        finally
        {
            VaultService.CommitStepHook.Value = null;
        }
    }

    private static int JournalEntries(List<string> verifyOutput)
    {
        string line = Assert.Single(verifyOutput, l => l.StartsWith("Journal integrity OK", StringComparison.Ordinal));
        return int.Parse(line.Split(' ')[3]);
    }

    /// <summary>
    /// Runs one more commit and asserts that it left nothing over: only the files of the new state and of the
    /// state before it (kept for one more commit) remain, no leftover of an interrupted write.
    /// </summary>
    private static async Task CommitAndAssertNoGarbageAsync(TestVault vault, Func<Task> commit, string? password = null)
    {
        HashSet<string> previous = vault.CommittedStateFiles(password);
        await commit();
        vault.AssertOnlyStateFilesOf(previous, password);
    }

    [Theory]
    [InlineData("index")]
    [InlineData("segments")]
    [InlineData("journal")]
    public async Task CrashBeforeTheMetadataCommit_LeavesThePreviousStateValid(string step)
    {
        using TestVault vault = await TestVault.CreateInitializedAsync();
        await vault.WriteTextAsync("/root/a.txt", "v1");
        int entries = JournalEntries(await vault.RunAsync("verify"));

        await CrashAfterAsync(step, () => vault.RunAsync("mkdir", ("vpath", "/root/new")));

        // No repair: the old state opens and verifies; the half-written operation is not there.
        Assert.Equal("v1", await vault.ReadTextAsync("/root/a.txt"));
        Assert.DoesNotContain(await vault.RunAsync("ls", ("vpath", "/root")), line => line.Contains("new", StringComparison.Ordinal));
        Assert.Equal(entries, JournalEntries(await vault.RunAsync("verify")));

        // The next write succeeds (an uncommitted journal tail is cut off) and clears the leftovers.
        List<string> output = [];
        await CommitAndAssertNoGarbageAsync(vault, async () => output = await vault.RunAsync("mkdir", ("vpath", "/root/next")));
        Assert.Equal(step == "journal", output.Any(line => line.Contains("never committed", StringComparison.Ordinal)));
        Assert.Equal(entries + 1, JournalEntries(await vault.RunAsync("verify")));
    }

    [Theory]
    [InlineData("metadata")]
    [InlineData("gc")]
    public async Task CrashAfterTheMetadataCommit_KeepsTheNewState_AndTheNextCommitCollectsGarbage(string step)
    {
        using TestVault vault = await TestVault.CreateInitializedAsync();
        await vault.WriteTextAsync("/root/a.txt", "v1");
        int entries = JournalEntries(await vault.RunAsync("verify"));

        await CrashAfterAsync(step, () => vault.WriteTextAsync("/root/a.txt", "v2"));

        Assert.Equal("v2", await vault.ReadTextAsync("/root/a.txt"));
        Assert.Equal(entries + 1, JournalEntries(await vault.RunAsync("verify")));
        if (step == "metadata")
        {
            // The superseded segment of /root is still there until the next commit collects it.
            Assert.Equal(2, Directory.GetFiles(Path.Combine(vault.VaultPath, "segments"), vault.SegmentHashOf("/root") + "-*.seg").Length);
        }

        await CommitAndAssertNoGarbageAsync(vault, () => vault.RunAsync("mkdir", ("vpath", "/root/next")));
        Assert.Contains(await vault.RunAsync("verify"), line => line.Contains("1 file(s) authenticated", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("journal", false)]
    [InlineData("metadata", true)]
    [InlineData("gc", true)]
    public async Task WorkspaceBatch_OnlyRemovesStagedObjectsBeforeTheCommit(string step, bool committed)
    {
        using TestVault vault = await TestVault.CreateInitializedAsync();
        using VaultClient client = vault.Client();
        string source = Path.Combine(vault.Root, "workspace.txt");
        await File.WriteAllTextAsync(source, "workspace content");
        long before = (await client.VerifyReportAsync()).Generation;

        await CrashAfterAsync(step, () => client.ApplyChangesAsync([VaultChange.WriteFile("/root/workspace.txt", source, null)]));

        VaultVerificationReport report = await client.VerifyReportAsync();
        Assert.Equal(before + (committed ? 1 : 0), report.Generation);
        Assert.Equal(committed ? 1 : 0, report.FilesAuthenticated);
        Assert.Equal(committed ? 1 : 0, Directory.GetFiles(Path.Combine(vault.VaultPath, "objects")).Length);
        if (committed)
            Assert.Equal("workspace content", await vault.ReadTextAsync("/root/workspace.txt"));
    }

    [Theory]
    [InlineData("index", false)]
    [InlineData("segments", false)]
    [InlineData("journal", false)]
    [InlineData("metadata", true)]
    [InlineData("gc", true)]
    public async Task PasswordRotationCrash_LeavesExactlyOneWorkingPassword(string step, bool rotated)
    {
        using TestVault vault = await TestVault.CreateInitializedAsync();
        await vault.WriteTextAsync("/root/a.txt", "payload");

        await CrashAfterAsync(step, () => vault.RunAsync("change-password", ("new-pass", NewPassword)));

        string working = rotated ? NewPassword : TestVault.Password;
        string failing = rotated ? TestVault.Password : NewPassword;
        Assert.Equal("payload", await ReadWithVaultPasswordAsync(vault, working, "/root/a.txt"));
        await Assert.ThrowsAnyAsync<Exception>(() => ReadWithVaultPasswordAsync(vault, failing, "/root/a.txt"));

        // The vault keeps working under that password, and the next commit clears the leftovers.
        await CommitAndAssertNoGarbageAsync(vault,
            () => new VaultService().MakeDirectoryAsync(WithVaultPassword(vault.Cli("mkdir", ("vpath", "/root/next")), working)), working);
        Assert.Equal("payload", await ReadWithVaultPasswordAsync(vault, working, "/root/a.txt"));
    }

    [Fact]
    public async Task PasswordRotation_WritesNewFiles_AndRemovesTheOldOnes()
    {
        using TestVault vault = await TestVault.CreateInitializedAsync();
        await vault.WriteTextAsync("/root/a.txt", "payload");
        string[] before = Directory.GetFiles(vault.VaultPath, "*", SearchOption.AllDirectories)
            .Where(file => !file.Contains(Path.DirectorySeparatorChar + "objects" + Path.DirectorySeparatorChar)
                && !file.Contains(Path.DirectorySeparatorChar + "keys" + Path.DirectorySeparatorChar)
                && !file.EndsWith("vault.json", StringComparison.Ordinal)
                && !file.EndsWith(".lock", StringComparison.Ordinal))
            .ToArray();

        await vault.RunAsync("change-password", ("new-pass", NewPassword));

        // Nothing the new state uses existed before; the old files stay for one commit (a medium that loses
        // the metadata write still finds them), the next commit removes them.
        HashSet<string> committed = vault.CommittedStateFiles(NewPassword);
        Assert.All(before, file => Assert.DoesNotContain(Path.GetRelativePath(vault.VaultPath, file).Replace('\\', '/'), committed));
        Assert.Matches("^journal/journal-[0-9a-f]{32}\\.log$", vault.ReadDecryptedMetadata(NewPassword).JournalFile);
        await new VaultService().MakeDirectoryAsync(WithVaultPassword(vault.Cli("mkdir", ("vpath", "/root/next")), NewPassword));
        Assert.All(before, file => Assert.False(File.Exists(file), file));
        Assert.Single(Directory.GetFiles(Path.Combine(vault.VaultPath, "journal")));
        Assert.Equal("payload", await ReadWithVaultPasswordAsync(vault, NewPassword, "/root/a.txt"));
    }

    [Fact]
    public async Task DeepMkdir_WritesOnlyTheParentSegment()
    {
        using TestVault vault = await TestVault.CreateInitializedAsync();
        await vault.RunAsync("mkdir", ("vpath", "/root/a"));
        await vault.RunAsync("mkdir", ("vpath", "/root/a/b"));
        await vault.RunAsync("mkdir", ("vpath", "/root/a/b/sibling")); // gives /root/a/b a segment file
        await vault.RunAsync("mkdir", ("vpath", "/root/other"));
        HashSet<string> before = Directory.GetFiles(Path.Combine(vault.VaultPath, "segments")).Select(Path.GetFileName).ToHashSet()!;
        string indexBefore = vault.IndexPath;

        await vault.RunAsync("mkdir", ("vpath", "/root/a/b/c"));

        HashSet<string> after = Directory.GetFiles(Path.Combine(vault.VaultPath, "segments")).Select(Path.GetFileName).ToHashSet()!;
        string added = Assert.Single(after.Except(before));
        string parentHash = vault.SegmentHashOf("/root/a/b");
        Assert.StartsWith(parentHash + "-", added);
        Assert.Equal(indexBefore, vault.IndexPath); // the index (users) did not change, so it was not rewritten

        // The superseded segment belongs to the previous commit's state: it is kept until the next commit.
        string superseded = Assert.Single(before, name => name.StartsWith(parentHash + "-", StringComparison.Ordinal));
        Assert.Contains(superseded, after);
        await vault.RunAsync("mkdir", ("vpath", "/root/other/d"));
        Assert.DoesNotContain(superseded, Directory.GetFiles(Path.Combine(vault.VaultPath, "segments")).Select(Path.GetFileName));
    }

    [Fact]
    public async Task UncommittedJournalBytes_AreIgnoredByReads()
    {
        using TestVault vault = await TestVault.CreateInitializedAsync();
        await vault.WriteTextAsync("/root/a.txt", "payload");
        int entries = JournalEntries(await vault.RunAsync("verify"));
        string journal = Assert.Single(Directory.GetFiles(Path.Combine(vault.VaultPath, "journal")));
        await File.AppendAllTextAsync(journal, "{\"not\":\"a committed record\"}\n");

        Assert.Equal(entries, JournalEntries(await vault.RunAsync("verify")));
        Assert.Equal(entries, (await vault.GetOverviewAsync()).JournalCount);
    }

    private static CommandLine WithVaultPassword(CommandLine cli, string vaultPassword)
    {
        cli.Options["pass"] = vaultPassword;
        cli.Options["key-pass"] = TestVault.Password; // the owner key keeps its own password
        return cli;
    }

    private static async Task<string> ReadWithVaultPasswordAsync(TestVault vault, string vaultPassword, string vpath)
    {
        byte[] bytes = await new VaultService().ReadFileBytesAsync(WithVaultPassword(vault.Cli("cat", ("vpath", vpath)), vaultPassword));
        return System.Text.Encoding.UTF8.GetString(bytes);
    }
}
