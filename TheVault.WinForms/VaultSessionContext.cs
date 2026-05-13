namespace TheVault.WinForms;

public sealed class VaultSessionContext
{
    public VaultSessionContext(
        IVaultToolkit toolkit,
        IVaultClient client,
        VaultConnectionOptions connection,
        VaultOverview overview,
        VaultSessionInfo sessionInfo)
    {
        Toolkit = toolkit ?? throw new ArgumentNullException(nameof(toolkit));
        Client = client ?? throw new ArgumentNullException(nameof(client));
        Connection = connection ?? throw new ArgumentNullException(nameof(connection));
        Overview = overview ?? throw new ArgumentNullException(nameof(overview));
        SessionInfo = sessionInfo ?? throw new ArgumentNullException(nameof(sessionInfo));
    }

    public IVaultToolkit Toolkit { get; }

    public IVaultClient Client { get; }

    public VaultConnectionOptions Connection { get; }

    public VaultOverview Overview { get; private set; }

    public VaultSessionInfo SessionInfo { get; private set; }

    public void UpdateMetadata(VaultOverview overview, VaultSessionInfo sessionInfo)
    {
        Overview = overview ?? throw new ArgumentNullException(nameof(overview));
        SessionInfo = sessionInfo ?? throw new ArgumentNullException(nameof(sessionInfo));
    }
}
