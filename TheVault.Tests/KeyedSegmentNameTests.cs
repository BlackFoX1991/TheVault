using TheVault.Models;
using TheVault.Services;
using Xunit;

namespace TheVault.Tests;

/// <summary>
/// From format 13/14 on, node segment files are named by an HMAC of the folder path under a key derived
/// from the vault password, so the file names no longer let anyone confirm a guessed folder path. A vault
/// in format 11/12 (plain SHA-256 names) moves to keyed names with its first write.
/// </summary>
public sealed class KeyedSegmentNameTests
{
    private static readonly string[] FixtureFolders =
        ["/", "/root", "/root/shared", "/root/shared/deep", "/root/shared/deep/er", "/root/private", "/root/v011"];

    [Fact]
    public async Task NewVault_NamesSegmentsWithTheVaultKey()
    {
        using TestVault vault = await TestVault.CreateInitializedAsync();
        await vault.RunAsync("mkdir", ("vpath", "/root/projects"));

        Assert.Equal(VaultMetadata.RsaCurrentVersion, vault.ReadMetadata().Version);
        Assert.Equal(VaultMetadata.RsaKeyedSegmentsVersion, VaultMetadata.RsaCurrentVersion);
        string[] names = Directory.GetFiles(Path.Combine(vault.VaultPath, "segments")).Select(Path.GetFileName).ToArray()!;
        foreach (string folder in new[] { "/", "/root", "/root/projects" })
        {
            Assert.DoesNotContain(names, name => name.StartsWith(VaultNodeStore.HashDir(folder), StringComparison.Ordinal));
        }
        Assert.Contains(names, name => name.StartsWith(vault.SegmentHashOf("/root") + "-", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Format11Vault_IsReadAsIs_AndMovesToKeyedNamesWithItsFirstWrite()
    {
        using TestVault vault = TestVault.CreateFromFixture("format11");
        Assert.Equal(VaultMetadata.RsaPaddedObjectsVersion, vault.ReadMetadata().Version);
        string[] legacy = Directory.GetFiles(Path.Combine(vault.VaultPath, "segments")).Select(Path.GetFileName).ToArray()!;
        Assert.Equal("nested text", await vault.ReadTextAsync("/root/shared/deep/er/nested.txt"));
        Assert.Equal(VaultMetadata.RsaPaddedObjectsVersion, vault.ReadMetadata().Version);

        await vault.RunAsync("mkdir", ("vpath", "/root/new"));

        Assert.Equal(VaultMetadata.RsaCurrentVersion, vault.ReadMetadata().Version);
        HashSet<string> committed = vault.CommittedStateFiles();
        Assert.DoesNotContain(committed, file => legacy.Any(name => file == "segments/" + name));
        foreach (string folder in FixtureFolders)
        {
            Assert.DoesNotContain(committed, file => file.StartsWith("segments/" + VaultNodeStore.HashDir(folder), StringComparison.Ordinal));
        }

        Assert.Equal("shared text", await vault.ReadTextAsync("/root/shared/a.txt"));
        Assert.Equal("nested text", await vault.ReadTextAsAsync(vault.FixtureBob, "/root/shared/deep/er/nested.txt"));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => vault.ReadTextAsAsync(vault.FixtureBob, "/root/private/secret.txt"));
        List<string> verify = await vault.RunAsync("verify");
        Assert.Contains(verify, line => line.StartsWith("Journal integrity OK: 10 entries", StringComparison.Ordinal));
        Assert.Contains(verify, line => line.Contains("3 file(s) authenticated", StringComparison.Ordinal));

        // The plain-named segments are kept for one more commit, then collected.
        await vault.RunAsync("mkdir", ("vpath", "/root/newer"));
        string[] now = Directory.GetFiles(Path.Combine(vault.VaultPath, "segments")).Select(Path.GetFileName).ToArray()!;
        Assert.Empty(now.Intersect(legacy));
    }

    [Fact]
    public async Task PasswordRotation_RenamesEverySegment()
    {
        const string newPassword = "another vault password";
        using TestVault vault = await TestVault.CreateInitializedAsync();
        await vault.RunAsync("mkdir", ("vpath", "/root/projects"));
        string before = vault.SegmentHashOf("/root/projects");

        await vault.RunAsync("change-password", ("new-pass", newPassword));

        TheVault.Models.VaultMetadata metadata = vault.ReadDecryptedMetadata(newPassword);
        Assert.DoesNotContain(before, metadata.StateDigests.Keys);
        Assert.All(vault.CommittedStateFiles(newPassword).Where(file => file.StartsWith("segments/", StringComparison.Ordinal)),
            file => Assert.DoesNotContain(before, file, StringComparison.Ordinal));
    }
}
