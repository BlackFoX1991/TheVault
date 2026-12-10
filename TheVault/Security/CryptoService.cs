using System.Runtime.CompilerServices;
using Konscious.Security.Cryptography;

namespace TheVault.Security;

public static partial class CryptoService
{
    public const int AesKeyBytes = 32;

    public const int NonceBytes = 12;

    public const int TagBytes = 16;

    public const string Argon2idAlgorithm = "Argon2id";
    public const string Pbkdf2Algorithm = "PBKDF2-HMAC-SHA256";

    public static byte[] RandomBytes(int count)
    {
        byte[] array = new byte[count];
        RandomNumberGenerator.Fill(array);
        return array;
    }

    /// <summary>
    /// Derives the master key from the password using the algorithm recorded in the KDF info.
    /// New vaults/keys use Argon2id (memory-hard, GPU-resistant); the PBKDF2 branch is kept so
    /// older containers stay readable.
    /// </summary>
    // Upper bounds for KDF parameters read from disk. vault.json and key containers are parsed
    // before anything is authenticated (the KDF output is what authenticates them), so without a cap
    // a crafted file could demand terabytes of memory or years of CPU before the MAC check can fail.
    // The limits sit far above any sane setting (the default is 64 MiB / 3 passes).
    internal const int MaxArgon2MemoryKiB = 4 * 1024 * 1024;
    internal const int MaxArgon2Iterations = 64;
    internal const int MaxArgon2Parallelism = 64;
    internal const int MaxPbkdf2Iterations = 10_000_000;
    internal const int MaxSaltBytes = 1024;

    /// <summary>Rejects KDF parameters outside the supported range, before any work is done.</summary>
    internal static void ValidateKdfParameters(KdfInfo kdf)
    {
        ArgumentNullException.ThrowIfNull(kdf);
        if (kdf.KeyBytes != AesKeyBytes)
        {
            throw new InvalidDataException($"Unsupported KDF output length: {kdf.KeyBytes} bytes.");
        }

        if (string.IsNullOrEmpty(kdf.SaltBase64) || kdf.SaltBase64.Length > (MaxSaltBytes + 2) / 3 * 4)
        {
            throw new InvalidDataException("KDF salt is missing or too long.");
        }

        switch (kdf.Algorithm)
        {
            case Argon2idAlgorithm:
                if (kdf.MemoryKiB > MaxArgon2MemoryKiB || kdf.Iterations > MaxArgon2Iterations || kdf.Parallelism > MaxArgon2Parallelism)
                {
                    throw new InvalidDataException(
                        $"Argon2id parameters out of range (memory {kdf.MemoryKiB} KiB, iterations {kdf.Iterations}, parallelism {kdf.Parallelism}).");
                }

                break;

            case Pbkdf2Algorithm:
                if (kdf.Iterations is < 1 or > MaxPbkdf2Iterations)
                {
                    throw new InvalidDataException($"PBKDF2 iteration count out of range: {kdf.Iterations}.");
                }

                break;

            default:
                throw new InvalidDataException("Unsupported KDF algorithm: " + kdf.Algorithm);
        }
    }

    /// <summary>Test seam: when set, counts the password derivations of the current async flow.</summary>
    internal static readonly AsyncLocal<StrongBox<int>?> DeriveKeyCounter = new();

    public static byte[] DeriveKey(string password, KdfInfo kdf)
    {
        if (string.IsNullOrEmpty(password))
        {
            throw new ArgumentException("Password must not be empty.");
        }

        if (DeriveKeyCounter.Value is { } counter)
        {
            Interlocked.Increment(ref counter.Value);
        }

        ValidateKdfParameters(kdf);
        byte[] salt = Convert.FromBase64String(kdf.SaltBase64);
        byte[] passwordBytes = Encoding.UTF8.GetBytes(password);
        try
        {
            switch (kdf.Algorithm)
            {
                case Argon2idAlgorithm:
                    using (Argon2id argon2 = new Argon2id(passwordBytes)
                    {
                        Salt = salt,
                        DegreeOfParallelism = Math.Max(1, kdf.Parallelism),
                        MemorySize = Math.Max(8, kdf.MemoryKiB),
                        Iterations = Math.Max(1, kdf.Iterations)
                    })
                    {
                        return argon2.GetBytes(kdf.KeyBytes);
                    }

                case Pbkdf2Algorithm:
                    return Rfc2898DeriveBytes.Pbkdf2(passwordBytes, salt, kdf.Iterations, HashAlgorithmName.SHA256, kdf.KeyBytes);

                default:
                    throw new InvalidDataException("Unsupported KDF algorithm: " + kdf.Algorithm);
            }
        }
        finally
        {
            // Wipe the UTF-8 password copy; the immutable string the caller passed cannot be cleared
            // (a known .NET limitation), but this avoids leaving a second copy of the secret around.
            CryptographicOperations.ZeroMemory(passwordBytes);
        }
    }

    /// <summary>
    /// Derives an independent sub-key from the (already KDF-stretched) master key via HKDF.
    /// Cheap, so callers derive the master key once and expand it for distinct purposes
    /// (e.g. metadata MAC) without re-running the expensive password KDF.
    /// </summary>
    public static byte[] DeriveSubKey(byte[] masterKey, string info, int length = 32)
    {
        return HKDF.DeriveKey(HashAlgorithmName.SHA256, masterKey, length, salt: null, info: Encoding.UTF8.GetBytes(info));
    }

    public static KdfInfo NewKdf()
    {
        return new KdfInfo
        {
            Algorithm = Argon2idAlgorithm,
            Iterations = 3,
            MemoryKiB = 65536,
            Parallelism = 1,
            SaltBase64 = Convert.ToBase64String(RandomBytes(16)),
            KeyBytes = 32
        };
    }

    public static EncryptedPacket EncryptAesGcm(byte[] key, byte[] plaintext, byte[]? aad = null)
        => CreatePacket(EncryptAesGcmRaw(key, plaintext, aad), GcmAlgorithm, aad);

    private static EncryptedPacket CreatePacket(EncryptedBuffer encrypted, string algorithm, byte[]? aad)
    {
        return new EncryptedPacket
        {
            Algorithm = algorithm,
            NonceBase64 = Convert.ToBase64String(encrypted.Nonce),
            TagBase64 = Convert.ToBase64String(encrypted.Tag),
            CipherBase64 = Convert.ToBase64String(encrypted.Ciphertext),
            AadBase64 = ((aad == null) ? null : Convert.ToBase64String(aad))
        };
    }

    public static byte[] DecryptAesGcm(byte[] key, EncryptedPacket packet, byte[]? aad = null)
    {
        return DecryptAesGcmRaw(
            key,
            Convert.FromBase64String(packet.NonceBase64),
            Convert.FromBase64String(packet.CipherBase64),
            Convert.FromBase64String(packet.TagBase64),
            aad);
    }

    /// <remarks>
    /// Uses a fresh random 96-bit nonce per call. Under a single key this is safe up to roughly 2^32
    /// encryptions (birthday bound on nonce collisions); beyond that nonce reuse becomes likely and
    /// would break AES-GCM's guarantees. The long-lived keys here (vault key, segment key, journal
    /// key) are well within that bound for realistic use. If a vault ever needs to sustain billions of
    /// writes under one key, switch to a counter-based nonce or a larger-nonce AEAD (e.g.
    /// XChaCha20-Poly1305) - that is a deliberate format change, not done here.
    /// </remarks>
    public static EncryptedBuffer EncryptAesGcmRaw(byte[] key, byte[] plaintext, byte[]? aad = null)
    {
        if (key.Length != 32)
        {
            throw new ArgumentException("AES key must be 32 bytes.");
        }

        byte[] nonce = RandomBytes(12);
        byte[] ciphertext = new byte[plaintext.Length];
        byte[] tag = new byte[16];
        using AesGcm aesGcm = new AesGcm(key, 16);
        aesGcm.Encrypt(nonce, plaintext, ciphertext, tag, aad);
        return new EncryptedBuffer(nonce, ciphertext, tag);
    }

    public static byte[] DecryptAesGcmRaw(byte[] key, byte[] nonce, byte[] ciphertext, byte[] tag, byte[]? aad = null)
    {
        if (key.Length != 32)
        {
            throw new ArgumentException("AES key must be 32 bytes.");
        }

        byte[] plaintext = new byte[ciphertext.Length];
        using AesGcm aesGcm = new AesGcm(key, 16);
        aesGcm.Decrypt(nonce, ciphertext, tag, plaintext, aad);
        return plaintext;
    }

    public static string ComputeMac(byte[] macKey, byte[] message)
    {
        using HMACSHA256 hmac = new HMACSHA256(macKey);
        return Convert.ToBase64String(hmac.ComputeHash(message));
    }

    public static bool FixedTimeEqualsBase64(string a, string b)
    {
        byte[] left;
        byte[] right;
        try
        {
            left = Convert.FromBase64String(a);
            right = Convert.FromBase64String(b);
        }
        catch (FormatException)
        {
            return false;
        }

        return CryptographicOperations.FixedTimeEquals(left, right);
    }

    public static string Sha256Base64(byte[] data)
    {
        return Convert.ToBase64String(SHA256.HashData(data));
    }

    /// <summary>
    /// Encoding-independent digest of an encrypted packet, computed from a canonical (compact)
    /// serialization rather than the on-disk bytes. Used for the vault's freshness manifest so a
    /// packet can be re-digested identically on save and on load regardless of file encoding.
    /// </summary>
    public static string PacketDigest(EncryptedPacket packet)
    {
        return Sha256Base64(JsonSerializer.SerializeToUtf8Bytes(packet, JsonOptions.Compact));
    }

    public static string Sha256Hex(string text)
    {
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(NormalizePemForHash(text)))).ToLowerInvariant();
    }

    public static string NormalizePemForHash(string pem)
    {
        return pem.Replace("\r\n", "\n", StringComparison.Ordinal).Trim() + "\n";
    }

    public static RSA CreateRsa(int bits = 3072)
    {
        return RSA.Create(bits);
    }

    public static string ExportPublicPem(RSA rsa)
    {
        return NormalizePemForHash(rsa.ExportSubjectPublicKeyInfoPem());
    }

    public static string ExportPrivatePem(RSA rsa)
    {
        return NormalizePemForHash(rsa.ExportPkcs8PrivateKeyPem());
    }

    public static RSA ImportPrivatePem(string pem)
    {
        RSA rSA = RSA.Create();
        rSA.ImportFromPem(pem.AsSpan());
        return rSA;
    }

    /// <summary>Encrypts a private key PEM under a password-derived key and wipes the derived key and
    /// the UTF-8 copy of the PEM afterwards.</summary>
    private static EncryptedPacket EncryptPrivateKeyPacket(string password, KdfInfo kdf, string privatePem)
    {
        byte[] key = DeriveKey(password, kdf);
        byte[] plaintext = Encoding.UTF8.GetBytes(privatePem);
        try
        {
            return EncryptPacket(key, plaintext, Encoding.UTF8.GetBytes("TheVault.KeyContainer:v1"));
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
            CryptographicOperations.ZeroMemory(plaintext);
        }
    }

    public static RSA ImportPublicPem(string pem)
    {
        RSA rSA = RSA.Create();
        rSA.ImportFromPem(pem.AsSpan());
        return rSA;
    }

    public static void SaveEncryptedPrivateKey(string path, RSA rsa, string password)
    {
        string directoryPath = Path.GetDirectoryName(Path.GetFullPath(path)) ?? throw new InvalidOperationException("Unable to determine key output directory.");
        Directory.CreateDirectory(directoryPath);
        string s = ExportPrivatePem(rsa);
        string text = ExportPublicPem(rsa);
        KdfInfo kdf = NewKdf();
        EncryptedPacket privateKey = EncryptPrivateKeyPacket(password, kdf, s);
        EncryptedKeyContainer value = new EncryptedKeyContainer
        {
            PublicPem = text,
            Kdf = kdf,
            PrivateKey = privateKey
        };
        AtomicFile.WriteAllText(path, JsonSerializer.Serialize(value, JsonOptions.Pretty), Encoding.UTF8);
        AtomicFile.WriteAllText(GetPublicKeySidecarPath(path), text, Encoding.UTF8);
    }

    /// <summary>Message shown when an unencrypted raw-PEM private key is rejected by default.</summary>
    public const string RawKeyRejectedMessage =
        "Refusing to load an unencrypted private key (raw PEM). Wrap it into an encrypted key container with 'protect-key', or pass --allow-unencrypted-key to override.";

    public static RSA LoadPrivateKey(string path, string password, bool allowRawPem = false)
    {
        if (!File.Exists(path))
        {
            throw new FileNotFoundException("Private key file not found.", path);
        }
        return LoadRsaKeyText(File.ReadAllText(path, Encoding.UTF8).Trim(), password, allowRawPem);
    }

    internal static RSA LoadRsaKeyText(string text, string password, bool allowRawPem)
    {
        if (text.StartsWith("-----BEGIN", StringComparison.Ordinal))
        {
            if (!allowRawPem)
            {
                throw new InvalidDataException(RawKeyRejectedMessage);
            }

            return ImportPrivatePem(text);
        }
        EncryptedKeyContainer container = JsonSerializer.Deserialize<EncryptedKeyContainer>(text, JsonOptions.Pretty) ?? throw new InvalidDataException("Invalid key container JSON.");
        return DecryptRsaContainer(container, password);
    }

    internal static RSA DecryptRsaContainer(EncryptedKeyContainer container, string password)
    {
        if (container.Format != "TheVault.KeyContainer" || container.Version != 1 || container.KeyType != "RSA")
        {
            throw new InvalidDataException("Unsupported RSA key container format.");
        }

        byte[] key = DeriveKey(password, container.Kdf);
        try
        {
            byte[] bytes = DecryptPacket(key, container.PrivateKey, Encoding.UTF8.GetBytes("TheVault.KeyContainer:v1"));
            try
            {
                return ImportPrivatePem(Encoding.UTF8.GetString(bytes));
            }
            finally
            {
                CryptographicOperations.ZeroMemory(bytes);
            }
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
        }
    }

    public static bool IsPostQuantumSupported => true;

    public static string GetPublicKeySidecarPath(string privateKeyPath)
    {
        string? path = Path.GetDirectoryName(privateKeyPath) ?? ".";
        string fileNameWithoutExtension = Path.GetFileNameWithoutExtension(privateKeyPath);
        return Path.Combine(path, fileNameWithoutExtension + ".pub.pem");
    }

    public static byte[] WrapKeyForPublicKey(byte[] fileKey, string publicPem)
    {
        using RSA rSA = ImportPublicPem(publicPem);
        return rSA.Encrypt(fileKey, RSAEncryptionPadding.OaepSHA256);
    }

    public static byte[] UnwrapKeyWithPrivateKey(string wrappedKeyBase64, RSA privateKey)
    {
        byte[] data = Convert.FromBase64String(wrappedKeyBase64);
        return privateKey.Decrypt(data, RSAEncryptionPadding.OaepSHA256);
    }

    public static string SignOperation(RSA privateKey, string operationJson)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(operationJson);
        return Convert.ToBase64String(privateKey.SignData(bytes, HashAlgorithmName.SHA256, RSASignaturePadding.Pss));
    }

    public static bool VerifyOperation(string publicPem, string operationJson, string signatureBase64)
    {
        using RSA rSA = ImportPublicPem(publicPem);
        return VerifyOperation(rSA, operationJson, signatureBase64);
    }

    public static bool VerifyOperation(RSA publicKey, string operationJson, string signatureBase64)
    {
        if (string.IsNullOrEmpty(signatureBase64))
        {
            return false;
        }

        byte[] bytes = Encoding.UTF8.GetBytes(operationJson);
        byte[] signature;
        try
        {
            signature = Convert.FromBase64String(signatureBase64);
        }
        catch (FormatException)
        {
            return false;
        }

        return publicKey.VerifyData(bytes, signature, HashAlgorithmName.SHA256, RSASignaturePadding.Pss);
    }

    public readonly record struct EncryptedBuffer(byte[] Nonce, byte[] Ciphertext, byte[] Tag);
}
