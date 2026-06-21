using TheVault.Models;
using TheVault.Security;
using TheVault.Services;
using TheVault.Vfs;
using Xunit;

namespace TheVault.Tests;

public sealed class NodeCountTests
{
    // --- White-box: the maintained counter (baseline + delta) ----------------------------------

    private sealed class StoreFixture : IDisposable
    {
        public string Dir { get; }
        public byte[] SegmentKey { get; } = CryptoService.RandomBytes(32);

        public StoreFixture()
        {
            Dir = Path.Combine(Path.GetTempPath(), "thevault-tests", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Dir);
        }

        public VaultNodeStore NewStore(long? baseline) =>
            new(Dir, SegmentKey, "vault-id", expectedDigests: null, verifyDigests: false, baselineCount: baseline);

        public void Dispose()
        {
            if (Directory.Exists(Dir))
            {
                Directory.Delete(Dir, recursive: true);
            }
        }
    }

    private static VfsNode Dir(string path) => new()
    {
        Type = "dir",
        Name = VfsPath.NameOf(path),
        Path = path,
        ParentPath = VfsPath.ParentOf(path),
    };

    [Fact]
    public void AddOverwriteRemove_TrackCountWithoutBaseline()
    {
        using StoreFixture fixture = new();
        VaultNodeStore store = fixture.NewStore(baseline: null);

        store["/"] = Dir("/");
        store["/a"] = Dir("/a");
        store["/b"] = Dir("/b");
        Assert.Equal(3, store.Count);

        // Overwriting an existing path must not change the count.
        store["/b"] = Dir("/b");
        Assert.Equal(3, store.Count);

        Assert.True(store.Remove("/b"));
        Assert.Equal(2, store.Count);

        // Removing a non-existent path is a no-op for the count.
        Assert.False(store.Remove("/does-not-exist"));
        Assert.Equal(2, store.Count);
    }

    [Fact]
    public void Count_WithBaseline_IsServedWithoutLoadingSegments()
    {
        using StoreFixture fixture = new();
        // No segment files exist on disk; a known baseline must still be reported (no I/O, no fallback).
        VaultNodeStore store = fixture.NewStore(baseline: 42);
        Assert.Equal(42, store.Count);

        store["/"] = Dir("/");
        Assert.Equal(43, store.Count);
    }

    // --- Integration: persisted count stays exact across operations and reopen -----------------

    [Fact]
    public async Task PersistedNodeCount_MatchesEnumeration_AfterMutationsAndReopen()
    {
        using TestVault vault = await TestVault.CreateInitializedAsync();
        // init creates "/" and "/root" => 2 nodes.
        await vault.RunAsync("mkdir", ("vpath", "/root/a"));
        await vault.RunAsync("mkdir", ("vpath", "/root/b"));
        await vault.WriteTextAsync("/root/a/f.txt", "content");
        // 5 nodes now: /, /root, /root/a, /root/b, /root/a/f.txt
        await vault.RunAsync("delete", ("vpath", "/root/b"));
        // 4 nodes.

        // Reopen: the overview's count is served from the persisted maintained counter.
        VaultOverview overview = await vault.GetOverviewAsync();
        Assert.Equal(4, overview.NodeCount);

        // Cross-check against verify, which forces a full node enumeration and reports that count.
        List<string> verifyOutput = await vault.RunAsync("verify");
        Assert.Contains(verifyOutput, line => line.Contains("index + 4 node(s)", StringComparison.Ordinal));
    }
}
