// TheVault, Version=1.0.0.0, Culture=neutral, PublicKeyToken=null
// TheVault.CommandLine
namespace TheVault.Models;

public sealed class EncryptedKeyContainer
{
    public string Format { get; set; } = "TheVault.KeyContainer";

    public int Version { get; set; } = 1;

    public string KeyType { get; set; } = "RSA";

    public string PublicPem { get; set; } = string.Empty;

    public string CreatedUtc { get; set; } = DateTimeOffset.UtcNow.ToString("O");

    public KdfInfo Kdf { get; set; } = new KdfInfo();

    public EncryptedPacket PrivateKey { get; set; } = new EncryptedPacket();
}
