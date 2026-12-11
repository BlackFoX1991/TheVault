namespace TheVault.Api;

/// <summary>
/// Security-relevant warnings raised by vault operations of this process (for example an
/// anti-rollback anchor that could not be verified, a vault close to its nonce bound, or journal
/// records of an interrupted write that were discarded). They also appear in the message lists the
/// API returns; this event lets a GUI show them even when it does not display those lists.
/// </summary>
public static class VaultWarnings
{
    /// <summary>Raised on the thread of the operation that produced the warning. Handlers must not block.</summary>
    public static event Action<string>? Raised
    {
        add => VaultOutput.WarningRaised += value;
        remove => VaultOutput.WarningRaised -= value;
    }
}
