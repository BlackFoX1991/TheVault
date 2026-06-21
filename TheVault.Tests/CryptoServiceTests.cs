using System.Security.Cryptography;
using System.Text;
using TheVault.Models;
using TheVault.Security;
using Xunit;

namespace TheVault.Tests;

public sealed class CryptoServiceTests
{
    [Fact]
    public void AesGcm_Roundtrip_RecoversPlaintext()
    {
        byte[] key = CryptoService.RandomBytes(32);
        byte[] plaintext = Encoding.UTF8.GetBytes("the quick brown fox");
        byte[] aad = Encoding.UTF8.GetBytes("context");

        EncryptedPacket packet = CryptoService.EncryptAesGcm(key, plaintext, aad);
        byte[] decrypted = CryptoService.DecryptAesGcm(key, packet, aad);

        Assert.Equal(plaintext, decrypted);
    }

    [Fact]
    public void AesGcm_WrongAad_FailsAuthentication()
    {
        byte[] key = CryptoService.RandomBytes(32);
        byte[] plaintext = Encoding.UTF8.GetBytes("payload");
        EncryptedPacket packet = CryptoService.EncryptAesGcm(key, plaintext, Encoding.UTF8.GetBytes("aad-a"));

        Assert.Throws<AuthenticationTagMismatchException>(
            () => CryptoService.DecryptAesGcm(key, packet, Encoding.UTF8.GetBytes("aad-b")));
    }

    [Fact]
    public void AesGcm_TamperedCiphertext_FailsAuthentication()
    {
        byte[] key = CryptoService.RandomBytes(32);
        EncryptedPacket packet = CryptoService.EncryptAesGcm(key, Encoding.UTF8.GetBytes("payload"));

        byte[] cipher = Convert.FromBase64String(packet.CipherBase64);
        cipher[0] ^= 0xFF;
        packet.CipherBase64 = Convert.ToBase64String(cipher);

        Assert.Throws<AuthenticationTagMismatchException>(() => CryptoService.DecryptAesGcm(key, packet));
    }

    [Fact]
    public void DeriveKey_IsDeterministicForSameSalt_AndDiffersAcrossSalts()
    {
        KdfInfo kdf = CryptoService.NewKdf();
        byte[] a = CryptoService.DeriveKey("pw", kdf);
        byte[] b = CryptoService.DeriveKey("pw", kdf);
        Assert.Equal(a, b);

        KdfInfo other = CryptoService.NewKdf();
        byte[] c = CryptoService.DeriveKey("pw", other);
        Assert.NotEqual(a, c);
    }

    [Fact]
    public void RsaKeyWrap_Roundtrip_RecoversFileKey()
    {
        using RSA rsa = CryptoService.CreateRsa(2048);
        string publicPem = CryptoService.ExportPublicPem(rsa);
        byte[] fileKey = CryptoService.RandomBytes(32);

        byte[] wrapped = CryptoService.WrapKeyForPublicKey(fileKey, publicPem);
        byte[] unwrapped = CryptoService.UnwrapKeyWithPrivateKey(Convert.ToBase64String(wrapped), rsa);

        Assert.Equal(fileKey, unwrapped);
    }

    [Fact]
    public void SignAndVerifyOperation_RoundtripsAndRejectsTampering()
    {
        using RSA rsa = CryptoService.CreateRsa(2048);
        string publicPem = CryptoService.ExportPublicPem(rsa);
        string operation = "{\"type\":\"write\",\"path\":\"/a\"}";

        string signature = CryptoService.SignOperation(rsa, operation);

        Assert.True(CryptoService.VerifyOperation(publicPem, operation, signature));
        Assert.False(CryptoService.VerifyOperation(publicPem, operation + " ", signature));
        Assert.False(CryptoService.VerifyOperation(publicPem, operation, signatureBase64: string.Empty));
    }

    [Fact]
    public void EncryptedPrivateKey_LoadsWithCorrectPassword_AndRejectsWrongOne()
    {
        string path = Path.Combine(Path.GetTempPath(), "thevault-tests", Guid.NewGuid().ToString("N"), "k.json");
        try
        {
            using (RSA rsa = CryptoService.CreateRsa(2048))
            {
                CryptoService.SaveEncryptedPrivateKey(path, rsa, "right");
            }

            using RSA loaded = CryptoService.LoadPrivateKey(path, "right");
            Assert.NotNull(loaded);

            Assert.ThrowsAny<CryptographicException>(() => CryptoService.LoadPrivateKey(path, "wrong"));
        }
        finally
        {
            string? dir = Path.GetDirectoryName(path);
            if (dir is not null && Directory.Exists(dir))
            {
                Directory.Delete(dir, recursive: true);
            }
        }
    }
}
