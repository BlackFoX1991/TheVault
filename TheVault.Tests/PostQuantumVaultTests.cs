using System.Security.Cryptography;
using TheVault.Models;
using TheVault.Security;
using TheVault.Services;
using Xunit;

namespace TheVault.Tests;

public sealed class PostQuantumVaultTests
{
    [Fact]
    public void PostQuantumKey_ExportsStandardPublicKeysFromSeeds()
    {
        // The reference bundle was generated with OpenSSL 3.6.3 using the same two seeds.
        byte[] seeds = Enumerable.Range(0, 96).Select(value => (byte)value).ToArray();
        using PostQuantumKey key = PostQuantumKey.ImportPrivateSeeds(seeds);
        byte[] publicKeys = new byte[PostQuantumKey.PublicKeySize];
        key.ExportPublicKeys(publicKeys);

        Assert.Equal("C972852B7423D8D94959493CD56FC31BEEF61F9382A1D715FA6AC3DBC6A669A0",
            Convert.ToHexString(SHA256.HashData(publicKeys)));

        byte[] exportedSeeds = new byte[PostQuantumKey.PrivateSeedSize];
        key.ExportPrivateSeeds(exportedSeeds);
        Assert.Equal(seeds, exportedSeeds);
    }

    [Fact]
    public async Task PostQuantumVault_RoundTripsSharesAndVerifiesAfterPasswordRotation()
    {
        using TestVault vault = TestVault.CreateEmpty();
        await vault.RunAsync("init", ("profile", "post-quantum"));
        VaultOverview overview = await vault.GetOverviewAsync();
        Assert.Equal(VaultCryptoProfile.PostQuantum, overview.CryptoProfile);
        Assert.Equal(VaultMetadata.PostQuantumCurrentVersion, overview.Version);
        await vault.RunAsync("mkdir", ("vpath", "/root/shared"));
        await vault.WriteTextAsync("/root/shared/data.txt", "owner payload");

        VaultService service = new();
        string memberKey = Path.Combine(vault.Root, "member.key.json");
        await service.KeyGenAsync(vault.Cli("keygen", ("key", memberKey), ("profile", "post-quantum")));
        string memberPublic = CryptoService.GetPublicKeySidecarPath(memberKey);
        string exportedPublic = Path.Combine(vault.Root, "member-export.pub.pem");
        await service.ExportPublicKeyAsync(vault.Cli("public-key", ("key", memberKey), ("out", exportedPublic)));
        Assert.Equal(await File.ReadAllTextAsync(memberPublic), await File.ReadAllTextAsync(exportedPublic));

        await service.GrantAsync(vault.Cli("grant", ("vpath", "/root/shared"),
            ("user-public", exportedPublic), ("rights", "read,write,list")));
        byte[] content = await service.ReadFileBytesAsync(vault.Cli("cat", ("vpath", "/root/shared/data.txt"), ("key", memberKey)));
        Assert.Equal("owner payload"u8.ToArray(), content);

        await service.WriteFileAsync(vault.Cli("write", ("vpath", "/root/shared/data.txt"), ("key", memberKey), ("text", "member payload")));
        Assert.Equal("member payload", await vault.ReadTextAsync("/root/shared/data.txt"));

        const string newKeyPassword = "new post-quantum key password";
        await service.ChangeKeyPasswordAsync(vault.Cli("change-key-password", ("key", memberKey), ("new-pass", newKeyPassword)));
        await service.VerifyAsync(vault.Cli("verify", ("key", memberKey), ("key-pass", newKeyPassword)));

        const string newVaultPassword = "new post-quantum vault password";
        await vault.RunAsync("change-password", ("new-pass", newVaultPassword));
        List<string> report = await vault.RunAsync("verify", ("pass", newVaultPassword), ("key-pass", TestVault.Password));
        Assert.Contains(report, line => line.Contains("Journal integrity OK", StringComparison.Ordinal));
        Assert.Contains(report, line => line.Contains("1 file(s) authenticated", StringComparison.Ordinal));
    }

    [Fact]
    public async Task RsaAndPostQuantumKeys_AreRejectedInTheOtherVaultProfile()
    {
        using TestVault rsaVault = await TestVault.CreateInitializedAsync();
        using TestVault pqVault = TestVault.CreateEmpty();
        await pqVault.RunAsync("init", ("profile", "post-quantum"));
        await pqVault.WriteTextAsync("/root/example.txt", "preserve");
        Assert.Equal(VaultCryptoProfile.Rsa, (await rsaVault.GetOverviewAsync()).CryptoProfile);
        VaultService service = new();

        await Assert.ThrowsAsync<InvalidDataException>(() => service.GrantAsync(pqVault.Cli("grant",
            ("vpath", "/root/example.txt"), ("user-public", CryptoService.GetPublicKeySidecarPath(rsaVault.KeyPath)))));
        await Assert.ThrowsAsync<InvalidDataException>(() => service.GrantAsync(rsaVault.Cli("grant",
            ("vpath", "/root"), ("user-public", CryptoService.GetPublicKeySidecarPath(pqVault.KeyPath)))));
        await Assert.ThrowsAsync<InvalidDataException>(() => service.GetOverviewAsync(pqVault.Cli("info", ("key", rsaVault.KeyPath))));
        await Assert.ThrowsAsync<InvalidDataException>(() => pqVault.RunAsync("init", ("force", "true"), ("profile", "rsa")));
        Assert.Equal("preserve", await pqVault.ReadTextAsync("/root/example.txt"));

        using TestVault fromExistingKey = TestVault.CreateEmpty();
        await fromExistingKey.RunAsync("init", ("key", pqVault.KeyPath));
        Assert.Equal(VaultCryptoProfile.PostQuantum,
            (await service.GetOverviewAsync(fromExistingKey.Cli("info", ("key", pqVault.KeyPath)))).CryptoProfile);
    }

    [Fact]
    public void PostQuantumIdentity_RejectsInvalidSignatureAndDamagedKeyEnvelope()
    {
        using VaultIdentity privateKey = VaultIdentity.Generate(VaultCryptoProfile.PostQuantum);
        using VaultIdentity publicKey = VaultIdentity.ImportPublicKey(privateKey.ExportPublicKey());
        string signature = privateKey.Sign("journal message");
        Assert.True(publicKey.Verify("journal message", signature));
        Assert.False(publicKey.Verify("changed journal message", signature));

        byte[] fileKey = RandomNumberGenerator.GetBytes(32);
        KeySlot slot = publicKey.WrapFileKey(fileKey, ["read"]);
        Assert.Equal(VaultIdentity.PostQuantumWrapAlgorithm, slot.Algorithm);
        Assert.Equal(fileKey, privateKey.UnwrapFileKey(slot));
        byte[] envelope = Convert.FromBase64String(slot.WrappedKeyBase64);
        envelope[^1] ^= 1;
        slot.WrappedKeyBase64 = Convert.ToBase64String(envelope);
        Assert.Throws<AuthenticationTagMismatchException>(() => privateKey.UnwrapFileKey(slot));
    }
}
