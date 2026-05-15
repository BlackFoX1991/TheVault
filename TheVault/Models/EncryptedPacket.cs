// TheVault, Version=1.0.0.0, Culture=neutral, PublicKeyToken=null
// TheVault.CommandLine
namespace TheVault.Models;

public sealed class EncryptedPacket
{
    public string Algorithm { get; set; } = "AES-256-GCM";

    public string CompressionAlgorithm { get; set; } = "none";

    public long? UncompressedSize { get; set; }

    public string NonceBase64 { get; set; } = string.Empty;

    public string TagBase64 { get; set; } = string.Empty;

    public string CipherBase64 { get; set; } = string.Empty;

    public string? AadBase64 { get; set; }
}
