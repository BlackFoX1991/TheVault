namespace TheVault.Security;

public static partial class CryptoService
{
    public static async Task SaveEncryptedPrivateKeyAsync(string path, RSA rsa, string password, CancellationToken cancellationToken = default)
    {
        string directoryPath = Path.GetDirectoryName(Path.GetFullPath(path)) ?? throw new InvalidOperationException("Unable to determine key output directory.");
        Directory.CreateDirectory(directoryPath);

        string privatePem = ExportPrivatePem(rsa);
        string publicPem = ExportPublicPem(rsa);
        KdfInfo kdf = NewKdf();
        EncryptedPacket privateKey = EncryptPacket(DeriveKey(password, kdf), Encoding.UTF8.GetBytes(privatePem), Encoding.UTF8.GetBytes("TheVault.KeyContainer:v1"));
        EncryptedKeyContainer value = new EncryptedKeyContainer
        {
            PublicPem = publicPem,
            Kdf = kdf,
            PrivateKey = privateKey
        };

        await AtomicFile.WriteAllTextAsync(path, JsonSerializer.Serialize(value, JsonOptions.Pretty), Encoding.UTF8, cancellationToken);
        await AtomicFile.WriteAllTextAsync(GetPublicKeySidecarPath(path), publicPem, Encoding.UTF8, cancellationToken);
    }

    public static async Task<RSA> LoadPrivateKeyAsync(string path, string password, bool allowRawPem = false, CancellationToken cancellationToken = default)
    {
        if (!File.Exists(path))
        {
            throw new FileNotFoundException("Private key file not found.", path);
        }

        string text = (await File.ReadAllTextAsync(path, Encoding.UTF8, cancellationToken)).Trim();
        return LoadRsaKeyText(text, password, allowRawPem);
    }
}
