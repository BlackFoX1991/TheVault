namespace TheVault.Security;

// .NET 10 exposes ML-KEM through an experimental API. Keep its use inside the vault key implementation.
#pragma warning disable SYSLIB5006
internal sealed class VaultIdentity : IDisposable
{
    private const string PublicKeyLabel = "THEVAULT ML-KEM-768 ML-DSA-65 PUBLIC KEY";
    private const string KeyContainerAad = "TheVault.KeyContainer:v2:ML-KEM-768:ML-DSA-65";
    private const string LegacyWrapContext = "TheVault.FileKeyWrap:v1:ML-KEM-768:HKDF-SHA256:AES-256-GCM";
    private const string WrapContext = "TheVault.FileKeyWrap:v2:ML-KEM-768:HKDF-SHA256:AES-256-GCM-SIV";
    private const int FileKeySize = 32;
    private const int NonceSize = 12;
    private const int TagSize = 16;
    internal const string RsaWrapAlgorithm = "RSA-OAEP-SHA256";
    private const string LegacyPostQuantumWrapAlgorithm = "ML-KEM-768-HKDF-SHA256-AES-256-GCM";
    internal const string PostQuantumWrapAlgorithm = "ML-KEM-768-HKDF-SHA256-AES-256-GCM-SIV";

    private static MLKemAlgorithm KemAlgorithm => MLKemAlgorithm.MLKem768;
    private static MLDsaAlgorithm SignatureAlgorithm => MLDsaAlgorithm.MLDsa65;

    private readonly MLKem? _kem;
    private readonly MLDsa? _signature;

    internal VaultIdentity(RSA rsa)
    {
        Rsa = rsa;
    }

    private VaultIdentity(MLKem kem, MLDsa signature, bool hasPrivateKey = false)
    {
        _kem = kem;
        _signature = signature;
        HasPrivateKey = hasPrivateKey;
    }

    internal RSA? Rsa { get; }
    internal VaultCryptoProfile Profile => Rsa is null ? VaultCryptoProfile.PostQuantum : VaultCryptoProfile.Rsa;
    private bool HasPrivateKey { get; }

    internal static bool IsPostQuantumSupported => MLKem.IsSupported && MLDsa.IsSupported;

    internal static VaultCryptoProfile ParseProfile(string value) => value.ToLowerInvariant() switch
    {
        "rsa" => VaultCryptoProfile.Rsa,
        "post-quantum" => VaultCryptoProfile.PostQuantum,
        _ => throw new ArgumentException("Expected --profile rsa or --profile post-quantum.")
    };

    private static void EnsurePostQuantumSupport()
    {
        if (!IsPostQuantumSupported)
        {
            throw new PlatformNotSupportedException("The Post-Quantum profile requires operating-system support for ML-KEM and ML-DSA.");
        }
    }

    internal static VaultIdentity Generate(VaultCryptoProfile profile, int rsaBits = 3072)
    {
        if (profile == VaultCryptoProfile.Rsa)
        {
            return new VaultIdentity(CryptoService.CreateRsa(rsaBits));
        }

        EnsurePostQuantumSupport();
        byte[] seeds = RandomNumberGenerator.GetBytes(KemAlgorithm.PrivateSeedSizeInBytes + SignatureAlgorithm.PrivateSeedSizeInBytes);
        try
        {
            return ImportSeeds(seeds);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(seeds);
        }
    }

    internal string ExportPublicKey()
    {
        if (Rsa is not null)
        {
            return CryptoService.ExportPublicPem(Rsa);
        }

        byte[] publicKeys = new byte[KemAlgorithm.EncapsulationKeySizeInBytes + SignatureAlgorithm.PublicKeySizeInBytes];
        _kem!.ExportEncapsulationKey(publicKeys.AsSpan(0, KemAlgorithm.EncapsulationKeySizeInBytes));
        _signature!.ExportMLDsaPublicKey(publicKeys.AsSpan(KemAlgorithm.EncapsulationKeySizeInBytes));
        return CryptoService.NormalizePemForHash(PemEncoding.WriteString(PublicKeyLabel, publicKeys));
    }

    internal static VaultIdentity ImportPublicKey(string text)
    {
        ReadOnlySpan<char> pem = text.AsSpan().Trim();
        if (!PemEncoding.TryFind(pem, out PemFields fields) || !pem[fields.Label].SequenceEqual(PublicKeyLabel))
        {
            return new VaultIdentity(CryptoService.ImportPublicPem(text));
        }

        EnsurePostQuantumSupport();
        if (pem[fields.Location].Length != pem.Length
            || fields.DecodedDataLength != KemAlgorithm.EncapsulationKeySizeInBytes + SignatureAlgorithm.PublicKeySizeInBytes)
        {
            throw new InvalidDataException("Invalid TheVault Post-Quantum public key bundle.");
        }

        byte[] publicKeys = Convert.FromBase64String(pem[fields.Base64Data].ToString());
        MLKem kem = MLKem.ImportEncapsulationKey(KemAlgorithm, publicKeys.AsSpan(0, KemAlgorithm.EncapsulationKeySizeInBytes));
        try
        {
            return new VaultIdentity(kem, MLDsa.ImportMLDsaPublicKey(SignatureAlgorithm, publicKeys.AsSpan(KemAlgorithm.EncapsulationKeySizeInBytes)));
        }
        catch
        {
            kem.Dispose();
            throw;
        }
    }

    internal static VaultIdentity Load(string path, string password, bool allowRawPem) =>
        LoadKey(File.ReadAllText(path, Encoding.UTF8), password, allowRawPem);

    internal static async Task<VaultIdentity> LoadAsync(string path, string password, bool allowRawPem, CancellationToken cancellationToken) =>
        LoadKey(await File.ReadAllTextAsync(path, Encoding.UTF8, cancellationToken), password, allowRawPem);

    private static VaultIdentity LoadKey(string text, string password, bool allowRawPem)
    {
        text = text.Trim();
        if (text.StartsWith("-----BEGIN", StringComparison.Ordinal))
        {
            return new VaultIdentity(CryptoService.LoadRsaKeyText(text, password, allowRawPem));
        }

        EncryptedKeyContainer container = JsonSerializer.Deserialize<EncryptedKeyContainer>(text, JsonOptions.Pretty)
            ?? throw new InvalidDataException("Invalid key container JSON.");
        if (container.Version == 1 && container.KeyType == "RSA")
        {
            return new VaultIdentity(CryptoService.DecryptRsaContainer(container, password));
        }

        if (container.Format != "TheVault.KeyContainer" || container.Version != 2 || container.KeyType != "ML-KEM-768+ML-DSA-65")
        {
            throw new InvalidDataException("Unsupported key container format or algorithm.");
        }

        EnsurePostQuantumSupport();
        byte[] passwordKey = CryptoService.DeriveKey(password, container.Kdf);
        try
        {
            byte[] seeds = CryptoService.DecryptPacket(passwordKey, container.PrivateKey, Encoding.UTF8.GetBytes(KeyContainerAad));
            try
            {
                return ImportSeeds(seeds);
            }
            finally
            {
                CryptographicOperations.ZeroMemory(seeds);
            }
        }
        finally
        {
            CryptographicOperations.ZeroMemory(passwordKey);
        }
    }

    internal async Task SaveAsync(string path, string password, CancellationToken cancellationToken)
    {
        if (Rsa is not null)
        {
            await CryptoService.SaveEncryptedPrivateKeyAsync(path, Rsa, password, cancellationToken);
            return;
        }

        if (!HasPrivateKey)
        {
            throw new InvalidOperationException("The private keys are required to save a key container.");
        }

        EncryptedKeyContainer container = new()
        {
            Version = 2,
            KeyType = "ML-KEM-768+ML-DSA-65",
            PublicPem = ExportPublicKey(),
            Kdf = CryptoService.NewKdf()
        };
        byte[] seeds = new byte[KemAlgorithm.PrivateSeedSizeInBytes + SignatureAlgorithm.PrivateSeedSizeInBytes];
        byte[] passwordKey = CryptoService.DeriveKey(password, container.Kdf);
        try
        {
            _kem!.ExportPrivateSeed(seeds.AsSpan(0, KemAlgorithm.PrivateSeedSizeInBytes));
            _signature!.ExportMLDsaPrivateSeed(seeds.AsSpan(KemAlgorithm.PrivateSeedSizeInBytes));
            container.PrivateKey = CryptoService.EncryptPacket(passwordKey, seeds, Encoding.UTF8.GetBytes(KeyContainerAad));
        }
        finally
        {
            CryptographicOperations.ZeroMemory(seeds);
            CryptographicOperations.ZeroMemory(passwordKey);
        }

        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        await AtomicFile.WriteAllTextAsync(path, JsonSerializer.Serialize(container, JsonOptions.Pretty), Encoding.UTF8, cancellationToken);
        await AtomicFile.WriteAllTextAsync(CryptoService.GetPublicKeySidecarPath(path), container.PublicPem, Encoding.UTF8, cancellationToken);
    }

    private static VaultIdentity ImportSeeds(byte[] seeds)
    {
        if (seeds.Length != KemAlgorithm.PrivateSeedSizeInBytes + SignatureAlgorithm.PrivateSeedSizeInBytes)
        {
            throw new InvalidDataException("Invalid TheVault Post-Quantum private key bundle.");
        }

        MLKem kem = MLKem.ImportPrivateSeed(KemAlgorithm, seeds.AsSpan(0, KemAlgorithm.PrivateSeedSizeInBytes));
        try
        {
            return new VaultIdentity(kem, MLDsa.ImportMLDsaPrivateSeed(SignatureAlgorithm, seeds.AsSpan(KemAlgorithm.PrivateSeedSizeInBytes)), hasPrivateKey: true);
        }
        catch
        {
            kem.Dispose();
            throw;
        }
    }

    internal KeySlot WrapFileKey(byte[] key, List<string> rights)
    {
        if (Rsa is not null)
        {
            byte[] wrappedKey = Rsa.Encrypt(key, RSAEncryptionPadding.OaepSHA256);
            return new KeySlot { WrappedKeyBase64 = Convert.ToBase64String(wrappedKey), Rights = rights };
        }

        _kem!.Encapsulate(out byte[] encapsulation, out byte[] secret);
        byte[] wrappingKey = DeriveWrappingKey(secret, WrapContext);
        try
        {
            CryptoService.EncryptedBuffer wrapped = CryptoService.EncryptGcmSiv(wrappingKey, key, encapsulation);
            byte[] envelope = [.. encapsulation, .. wrapped.Nonce, .. wrapped.Tag, .. wrapped.Ciphertext];
            return new KeySlot { Algorithm = PostQuantumWrapAlgorithm, WrappedKeyBase64 = Convert.ToBase64String(envelope), Rights = rights };
        }
        finally
        {
            CryptographicOperations.ZeroMemory(wrappingKey);
        }
    }

    internal byte[] UnwrapFileKey(KeySlot slot)
    {
        if (Rsa is not null && slot.Algorithm == RsaWrapAlgorithm)
        {
            return CryptoService.UnwrapKeyWithPrivateKey(slot.WrappedKeyBase64, Rsa);
        }

        if (_kem is null || slot.Algorithm is not (PostQuantumWrapAlgorithm or LegacyPostQuantumWrapAlgorithm))
        {
            throw new InvalidDataException("The file key slot does not match the vault's cryptographic profile.");
        }

        byte[] envelope = Convert.FromBase64String(slot.WrappedKeyBase64);
        int kemSize = KemAlgorithm.CiphertextSizeInBytes;
        if (envelope.Length != kemSize + NonceSize + TagSize + FileKeySize)
        {
            throw new InvalidDataException("Invalid Post-Quantum file key envelope length.");
        }

        byte[] encapsulation = envelope[..kemSize];
        bool legacy = slot.Algorithm == LegacyPostQuantumWrapAlgorithm;
        byte[] wrappingKey = DeriveWrappingKey(_kem.Decapsulate(encapsulation), legacy ? LegacyWrapContext : WrapContext);
        try
        {
            byte[] nonce = envelope[kemSize..(kemSize + NonceSize)];
            byte[] tag = envelope[(kemSize + NonceSize)..(kemSize + NonceSize + TagSize)];
            byte[] ciphertext = envelope[(kemSize + NonceSize + TagSize)..];
            return legacy
                ? CryptoService.DecryptAesGcmRaw(wrappingKey, nonce, ciphertext, tag, encapsulation)
                : CryptoService.DecryptGcmSiv(wrappingKey, nonce, ciphertext, tag, encapsulation);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(wrappingKey);
        }
    }

    private static byte[] DeriveWrappingKey(byte[] secret, string context)
    {
        try
        {
            return CryptoService.DeriveSubKey(secret, context);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(secret);
        }
    }

    internal string Sign(string message) => Rsa is not null
        ? CryptoService.SignOperation(Rsa, message)
        : Convert.ToBase64String(_signature!.SignData(Encoding.UTF8.GetBytes(message)));

    internal bool Verify(string message, string signatureBase64)
    {
        if (Rsa is not null)
        {
            return CryptoService.VerifyOperation(Rsa, message, signatureBase64);
        }

        Span<byte> signature = stackalloc byte[SignatureAlgorithm.SignatureSizeInBytes];
        return Convert.TryFromBase64String(signatureBase64, signature, out int length)
            && length == signature.Length
            && _signature!.VerifyData(Encoding.UTF8.GetBytes(message).AsSpan(), signature);
    }

    public void Dispose()
    {
        Rsa?.Dispose();
        _kem?.Dispose();
        _signature?.Dispose();
    }
}
