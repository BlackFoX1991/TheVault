namespace TheVault.Models;

/// <summary>What the signatures say about a file's content.</summary>
public enum VaultContentStatus
{
    /// <summary>No content statement (written before signatures, not yet confirmed).</summary>
    Unsigned,

    /// <summary>Signed by its writer, who may write the file today.</summary>
    Valid,

    /// <summary>Confirmed by an admin or the owner (the writer may no longer write it, or never signed).</summary>
    Endorsed,

    /// <summary>The signature does not verify, or its writer may not write the file and nobody confirmed it.</summary>
    Invalid
}

/// <summary>
/// The content of a file is not covered by a valid signature, in a vault that enforces signatures. It may
/// have been slipped in by someone who knows the file key but may not write the file. Reading it needs an
/// explicit "allow unverified".
/// </summary>
public sealed class VaultUnverifiedContentException(string path, VaultContentStatus status)
    : InvalidOperationException(status == VaultContentStatus.Unsigned
        ? $"The content of {path} is not signed. Ask an admin to confirm it, or read it with 'allow unverified' if you trust it."
        : $"The content of {path} is not covered by a valid signature: it may have been written by someone without the right to. Read it with 'allow unverified' only if you trust it.")
{
    public string Path { get; } = path;

    public VaultContentStatus Status { get; } = status;
}
