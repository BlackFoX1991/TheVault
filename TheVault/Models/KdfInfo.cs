namespace TheVault.Models;

public sealed class KdfInfo
{
    public string Algorithm { get; set; } = "Argon2id";

    /// <summary>For PBKDF2 this is the iteration count; for Argon2id the number of passes.</summary>
    public int Iterations { get; set; } = 3;

    /// <summary>Argon2id memory cost in KiB (ignored by PBKDF2).</summary>
    public int MemoryKiB { get; set; } = 65536;

    /// <summary>Argon2id degree of parallelism / lanes (ignored by PBKDF2).</summary>
    public int Parallelism { get; set; } = 1;

    public string SaltBase64 { get; set; } = string.Empty;

    public int KeyBytes { get; set; } = 32;
}
