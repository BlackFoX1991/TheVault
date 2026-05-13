namespace TheVault.Models;

public sealed class KeySlot
{
    public string Algorithm { get; set; } = "RSA-OAEP-SHA256";

    public string WrappedKeyBase64 { get; set; } = string.Empty;

    public List<string> Rights { get; set; } = new List<string>();
}
