using TheVault.Api;
using TheVault.Models;
using TheVault.Services;
using Xunit;

namespace TheVault.Tests;

/// <summary>
/// Deleting moves items to the trash with their histories; they can be restored (with their versions),
/// purged, and they leave on their own after the retention period.
/// </summary>
public sealed class TrashTests
{
    private static ManualClock UseClock()
    {
        var clock = new ManualClock();
        VaultService.ClockOverride.Value = clock;
        return clock;
    }

    private static async Task<TestVault> CreateAsync()
    {
        TestVault vault = await TestVault.CreateInitializedAsync();
        await vault.RunAsync("mkdir", ("vpath", "/root/docs"));
        await vault.RunAsync("mkdir", ("vpath", "/root/docs/sub"));
        await vault.ImportTextAsync("/root/docs/a.txt", "a1");
        await vault.ImportTextAsync("/root/docs/sub/b.txt", "b");
        return vault;
    }

    private static int ObjectCount(TestVault vault) => Directory.GetFiles(Path.Combine(vault.VaultPath, "objects")).Length;

    private static async Task<bool> Exists(VaultClient client, string vpath) =>
        (await client.GetSnapshotAsync("/root")).Entries.Any(entry => entry.Path == vpath);

    [Fact]
    public async Task Delete_GoesToTheTrash_AndRestoreBringsItBackWithItsVersions()
    {
        ManualClock clock = UseClock();
        using TestVault vault = await CreateAsync();
        using VaultClient client = vault.Client();
        clock.Advance(TimeSpan.FromMinutes(20));
        await vault.WriteTextAsync("/root/docs/a.txt", "a2");
        int objects = ObjectCount(vault);

        await vault.RunAsync("delete", ("vpath", "/root/docs"));

        Assert.False(await Exists(client, "/root/docs"));
        Assert.Equal(objects, ObjectCount(vault));
        VaultTrashEntry entry = Assert.Single(await client.GetTrashAsync());
        Assert.Equal("/root/docs", entry.OriginalPath);
        Assert.Equal(4, entry.ItemCount); // docs, docs/sub, a.txt, b.txt
        Assert.True((await client.VerifyReportAsync()).IsComplete);

        string restored = await client.RestoreFromTrashAsync(entry.Id);

        Assert.Equal("/root/docs", restored);
        Assert.Equal("a2", await vault.ReadTextAsync("/root/docs/a.txt"));
        Assert.Equal("b", await vault.ReadTextAsync("/root/docs/sub/b.txt"));
        Assert.Single((await client.GetHistoryAsync("/root/docs/a.txt")).Versions);
        Assert.Empty(await client.GetTrashAsync());
        Assert.True((await client.VerifyReportAsync()).IsComplete);
    }

    [Fact]
    public async Task Restore_IntoATakenName_AddsRestored()
    {
        UseClock();
        using TestVault vault = await CreateAsync();
        using VaultClient client = vault.Client();
        await vault.RunAsync("delete", ("vpath", "/root/docs/a.txt"));
        await vault.ImportTextAsync("/root/docs/a.txt", "new");

        string restored = await client.RestoreFromTrashAsync((await client.GetTrashAsync()).Single().Id);

        Assert.Equal("/root/docs/a (restored).txt", restored);
        Assert.Equal("a1", await vault.ReadTextAsync(restored));
        Assert.Equal("new", await vault.ReadTextAsync("/root/docs/a.txt"));
    }

    [Fact]
    public async Task Restore_NeedsAnExistingFolder_OrAnotherTarget()
    {
        UseClock();
        using TestVault vault = await CreateAsync();
        using VaultClient client = vault.Client();
        await vault.RunAsync("delete", ("vpath", "/root/docs/sub/b.txt"));
        await vault.RunAsync("delete", ("vpath", "/root/docs"));
        VaultTrashEntry file = (await client.GetTrashAsync()).Single(entry => entry.OriginalPath == "/root/docs/sub/b.txt");

        await Assert.ThrowsAsync<InvalidOperationException>(() => client.RestoreFromTrashAsync(file.Id));
        string restored = await client.RestoreFromTrashAsync(file.Id, "/root");

        Assert.Equal("/root/b.txt", restored);
        Assert.Equal("b", await vault.ReadTextAsync("/root/b.txt"));
    }

    [Fact]
    public async Task Expired_Items_LeaveWithTheNextWrite()
    {
        ManualClock clock = UseClock();
        using TestVault vault = await CreateAsync();
        using VaultClient client = vault.Client();
        await vault.RunAsync("delete", ("vpath", "/root/docs"));
        int withTrash = ObjectCount(vault);

        clock.Advance(TimeSpan.FromDays(31));
        await vault.ImportTextAsync("/root/other.txt", "x");

        Assert.Empty(await client.GetTrashAsync());
        Assert.Equal(withTrash - 2 + 1, ObjectCount(vault));
        Assert.Equal(VaultMetadata.RsaCurrentVersion, vault.ReadMetadata().Version);
        Assert.True((await client.VerifyReportAsync()).IsComplete);
    }

    [Fact]
    public async Task PermanentDelete_BypassesTheTrash()
    {
        UseClock();
        using TestVault vault = await CreateAsync();
        using VaultClient client = vault.Client();

        await client.DeletePermanentlyAsync("/root/docs/a.txt");

        Assert.Empty(await client.GetTrashAsync());
        Assert.Equal(1, ObjectCount(vault));
    }

    [Fact]
    public async Task NoTrashDays_DeletesAtOnce()
    {
        UseClock();
        using TestVault vault = await CreateAsync();
        using VaultClient client = vault.Client();
        await client.SetRetentionAsync(new VaultRetentionPolicy(10, 15, 0));

        await vault.RunAsync("delete", ("vpath", "/root/docs/a.txt"));

        Assert.Empty(await client.GetTrashAsync());
        Assert.Equal(1, ObjectCount(vault));
    }

    [Fact]
    public async Task Purge_AndEmpty()
    {
        UseClock();
        using TestVault vault = await CreateAsync();
        TestVault.UserKey bob = await vault.CreateUserKeyAsync("bob");
        await vault.RunAsync("grant", ("vpath", "/root/docs"), ("user-public", bob.PublicKeyPath), ("rights", "read,list,delete"));
        using VaultClient client = vault.Client();
        await vault.RunAsync("delete", ("vpath", "/root/docs/a.txt"));
        await vault.RunAsync("delete", ("vpath", "/root/docs/sub"));
        List<VaultTrashEntry> entries = (await client.GetTrashAsync()).ToList();

        await client.PurgeFromTrashAsync(entries.Single(entry => entry.OriginalPath == "/root/docs/a.txt").Id);
        Assert.Single(await client.GetTrashAsync());

        using VaultClient bobClient = vault.Client(bob);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => bobClient.EmptyTrashAsync());
        await client.EmptyTrashAsync();
        Assert.Empty(await client.GetTrashAsync());
        Assert.Equal(0, ObjectCount(vault));
    }

    [Fact]
    public async Task Visibility_FollowsTheFolderAboveTheItem()
    {
        UseClock();
        using TestVault vault = await CreateAsync();
        await vault.RunAsync("mkdir", ("vpath", "/root/private"));
        await vault.ImportTextAsync("/root/private/secret.txt", "s");
        TestVault.UserKey bob = await vault.CreateUserKeyAsync("bob");
        await vault.RunAsync("grant", ("vpath", "/root/docs"), ("user-public", bob.PublicKeyPath), ("rights", "read,list"));
        await vault.RunAsync("delete", ("vpath", "/root/docs/a.txt"));
        await vault.RunAsync("delete", ("vpath", "/root/private/secret.txt"));

        using VaultClient bobClient = vault.Client(bob);
        IReadOnlyList<VaultTrashEntry> seen = await bobClient.GetTrashAsync();

        Assert.Equal(["/root/docs/a.txt"], seen.Select(entry => entry.OriginalPath));
        Assert.False(seen[0].CanPurge);
    }

    [Fact]
    public async Task FolderDeletedByAWorkspaceBatch_IsOneEntry()
    {
        UseClock();
        using TestVault vault = await CreateAsync();
        using VaultClient client = vault.Client();
        VaultSnapshot snapshot = await client.GetSnapshotAsync("/root/docs");
        string Revision(string path) => snapshot.Entries.Single(entry => entry.Path == path).Revision;

        IReadOnlyList<VaultChangeResult> results = await client.ApplyChangesAsync(
        [
            VaultChange.Delete("/root/docs/a.txt", Revision("/root/docs/a.txt")),
            VaultChange.Delete("/root/docs/sub/b.txt", Revision("/root/docs/sub/b.txt")),
            VaultChange.Delete("/root/docs/sub", null),
            VaultChange.Delete("/root/docs", null),
        ]);

        Assert.All(results, result => Assert.True(result.Applied));
        VaultTrashEntry entry = Assert.Single(await client.GetTrashAsync());
        Assert.Equal("/root/docs", entry.OriginalPath);
        Assert.Equal(4, entry.ItemCount);

        await client.RestoreFromTrashAsync(entry.Id);
        Assert.Equal("b", await vault.ReadTextAsync("/root/docs/sub/b.txt"));
    }
}
