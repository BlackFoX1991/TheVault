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

    /// <summary>
    /// Whether file payloads are compressed before encryption. Compression-before-encryption
    /// can leak information about plaintext via ciphertext length; disable it (vault-wide, set
    /// at init) when that side channel matters more than storage size.
    /// </summary>
    public bool ContentCompression { get; set; } = true;

    public KdfInfo Kdf { get; set; } = new KdfInfo();

    /// <summary>
    /// HMAC-SHA256 over the canonical metadata (this field excluded), keyed by a value derived
    /// from the vault password. Protects the otherwise-plaintext metadata (OwnerPublicPem, KDF
    /// parameters, ...) against offline tampering. Excluded from the MAC computation itself.
    /// </summary>
    public string? MetadataMacBase64 { get; set; }
}
