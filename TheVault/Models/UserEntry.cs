namespace TheVault.Models;

public sealed class UserEntry
{
    public string Id { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public string PublicPem { get; set; } = string.Empty;

    public string AddedUtc { get; set; } = DateTimeOffset.UtcNow.ToString("O");
}
