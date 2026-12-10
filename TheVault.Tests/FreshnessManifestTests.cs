using TheVault.Services;
using Xunit;

namespace TheVault.Tests;

/// <summary>
/// The freshness manifest in vault.json pins the digest of the index and of every node segment. In
/// layout 2 no crash can produce a mismatch (files are never overwritten), so a mismatch is always
/// reported as damage and 'verify --repair' only collects garbage; it never re-blesses. Layout 1
/// (v0.8 vaults that have not been written yet) keeps the old re-bless repair.
/// </summary>
public sealed class FreshnessManifestTests
{
    [Fact]
    public async Task RolledBackSegment_IsDetected_AsDamage()
    {
        using TestVault vault = await TestVault.CreateInitializedAsync();
        await vault.RunAsync("mkdir", ("vpath", "/root/a"));
        byte[] rootSegmentAtStateA = await File.ReadAllBytesAsync(vault.SegmentPathOf("/root"));
        await vault.RunAsync("mkdir", ("vpath", "/root/b"));

        // Put the old (validly encrypted) content under the name the manifest now expects.
        await File.WriteAllBytesAsync(vault.SegmentPathOf("/root"), rootSegmentAtStateA);

        InvalidDataException error = await Assert.ThrowsAsync<InvalidDataException>(() => vault.RunAsync("verify"));
        Assert.Contains("state manifest", error.Message);
        Assert.Contains("tampered with or its storage is damaged", error.Message);
        Assert.DoesNotContain("verify --repair", error.Message);
    }

    [Fact]
    public async Task RolledBackIndex_IsDetected_AsDamage()
    {
        using TestVault vault = await TestVault.CreateInitializedAsync();
        byte[] indexAtStateA = await File.ReadAllBytesAsync(vault.IndexPath);
        TestVault.UserKey bob = await vault.CreateUserKeyAsync("bob");
        await vault.RunAsync("grant", ("vpath", "/root"), ("user-public", bob.PublicKeyPath), ("rights", "read,list"));
        string indexAtStateB = vault.IndexPath;
        Assert.NotEqual(indexAtStateA, await File.ReadAllBytesAsync(indexAtStateB));

        await File.WriteAllBytesAsync(indexAtStateB, indexAtStateA);

        InvalidDataException error = await Assert.ThrowsAsync<InvalidDataException>(() => vault.RunAsync("ls", ("vpath", "/root")));
        Assert.Contains("Encrypted index does not match the state manifest", error.Message);
    }

    [Fact]
    public async Task Repair_DoesNotRebless_TamperedLayout2State()
    {
        using TestVault vault = await TestVault.CreateInitializedAsync();
        await vault.RunAsync("mkdir", ("vpath", "/root/a"));
        byte[] rootSegmentAtStateA = await File.ReadAllBytesAsync(vault.SegmentPathOf("/root"));
        await vault.RunAsync("mkdir", ("vpath", "/root/b"));
        await File.WriteAllBytesAsync(vault.SegmentPathOf("/root"), rootSegmentAtStateA);

        await Assert.ThrowsAsync<InvalidDataException>(() => vault.RunAsync("verify", ("repair", "true")));
        await Assert.ThrowsAsync<InvalidDataException>(() => vault.RunAsync("verify"));
    }

    [Fact]
    public async Task Repair_RemovesUnreferencedFiles_AndKeepsTheCommittedState()
    {
        using TestVault vault = await TestVault.CreateInitializedAsync();
        await vault.WriteTextAsync("/root/a.txt", "payload");
        string referencedObject = Assert.Single(Directory.GetFiles(Path.Combine(vault.VaultPath, "objects")));
        string hex = new('a', 32);
        string[] planted =
        {
            Path.Combine(vault.VaultPath, "segments", VaultNodeStore.HashDir("/root/x") + "-" + hex + ".seg"),
            Path.Combine(vault.VaultPath, "segments", "whatever.seg.tmp-" + hex),
            Path.Combine(vault.VaultPath, "index-" + hex + ".enc"),
            Path.Combine(vault.VaultPath, "vault.json.tmp-" + hex),
            Path.Combine(vault.VaultPath, "journal", "journal-" + hex + ".log"),
            Path.Combine(vault.VaultPath, "objects", Guid.NewGuid().ToString("N") + ".blob"),
        };
        foreach (string file in planted)
        {
            await File.WriteAllTextAsync(file, "orphan");
        }

        string untouched = Path.Combine(vault.VaultPath, "objects", "notes.txt");
        await File.WriteAllTextAsync(untouched, "not an object name");

        List<string> output = await vault.RunAsync("verify", ("repair", "true"));

        Assert.Contains(output, line => line.Contains("nothing had to be re-blessed", StringComparison.Ordinal));
        Assert.Contains(output, line => line.Contains("Removed 5 unreferenced state file(s) and 1 orphaned file object(s).", StringComparison.Ordinal));
        Assert.All(planted, file => Assert.False(File.Exists(file), file));
        Assert.True(File.Exists(referencedObject));
        Assert.True(File.Exists(untouched));
        Assert.Equal("payload", await vault.ReadTextAsync("/root/a.txt"));
        Assert.Contains(await vault.RunAsync("verify"), line => line.Contains("1 file(s) authenticated", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Layout1_ManifestMismatch_StillPointsToRepair()
    {
        using TestVault vault = TestVault.CreateFromFixture("v0.8");
        string segment = Path.Combine(vault.VaultPath, "segments", VaultNodeStore.HashDir("/root") + ".seg");
        string otherSegment = Path.Combine(vault.VaultPath, "segments", VaultNodeStore.HashDir("/root/shared") + ".seg");
        // Any other validly encrypted segment content is "not the expected digest" for layout 1.
        await File.WriteAllBytesAsync(segment, await File.ReadAllBytesAsync(otherSegment));

        InvalidDataException error = await Assert.ThrowsAsync<InvalidDataException>(() => vault.RunAsync("verify"));
        Assert.Contains("verify --repair", error.Message);
    }
}
