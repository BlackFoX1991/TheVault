using TheVault.Api;
using TheVault.Models;
using Xunit;

namespace TheVault.Tests;

/// <summary>
/// Batches of changes (what a workspace sync sends) are committed once; each change is guarded by its
/// revision and the caller's rights, and a refused change does not stop the others.
/// </summary>
public sealed class ApplyChangesTests
{
    private static async Task<(TestVault Vault, string Source)> CreateAsync()
    {
        TestVault vault = await TestVault.CreateInitializedAsync();
        await vault.RunAsync("mkdir", ("vpath", "/root/ws"));
        await vault.ImportTextAsync("/root/ws/a.txt", "a1");
        await vault.ImportTextAsync("/root/ws/b.txt", "b1");
        string source = Path.Combine(vault.Root, "local-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(source);
        return (vault, source);
    }

    private static string Local(string folder, string name, string text)
    {
        string path = Path.Combine(folder, name);
        File.WriteAllText(path, text);
        return path;
    }

    private static async Task<string> RevisionOf(VaultClient client, string path) =>
        (await client.GetSnapshotAsync(TheVault.Vfs.VfsPath.ParentOf(path))).Entries.Single(entry => entry.Path == path).Revision;

    [Fact]
    public async Task MixedBatch_IsOneCommit()
    {
        (TestVault vault, string source) = await CreateAsync();
        using (vault)
        {
            using VaultClient client = vault.Client();
            long before = (await client.VerifyReportAsync()).Generation;
            string a = await RevisionOf(client, "/root/ws/a.txt");
            string b = await RevisionOf(client, "/root/ws/b.txt");

            IReadOnlyList<VaultChangeResult> results = await client.ApplyChangesAsync(
            [
                VaultChange.CreateDirectory("/root/ws/sub"),
                VaultChange.WriteFile("/root/ws/sub/new.txt", Local(source, "new.txt", "new"), null),
                VaultChange.WriteFile("/root/ws/a.txt", Local(source, "a.txt", "a2"), a),
                VaultChange.Move("/root/ws/b.txt", "/root/ws/sub/b.txt", b),
            ]);

            Assert.All(results, result => Assert.Equal(VaultChangeStatus.Applied, result.Status));
            VaultVerificationReport report = await client.VerifyReportAsync();
            Assert.Equal(before + 1, report.Generation);
            Assert.True(report.IsComplete);
            Assert.Equal("a2", await vault.ReadTextAsync("/root/ws/a.txt"));
            Assert.Equal("new", await vault.ReadTextAsync("/root/ws/sub/new.txt"));
            Assert.Equal("b1", await vault.ReadTextAsync("/root/ws/sub/b.txt"));
            Assert.Equal(b, results[3].Revision);
            Assert.Equal(await RevisionOf(client, "/root/ws/a.txt"), results[2].Revision);
        }
    }

    [Fact]
    public async Task StaleRevision_IsAConflict_AndTheRestStillApplies()
    {
        (TestVault vault, string source) = await CreateAsync();
        using (vault)
        {
            using VaultClient client = vault.Client();
            string stale = await RevisionOf(client, "/root/ws/a.txt");
            await vault.WriteTextAsync("/root/ws/a.txt", "changed by someone else");

            IReadOnlyList<VaultChangeResult> results = await client.ApplyChangesAsync(
            [
                VaultChange.WriteFile("/root/ws/a.txt", Local(source, "a.txt", "mine"), stale),
                VaultChange.WriteFile("/root/ws/c.txt", Local(source, "c.txt", "c"), null),
                VaultChange.Delete("/root/ws/b.txt", stale),
            ]);

            Assert.Equal(VaultChangeStatus.Conflict, results[0].Status);
            Assert.Equal(VaultChangeStatus.Applied, results[1].Status);
            Assert.Equal(VaultChangeStatus.Conflict, results[2].Status);
            Assert.Equal("changed by someone else", await vault.ReadTextAsync("/root/ws/a.txt"));
            Assert.Equal("c", await vault.ReadTextAsync("/root/ws/c.txt"));
            Assert.Equal("b1", await vault.ReadTextAsync("/root/ws/b.txt"));
        }
    }

    [Fact]
    public async Task NewFileOnATakenPath_IsAConflict()
    {
        (TestVault vault, string source) = await CreateAsync();
        using (vault)
        {
            using VaultClient client = vault.Client();

            IReadOnlyList<VaultChangeResult> results = await client.ApplyChangesAsync(
                [VaultChange.WriteFile("/root/ws/a.txt", Local(source, "a.txt", "x"), null)]);

            Assert.Equal(VaultChangeStatus.Conflict, results[0].Status);
            Assert.Equal("a1", await vault.ReadTextAsync("/root/ws/a.txt"));
        }
    }

    [Fact]
    public async Task MissingRight_IsDenied()
    {
        (TestVault vault, string source) = await CreateAsync();
        using (vault)
        {
            TestVault.UserKey bob = await vault.CreateUserKeyAsync("bob");
            await vault.RunAsync("grant", ("vpath", "/root/ws"), ("user-public", bob.PublicKeyPath), ("rights", "read,list"));
            using VaultClient client = vault.Client(bob);
            string a = await RevisionOf(client, "/root/ws/a.txt");

            IReadOnlyList<VaultChangeResult> results = await client.ApplyChangesAsync(
            [
                VaultChange.WriteFile("/root/ws/a.txt", Local(source, "a.txt", "bob"), a),
                VaultChange.WriteFile("/root/ws/new.txt", Local(source, "new.txt", "bob"), null),
                VaultChange.Delete("/root/ws/b.txt", null),
            ]);

            Assert.All(results, result => Assert.Equal(VaultChangeStatus.Denied, result.Status));
            Assert.Equal("a1", await vault.ReadTextAsync("/root/ws/a.txt"));
        }
    }

    [Fact]
    public async Task Delete_RefusesANonEmptyFolder_AndAcceptsAGoneOne()
    {
        (TestVault vault, string _) = await CreateAsync();
        using (vault)
        {
            using VaultClient client = vault.Client();

            IReadOnlyList<VaultChangeResult> results = await client.ApplyChangesAsync(
            [
                VaultChange.Delete("/root/ws", null),
                VaultChange.Delete("/root/ws/never-existed.txt", null),
            ]);

            Assert.Equal(VaultChangeStatus.Conflict, results[0].Status);
            Assert.Equal(VaultChangeStatus.Applied, results[1].Status);
            Assert.Equal("a1", await vault.ReadTextAsync("/root/ws/a.txt"));
        }
    }

    [Fact]
    public async Task FilesThenFolder_DeletesTheWholeTree()
    {
        (TestVault vault, string _) = await CreateAsync();
        using (vault)
        {
            using VaultClient client = vault.Client();

            IReadOnlyList<VaultChangeResult> results = await client.ApplyChangesAsync(
            [
                VaultChange.Delete("/root/ws/a.txt", await RevisionOf(client, "/root/ws/a.txt")),
                VaultChange.Delete("/root/ws/b.txt", await RevisionOf(client, "/root/ws/b.txt")),
                VaultChange.Delete("/root/ws", null),
            ]);

            Assert.All(results, result => Assert.Equal(VaultChangeStatus.Applied, result.Status));
            VaultSnapshot root = await client.GetSnapshotAsync("/root");
            Assert.DoesNotContain(root.Entries, entry => entry.Path.StartsWith("/root/ws", StringComparison.Ordinal));
            Assert.True((await client.VerifyReportAsync()).IsComplete);
        }
    }

    [Fact]
    public async Task MissingSourceFile_Fails_WithoutTouchingTheVault()
    {
        (TestVault vault, string source) = await CreateAsync();
        using (vault)
        {
            using VaultClient client = vault.Client();
            long before = (await client.VerifyReportAsync()).Generation;

            IReadOnlyList<VaultChangeResult> results = await client.ApplyChangesAsync(
                [VaultChange.WriteFile("/root/ws/ghost.txt", Path.Combine(source, "ghost.txt"), null)]);

            Assert.Equal(VaultChangeStatus.Failed, results[0].Status);
            Assert.Equal(before, (await client.VerifyReportAsync()).Generation);
        }
    }
}
