// CryptoVault, Version=1.0.0.0, Culture=neutral, PublicKeyToken=null
// CryptoVault.CommandLine
namespace TheVault.Models;

public sealed class JournalEntry
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    public string TimeUtc { get; set; } = DateTimeOffset.UtcNow.ToString("O");

    public string Type { get; set; } = string.Empty;

    public string Path { get; set; } = string.Empty;

    public string ActorId { get; set; } = string.Empty;

    public string OperationJson { get; set; } = string.Empty;

    public string SignatureBase64 { get; set; } = string.Empty;
}
