using System.Security.Cryptography;
using System.Text.Json;
using TheVault.Models;
using TheVault.Security;
using TheVault.Serialization;
using Xunit;

namespace TheVault.Tests;

public sealed class GcmSivTests
{
    // RFC 8452, appendix C.2.
    [Theory]
    [InlineData("", "07f5f4169bbf55a8400cd47ea6fd400f")]
    [InlineData("0100000000000000", "c2ef328e5c71c83b843122130f7364b761e0b97427e3df28")]
    public void Aes256GcmSiv_MatchesRfc8452(string plaintextHex, string resultHex)
    {
        byte[] key = Convert.FromHexString("0100000000000000000000000000000000000000000000000000000000000000");
        byte[] nonce = Convert.FromHexString("030000000000000000000000");
        byte[] plaintext = Convert.FromHexString(plaintextHex);

        CryptoService.EncryptedBuffer result = CryptoService.EncryptGcmSiv(key, nonce, plaintext, []);

        byte[] ciphertextAndTag = [.. result.Ciphertext, .. result.Tag];
        Assert.Equal(Convert.FromHexString(resultHex), ciphertextAndTag);
        Assert.Equal(plaintext, CryptoService.DecryptGcmSiv(key, nonce, result.Ciphertext, result.Tag, []));
    }

    [Fact]
    public void Packets_AcceptLegacyGcmAndAuthenticateNewSivPackets()
    {
        byte[] key = CryptoService.RandomBytes(32);
        byte[] content = "content"u8.ToArray();
        byte[] aad = "object identity"u8.ToArray();
        EncryptedPacket legacy = CryptoService.EncryptAesGcm(key, content, aad);
        EncryptedPacket current = CryptoService.EncryptPacket(key, content, aad);

        Assert.Equal(CryptoService.GcmAlgorithm, legacy.Algorithm);
        Assert.Equal(CryptoService.GcmSivAlgorithm, current.Algorithm);
        Assert.Equal(content, CryptoService.DecryptPacket(key, legacy, aad));
        Assert.Equal(content, CryptoService.DecryptPacket(key, current, aad));
        Assert.Throws<AuthenticationTagMismatchException>(() => CryptoService.DecryptPacket(key, current, "different identity"u8.ToArray()));

        current.Algorithm = CryptoService.GcmAlgorithm;
        Assert.Throws<AuthenticationTagMismatchException>(() => CryptoService.DecryptPacket(key, current, aad));
        current.Algorithm = "unsupported";
        Assert.Throws<InvalidDataException>(() => CryptoService.DecryptPacket(key, current, aad));
    }

    [Fact]
    public async Task Vault_WritesGcmSivInAllSymmetricStores()
    {
        using TestVault vault = await TestVault.CreateInitializedAsync();
        await vault.WriteTextAsync("/root/sample.txt", "payload");

        VaultMetadata metadata = JsonSerializer.Deserialize<VaultMetadata>(
            await File.ReadAllTextAsync(Path.Combine(vault.VaultPath, "vault.json")), JsonOptions.Pretty)!;
        Assert.Equal(VaultMetadata.RsaGcmSivVersion, metadata.Version);
        Assert.Equal(CryptoService.GcmSivAlgorithm, metadata.EncryptedMeta!.Algorithm);
        Assert.Equal(CryptoService.GcmSivAlgorithm,
            (await ReadPacketAsync(Path.Combine(vault.VaultPath, "index.enc"))).Algorithm);

        foreach (string segment in Directory.GetFiles(Path.Combine(vault.VaultPath, "segments"), "*.seg"))
        {
            Assert.Equal(CryptoService.GcmSivAlgorithm, (await ReadPacketAsync(segment)).Algorithm);
        }

        string journal = Assert.Single(await File.ReadAllLinesAsync(Path.Combine(vault.VaultPath, "journal", "journal.log")));
        Assert.Equal(CryptoService.GcmSivAlgorithm, JsonSerializer.Deserialize<EncryptedPacket>(journal, JsonOptions.Compact)!.Algorithm);
        EncryptedKeyContainer key = JsonSerializer.Deserialize<EncryptedKeyContainer>(await File.ReadAllTextAsync(vault.KeyPath), JsonOptions.Pretty)!;
        Assert.Equal(CryptoService.GcmSivAlgorithm, key.PrivateKey.Algorithm);

        string objectPath = Assert.Single(Directory.GetFiles(Path.Combine(vault.VaultPath, "objects"), "*.blob"));
        Assert.Equal(4, (await File.ReadAllBytesAsync(objectPath))[4]); // object format v4 (chunk header bound into the AAD)
        Assert.Contains(await vault.RunAsync("verify"), line => line.Contains("1 file(s) authenticated", StringComparison.Ordinal));
    }

    private static async Task<EncryptedPacket> ReadPacketAsync(string path) =>
        JsonSerializer.Deserialize<EncryptedPacket>(await File.ReadAllTextAsync(path), JsonOptions.Pretty)!;
}
