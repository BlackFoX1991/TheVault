namespace TheVault.Models;

public sealed class KdfInfo
{
    public string Algorithm { get; set; } = "PBKDF2-HMAC-SHA256";

    public int Iterations { get; set; } = 210000;

    public string SaltBase64 { get; set; } = string.Empty;

    public int KeyBytes { get; set; } = 32;
}
