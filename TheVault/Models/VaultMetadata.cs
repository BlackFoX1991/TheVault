namespace TheVault.Models;

public sealed class VaultMetadata
{
    public string Format { get; set; } = "TheVault";

    public int Version { get; set; } = 3;

    public string VaultId { get; set; } = Guid.NewGuid().ToString("N");

    public string CreatedUtc { get; set; } = DateTimeOffset.UtcNow.ToString("O");

    public string OwnerId { get; set; } = string.Empty;

    public string OwnerPublicPem { get; set; } = string.Empty;

    public string IndexFile { get; set; } = "index.enc";

    public KdfInfo Kdf { get; set; } = new KdfInfo();
}
