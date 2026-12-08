namespace TheVault.Models;

public sealed class VaultFileConflictException(string path, bool creating)
    : IOException(creating ? $"The vault path already exists: {path}" : $"The vault file changed since it was opened: {path}")
{
    public string VaultPath { get; } = path;
    public bool Creating { get; } = creating;
}
