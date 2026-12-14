using Org.BouncyCastle.Crypto;
using Org.BouncyCastle.Crypto.Modes;
using Org.BouncyCastle.Crypto.Parameters;

namespace TheVault.Security;

public static partial class CryptoService
{
    internal const string GcmAlgorithm = "AES-256-GCM";
    internal const string GcmSivAlgorithm = "AES-256-GCM-SIV";
    private const string PacketKeyContext = "TheVault.PacketKey:v1:AES-256-GCM-SIV";
    private const int AeadNonceBytes = 12;
    private const int AeadTagBytes = 16;

    internal static EncryptedPacket EncryptPacket(byte[] key, byte[] plaintext, byte[]? aad = null)
    {
        byte[] packetKey = DeriveGcmSivKey(key, PacketKeyContext);
        try
        {
            return CreatePacket(EncryptGcmSiv(packetKey, plaintext, aad), GcmSivAlgorithm, aad);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(packetKey);
        }
    }

    /// <summary>
    /// <see cref="EncryptPacket"/> for a JSON document, padded to its size class first
    /// (<see cref="SizePadding.PadJson"/>) so the ciphertext does not reveal the exact document length.
    /// </summary>
    internal static EncryptedPacket EncryptJsonPacket(byte[] key, byte[] json, byte[]? aad = null)
    {
        byte[] padded = SizePadding.PadJson(json);
        try
        {
            return EncryptPacket(key, padded, aad);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(padded);
        }
    }

    internal static byte[] DecryptPacket(byte[] key, EncryptedPacket packet, byte[]? aad = null)
    {
        if (packet.Algorithm == GcmAlgorithm)
        {
            return DecryptAesGcm(key, packet, aad);
        }

        if (packet.Algorithm != GcmSivAlgorithm)
        {
            throw new InvalidDataException($"Unsupported packet encryption algorithm: {packet.Algorithm}.");
        }

        byte[] packetKey = DeriveGcmSivKey(key, PacketKeyContext);
        try
        {
            return DecryptGcmSiv(packetKey, Convert.FromBase64String(packet.NonceBase64),
                Convert.FromBase64String(packet.CipherBase64), Convert.FromBase64String(packet.TagBase64), aad);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(packetKey);
        }
    }

    internal static byte[] DeriveGcmSivKey(byte[] key, string context)
    {
        if (key.Length != 32)
        {
            throw new ArgumentException("AES-256-GCM-SIV requires a 32-byte key.");
        }

        return DeriveSubKey(key, context);
    }

    internal static EncryptedBuffer EncryptGcmSiv(byte[] key, byte[] plaintext, byte[]? aad = null) =>
        EncryptGcmSiv(key, RandomBytes(AeadNonceBytes), plaintext, aad);

    internal static EncryptedBuffer EncryptGcmSiv(byte[] key, byte[] nonce, byte[] plaintext, byte[]? aad)
    {
        GcmSivBlockCipher cipher = CreateGcmSivCipher(true, key, nonce, aad);
        byte[] output = new byte[plaintext.Length + AeadTagBytes];
        try
        {
            int written = cipher.ProcessBytes(plaintext.AsSpan(), output.AsSpan());
            cipher.DoFinal(output.AsSpan(written));
            return new EncryptedBuffer(nonce, output[..plaintext.Length], output[plaintext.Length..]);
        }
        finally
        {
            cipher.Reset();
        }
    }

    internal static byte[] DecryptGcmSiv(byte[] key, byte[] nonce, byte[] ciphertext, byte[] tag, byte[]? aad = null)
    {
        if (tag.Length != AeadTagBytes)
        {
            throw new InvalidDataException("Invalid AES-GCM-SIV authentication tag length.");
        }

        GcmSivBlockCipher cipher = CreateGcmSivCipher(false, key, nonce, aad);
        byte[] plaintext = new byte[ciphertext.Length];
        try
        {
            int written = cipher.ProcessBytes(ciphertext.AsSpan(), plaintext.AsSpan());
            written += cipher.ProcessBytes(tag.AsSpan(), plaintext.AsSpan(written));
            cipher.DoFinal(plaintext.AsSpan(written));
            return plaintext;
        }
        catch (InvalidCipherTextException ex)
        {
            CryptographicOperations.ZeroMemory(plaintext);
            throw new AuthenticationTagMismatchException("AES-GCM-SIV authentication failed.", ex);
        }
        finally
        {
            cipher.Reset();
        }
    }

    private static GcmSivBlockCipher CreateGcmSivCipher(bool encrypt, byte[] key, byte[] nonce, byte[]? aad)
    {
        if (key.Length != 32 || nonce.Length != AeadNonceBytes)
        {
            throw new ArgumentException("AES-256-GCM-SIV requires a 32-byte key and a 12-byte nonce.");
        }

        GcmSivBlockCipher cipher = new();
        cipher.Init(encrypt, new AeadParameters(new KeyParameter(key), AeadTagBytes * 8, nonce, aad));
        return cipher;
    }
}
