namespace TheVault.Models;

public sealed class KeySlot
{
    public string Algorithm { get; set; } = "RSA-OAEP-SHA256";

    public string WrappedKeyBase64 { get; set; } = string.Empty;

    public List<string> Rights { get; set; } = new List<string>();

    /// <summary>
    /// Why this user holds a slot: <see cref="KeySlotOrigin.Direct"/> (granted on the file itself, or the
    /// creator's slot) or <see cref="KeySlotOrigin.Inherited"/> (derived from the folder ACLs above the
    /// file and recomputed whenever those change or the file moves). <c>null</c> for slots written before
    /// origins existed; they are classified on their next permission change.
    /// </summary>
    public string? Origin { get; set; }
}

public static class KeySlotOrigin
{
    public const string Direct = "direct";

    public const string Inherited = "inherited";
}
