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

    /// <summary>The signature of a direct grant (inherited slots are not signed: their rights come from the
    /// folder grants above the file).</summary>
    public GrantSignature? Grant { get; set; }
}

/// <summary>
/// Who granted a set of rights to a user on a node, and when, signed by the granter over
/// <c>TheVault.Grant:v1|vaultId|nodeId|user|rights|creator|by|utc</c>. A creator grant is the one a user
/// gives themselves for a node they created.
/// </summary>
public sealed class GrantSignature
{
    public string By { get; set; } = string.Empty;

    public string Utc { get; set; } = string.Empty;

    public bool Creator { get; set; }

    public string Signature { get; set; } = string.Empty;
}

/// <summary>An admin's or the owner's confirmation of a file's current content, signed over
/// <c>TheVault.Endorse:v1|by|utc|&lt;content statement&gt;</c>.</summary>
public sealed class ContentEndorsement
{
    public string By { get; set; } = string.Empty;

    public string Utc { get; set; } = string.Empty;

    public string Signature { get; set; } = string.Empty;
}

public static class KeySlotOrigin
{
    public const string Direct = "direct";

    public const string Inherited = "inherited";
}
