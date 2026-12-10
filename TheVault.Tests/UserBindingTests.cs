using TheVault.Models;
using TheVault.Security;
using TheVault.Services;
using TheVault.Vfs;
using Xunit;

namespace TheVault.Tests;

/// <summary>
/// Anyone with the vault password can rewrite the user table and the owner fields. These tests play
/// such an insider and check that key substitution is caught instead of silently trusted.
/// </summary>
public sealed class UserBindingTests
{
    private static async Task<(TestVault Vault, TestVault.UserKey Bob, string CarolPem)> CreateSharedVaultAsync()
    {
        TestVault vault = await TestVault.CreateInitializedAsync();
        TestVault.UserKey bob = await vault.CreateUserKeyAsync("bob");
        TestVault.UserKey carol = await vault.CreateUserKeyAsync("carol");
        await vault.RunAsync("mkdir", ("vpath", "/root/shared"));
        await vault.RunAsync("grant", ("vpath", "/root/shared"), ("user-public", bob.PublicKeyPath), ("rights", "read,list"));
        return (vault, bob, await File.ReadAllTextAsync(carol.PublicKeyPath));
    }

    [Fact]
    public async Task SwappedUserPublicKey_IsRejected()
    {
        (TestVault vault, TestVault.UserKey bob, string carolPem) = await CreateSharedVaultAsync();
        using (vault)
        {
            string bobId = CryptoService.Sha256Hex(await File.ReadAllTextAsync(bob.PublicKeyPath));
            await VaultService.MutateStateAsInsiderAsync(vault.VaultPath, TestVault.Password,
                (_, index) => index.Users[bobId].PublicPem = carolPem);

            InvalidDataException ex = await Assert.ThrowsAsync<InvalidDataException>(() => vault.RunAsync("ls", ("vpath", "/root")));
            Assert.Contains("user table tampered", ex.Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task SwappedOwnerPublicKey_IsRejected()
    {
        (TestVault vault, _, string carolPem) = await CreateSharedVaultAsync();
        using (vault)
        {
            await VaultService.MutateStateAsInsiderAsync(vault.VaultPath, TestVault.Password,
                (metadata, _) => metadata.OwnerPublicPem = carolPem);

            await Assert.ThrowsAsync<InvalidDataException>(() => vault.RunAsync("ls", ("vpath", "/root")));
        }
    }

    [Fact]
    public async Task ReplacedOwner_IsReportedByTheAnchor()
    {
        (TestVault vault, _, string carolPem) = await CreateSharedVaultAsync();
        using (vault)
        {
            string carolId = CryptoService.Sha256Hex(carolPem);
            await VaultService.MutateStateAsInsiderAsync(vault.VaultPath, TestVault.Password, (metadata, index) =>
            {
                metadata.OwnerId = carolId;
                metadata.OwnerPublicPem = carolPem;
                metadata.Generation++;
                index.Users[carolId] = new UserEntry { Id = carolId, Name = "carol", PublicPem = carolPem };
            });

            InvalidDataException ex = await Assert.ThrowsAsync<InvalidDataException>(() => vault.RunAsync("ls", ("vpath", "/root")));
            Assert.Contains("Owner key changed", ex.Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void ExcessiveKdfParameters_AreRejectedBeforeDerivation()
    {
        KdfInfo kdf = CryptoService.NewKdf();
        kdf.MemoryKiB = int.MaxValue;
        Assert.Throws<InvalidDataException>(() => CryptoService.DeriveKey("password", kdf));

        kdf = CryptoService.NewKdf();
        kdf.Iterations = 1_000_000;
        Assert.Throws<InvalidDataException>(() => CryptoService.DeriveKey("password", kdf));

        kdf = CryptoService.NewKdf();
        kdf.KeyBytes = 1 << 30;
        Assert.Throws<InvalidDataException>(() => CryptoService.DeriveKey("password", kdf));
    }

    [Fact]
    public async Task NewNames_UseAFixedCharacterSet_ExistingPathsAreNotRevalidated()
    {
        Assert.Equal("/root/a:b", VfsPath.Normalize("/root/a:b"));
        Assert.Throws<ArgumentException>(() => VfsPath.ValidateNewName("/root/a:b"));
        Assert.Throws<ArgumentException>(() => VfsPath.ValidateNewName("/root/tab\there"));
        VfsPath.ValidateNewName("/root/ordinary name (1).txt");

        using TestVault vault = await TestVault.CreateInitializedAsync();
        await Assert.ThrowsAsync<ArgumentException>(() => vault.RunAsync("mkdir", ("vpath", "/root/bad|name")));
        await Assert.ThrowsAsync<ArgumentException>(() => vault.WriteTextAsync("/root/bad?.txt", "x"));
    }
}
