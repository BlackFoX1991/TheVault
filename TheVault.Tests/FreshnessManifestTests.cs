using Xunit;

namespace TheVault.Tests;

public sealed class FreshnessManifestTests
{
    private static string IndexPath(TestVault vault) => Path.Combine(vault.VaultPath, "index.enc");

    [Fact]
    public async Task RolledBackIndex_IsDetectedAsFreshnessMismatch()
    {
        using TestVault vault = await TestVault.CreateInitializedAsync();
        await vault.RunAsync("mkdir", ("vpath", "/root/a"));

        // Snapshot the index after state A, then advance to state B (rewrites index + manifest digest).
        byte[] indexAtStateA = await File.ReadAllBytesAsync(IndexPath(vault));
        await vault.RunAsync("mkdir", ("vpath", "/root/b"));

        // Roll the index file (only) back to state A; the metadata still anchors state B's digest.
        await File.WriteAllBytesAsync(IndexPath(vault), indexAtStateA);

        await Assert.ThrowsAsync<InvalidDataException>(() => vault.RunAsync("verify"));
    }

    [Fact]
    public async Task RepairReblessesOnDiskState_AfterWhichVerifyPasses()
    {
        using TestVault vault = await TestVault.CreateInitializedAsync();
        await vault.RunAsync("mkdir", ("vpath", "/root/a"));
        byte[] indexAtStateA = await File.ReadAllBytesAsync(IndexPath(vault));
        await vault.RunAsync("mkdir", ("vpath", "/root/b"));
        await File.WriteAllBytesAsync(IndexPath(vault), indexAtStateA);

        // Sanity: the rollback is currently detected.
        await Assert.ThrowsAsync<InvalidDataException>(() => vault.RunAsync("verify"));

        // Repair re-blesses whatever is on disk (recovery-after-crash semantics).
        await vault.RunAsync("verify", ("repair", "true"));

        // After repair the vault verifies cleanly again.
        List<string> output = await vault.RunAsync("verify");
        Assert.Contains(output, line => line.Contains("State integrity OK", StringComparison.Ordinal));
    }
}
