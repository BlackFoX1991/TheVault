using System.Security.Cryptography;

namespace TheVault.Models;

/// <summary>
/// A private key container could not be decrypted: the key password is wrong for this key file, or the
/// file is damaged. Names the key file, so a caller can tell which key was actually tried.
/// </summary>
public sealed class KeyPasswordException(string? keyPath, Exception innerException)
    : CryptographicException(
        keyPath is null
            ? "The key password is wrong, or the key file is damaged."
            : $"The key password does not match the key file {keyPath}, or the file is damaged.",
        innerException)
{
    public string? KeyPath { get; } = keyPath;
}
