namespace TheVault.WinForms;

/// <summary>
/// Shared helper for opening a vault from the GUI: runs the open under a <see cref="ProgressDialog"/> and
/// applies the same recovery flow the old startup wizard had (rebuild the freshness manifest after a
/// crash, or re-trust the anti-rollback anchor after a deliberate restore). Used by the New/Open dialogs
/// and by the main window when it re-opens a session.
/// </summary>
internal static class VaultSessionLauncher
{
    public static async Task<VaultSessionContext> CreateSessionAsync(IVaultToolkit toolkit, VaultConnectionOptions connection, CancellationToken cancellationToken)
    {
        IVaultClient client = toolkit.CreateClient(connection);
        VaultOverview overview = await client.GetOverviewAsync(cancellationToken);
        VaultSessionInfo sessionInfo = await client.GetSessionInfoAsync(cancellationToken);
        return new VaultSessionContext(toolkit, client, connection, overview, sessionInfo);
    }

    /// <summary>Opens the vault, retrying after an offered repair/re-trust. Returns <c>null</c> when the
    /// user cancels the recovery or it ultimately fails (an error dialog is shown in that case).</summary>
    public static VaultSessionContext? OpenWithRecovery(IWin32Window owner, IVaultToolkit toolkit, VaultConnectionOptions connection)
    {
        try
        {
            return Open(owner, toolkit, connection);
        }
        catch (Exception ex)
        {
            if (ex.Message.Contains("freshness manifest", StringComparison.Ordinal) && OfferRepair(owner, toolkit, connection))
            {
                return RetryOpen(owner, toolkit, connection);
            }

            if (ex.Message.Contains("Rollback", StringComparison.OrdinalIgnoreCase) && OfferResetAnchor(owner, toolkit, connection, ex.Message))
            {
                return RetryOpen(owner, toolkit, connection);
            }

            MessageBox.Show(owner, ex.Message, "Open Vault Failed", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return null;
        }
    }

    private static VaultSessionContext Open(IWin32Window owner, IVaultToolkit toolkit, VaultConnectionOptions connection)
    {
        return ProgressDialog.Execute(
            owner,
            "Opening Vault",
            "Opening the vault and validating the session...",
            options => CreateSessionAsync(toolkit, connection, options.CancellationToken));
    }

    private static VaultSessionContext? RetryOpen(IWin32Window owner, IVaultToolkit toolkit, VaultConnectionOptions connection)
    {
        try
        {
            return Open(owner, toolkit, connection);
        }
        catch (Exception ex)
        {
            MessageBox.Show(owner, ex.Message, "Open Vault Failed", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return null;
        }
    }

    private static bool OfferRepair(IWin32Window owner, IVaultToolkit toolkit, VaultConnectionOptions connection)
    {
        DialogResult choice = MessageBox.Show(
            owner,
            "The vault failed a freshness-integrity check while opening." + Environment.NewLine + Environment.NewLine +
            "If this followed a crash (not tampering), the freshness manifest can be rebuilt from the current on-disk state. Repair and retry?",
            "Integrity Check Failed",
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Warning);
        if (choice != DialogResult.Yes)
        {
            return false;
        }

        try
        {
            ProgressDialog.Execute(owner, "Repair Vault", "Rebuilding the freshness manifest...",
                options => toolkit.RepairVaultAsync(connection, options.CancellationToken));
            return true;
        }
        catch (Exception ex)
        {
            MessageBox.Show(owner, ex.Message, "Repair Failed", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return false;
        }
    }

    private static bool OfferResetAnchor(IWin32Window owner, IVaultToolkit toolkit, VaultConnectionOptions connection, string error)
    {
        DialogResult choice = MessageBox.Show(
            owner,
            "Possible rollback detected while opening:" + Environment.NewLine + Environment.NewLine +
            error + Environment.NewLine + Environment.NewLine +
            "The vault folder looks older than what the key last recorded. If you restored an older copy ON PURPOSE, " +
            "you can re-trust the current state. Do NOT do this if tampering is possible. Re-trust and open?",
            "Possible Rollback Detected",
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Warning);
        if (choice != DialogResult.Yes)
        {
            return false;
        }

        try
        {
            ProgressDialog.Execute(owner, "Reset Anchor", "Re-trusting the current vault state...",
                options => toolkit.ResetRollbackAnchorAsync(connection, options.CancellationToken));
            return true;
        }
        catch (Exception ex)
        {
            MessageBox.Show(owner, ex.Message, "Reset Failed", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return false;
        }
    }
}
