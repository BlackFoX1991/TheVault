namespace TheVault.Security;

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

    private readonly PostQuantumKey? _postQuantumKey;

    // A cached identity is shared by concurrent operations of one session; the key objects are not
    // documented as thread-safe, so every use of them is serialized.
    private readonly object _gate = new();

    internal VaultIdentity(RSA rsa)
    {
        Rsa = rsa;
    }

    private VaultIdentity(PostQuantumKey key, bool hasPrivateKey = false)
    {
        _postQuantumKey = key;
        HasPrivateKey = hasPrivateKey;
    }

    internal RSA? Rsa { get; }
    internal VaultCryptoProfile Profile => Rsa is null ? VaultCryptoProfile.PostQuantum : VaultCryptoProfile.Rsa;
    private bool HasPrivateKey { get; }

    internal static VaultCryptoProfile ParseProfile(string value) => value.ToLowerInvariant() switch
    {
        "rsa" => VaultCryptoProfile.Rsa,
        "post-quantum" => VaultCryptoProfile.PostQuantum,
        _ => throw new ArgumentException("Expected --profile rsa or --profile post-quantum.")
    };

    internal static VaultIdentity Generate(VaultCryptoProfile profile, int rsaBits = 3072)
    {
        if (profile == VaultCryptoProfile.Rsa)
        {
            return new VaultIdentity(CryptoService.CreateRsa(rsaBits));
        }

        byte[] seeds = RandomNumberGenerator.GetBytes(PostQuantumKey.PrivateSeedSize);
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
        lock (_gate)
        {
            return ExportPublicKeyCore();
        }
    }

    private string ExportPublicKeyCore()
    {
        if (Rsa is not null)
        {
            return CryptoService.ExportPublicPem(Rsa);
        }

        byte[] publicKeys = new byte[PostQuantumKey.PublicKeySize];
        _postQuantumKey!.ExportPublicKeys(publicKeys);
        return CryptoService.NormalizePemForHash(PemEncoding.WriteString(PublicKeyLabel, publicKeys));
    }

    internal static VaultIdentity ImportPublicKey(string text)
    {
        ReadOnlySpan<char> pem = text.AsSpan().Trim();
        if (!PemEncoding.TryFind(pem, out PemFields fields) || !pem[fields.Label].SequenceEqual(PublicKeyLabel))
        {
            return new VaultIdentity(CryptoService.ImportPublicPem(text));
        }

        if (pem[fields.Location].Length != pem.Length || fields.DecodedDataLength != PostQuantumKey.PublicKeySize)
        {
            throw new InvalidDataException("Invalid TheVault Post-Quantum public key bundle.");
        }

        byte[] publicKeys = Convert.FromBase64String(pem[fields.Base64Data].ToString());
        return new VaultIdentity(PostQuantumKey.ImportPublicKeys(publicKeys));
    }

    internal static VaultIdentity Load(string path, string password, bool allowRawPem) =>
        LoadKey(File.ReadAllText(path, Encoding.UTF8), password, allowRawPem, path);

    internal static async Task<VaultIdentity> LoadAsync(string path, string password, bool allowRawPem, CancellationToken cancellationToken) =>
        LoadKey(await File.ReadAllTextAsync(path, Encoding.UTF8, cancellationToken), password, allowRawPem, path);

    internal static VaultIdentity LoadFromText(string text, string password, bool allowRawPem, string? sourcePath = null) =>
        LoadKey(text, password, allowRawPem, sourcePath);

    /// <summary>Decrypts a key container. A wrong key password (or a damaged container) surfaces as a
    /// <see cref="KeyPasswordException"/> naming <paramref name="sourcePath"/>.</summary>
    private static VaultIdentity LoadKey(string text, string password, bool allowRawPem, string? sourcePath)
    {
        try
        {
            return LoadKeyCore(text, password, allowRawPem);
        }
        catch (CryptographicException ex) when (ex is not KeyPasswordException)
        {
            throw new KeyPasswordException(sourcePath, ex);
        }
    }

    private static VaultIdentity LoadKeyCore(string text, string password, bool allowRawPem)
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
        byte[] seeds = new byte[PostQuantumKey.PrivateSeedSize];
        byte[] passwordKey = CryptoService.DeriveKey(password, container.Kdf);
        try
        {
            _postQuantumKey!.ExportPrivateSeeds(seeds);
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
        if (seeds.Length != PostQuantumKey.PrivateSeedSize)
        {
            throw new InvalidDataException("Invalid TheVault Post-Quantum private key bundle.");
        }

        return new VaultIdentity(PostQuantumKey.ImportPrivateSeeds(seeds), hasPrivateKey: true);
    }

    internal KeySlot WrapFileKey(byte[] key, List<string> rights)
    {
        lock (_gate)
        {
            return WrapFileKeyCore(key, rights);
        }
    }

    private KeySlot WrapFileKeyCore(byte[] key, List<string> rights)
    {
        if (Rsa is not null)
        {
            byte[] wrappedKey = Rsa.Encrypt(key, RSAEncryptionPadding.OaepSHA256);
            return new KeySlot { WrappedKeyBase64 = Convert.ToBase64String(wrappedKey), Rights = rights };
        }

        _postQuantumKey!.Encapsulate(out byte[] encapsulation, out byte[] secret);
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
        lock (_gate)
        {
            return UnwrapFileKeyCore(slot);
        }
    }

    private byte[] UnwrapFileKeyCore(KeySlot slot)
    {
        if (Rsa is not null && slot.Algorithm == RsaWrapAlgorithm)
        {
            return CryptoService.UnwrapKeyWithPrivateKey(slot.WrappedKeyBase64, Rsa);
        }

        if (_postQuantumKey is null || slot.Algorithm is not (PostQuantumWrapAlgorithm or LegacyPostQuantumWrapAlgorithm))
        {
            throw new InvalidDataException("The file key slot does not match the vault's cryptographic profile.");
        }

        byte[] envelope = Convert.FromBase64String(slot.WrappedKeyBase64);
        int kemSize = PostQuantumKey.EncapsulationSize;
        if (envelope.Length != kemSize + NonceSize + TagSize + FileKeySize)
        {
            throw new InvalidDataException("Invalid Post-Quantum file key envelope length.");
        }

        byte[] encapsulation = envelope[..kemSize];
        bool legacy = slot.Algorithm == LegacyPostQuantumWrapAlgorithm;
        byte[] wrappingKey = DeriveWrappingKey(_postQuantumKey.Decapsulate(encapsulation), legacy ? LegacyWrapContext : WrapContext);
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

    internal string Sign(string message)
    {
        lock (_gate)
        {
            return Rsa is not null
                ? CryptoService.SignOperation(Rsa, message)
                : Convert.ToBase64String(_postQuantumKey!.Sign(Encoding.UTF8.GetBytes(message)));
        }
    }

    internal bool Verify(string message, string signatureBase64)
    {
        lock (_gate)
        {
            return VerifyCore(message, signatureBase64);
        }
    }

    private bool VerifyCore(string message, string signatureBase64)
    {
        if (Rsa is not null)
        {
            return CryptoService.VerifyOperation(Rsa, message, signatureBase64);
        }

        Span<byte> signature = stackalloc byte[PostQuantumKey.SignatureSize];
        return Convert.TryFromBase64String(signatureBase64, signature, out int length)
            && length == signature.Length
            && _postQuantumKey!.Verify(Encoding.UTF8.GetBytes(message), signature);
    }

    public void Dispose()
    {
        lock (_gate)
        {
            Rsa?.Dispose();
            _postQuantumKey?.Dispose();
        }
    }
}
