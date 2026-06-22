namespace TheVault.WinForms;

public partial class OpenVaultDialog : Form
{
    private readonly IVaultToolkit _toolkit;
    private string? _initialName;

    public OpenVaultDialog(IVaultToolkit toolkit, VaultConnectionOptions? initialConnection = null, string? initialName = null, bool preferExternalKey = false)
    {
        _toolkit = toolkit ?? throw new ArgumentNullException(nameof(toolkit));
        _initialName = initialName;

        InitializeComponent();

        vaultPathTextBox.Text = initialConnection?.VaultPath ?? string.Empty;
        vaultPasswordTextBox.Text = initialConnection?.VaultPassword ?? string.Empty;
        keyPathTextBox.Text = initialConnection?.KeyPath ?? string.Empty;
        keyPasswordTextBox.Text = initialConnection?.KeyPassword ?? string.Empty;
        preferExternalKeyCheckBox.Checked = preferExternalKey;
    }

    public VaultSessionContext? SessionContext { get; private set; }

    private void ShowPasswordsCheckBox_CheckedChanged(object? sender, EventArgs e)
    {
        bool reveal = showPasswordsCheckBox.Checked;
        vaultPasswordTextBox.UseSystemPasswordChar = !reveal;
        keyPasswordTextBox.UseSystemPasswordChar = !reveal;
    }

    private void BrowseVaultPathButton_Click(object? sender, EventArgs e)
    {
        using FolderBrowserDialog dialog = new FolderBrowserDialog
        {
            Description = "Select the vault folder.",
            ShowNewFolderButton = false,
            UseDescriptionForTitle = true
        };

        if (Directory.Exists(vaultPathTextBox.Text))
        {
            dialog.SelectedPath = vaultPathTextBox.Text;
        }

        if (dialog.ShowDialog(this) == DialogResult.OK)
        {
            vaultPathTextBox.Text = dialog.SelectedPath;
        }
    }

    private void RecentVaultButton_Click(object? sender, EventArgs e)
    {
        using VaultPathSelectionDialog dialog = new VaultPathSelectionDialog(
            UiStateStore.Instance.GetRecentVaults(),
            vaultPathTextBox.Text,
            allowFolderCreation: false);

        if (dialog.ShowDialog(this) != DialogResult.OK || string.IsNullOrWhiteSpace(dialog.SelectedVaultPath))
        {
            return;
        }

        vaultPathTextBox.Text = dialog.SelectedVaultPath;
        if (dialog.UseRecentVaultKeyPath)
        {
            keyPathTextBox.Text = dialog.SelectedKeyPath ?? string.Empty;
        }
    }

    private void BrowseKeyPathButton_Click(object? sender, EventArgs e)
    {
        using OpenFileDialog dialog = new OpenFileDialog
        {
            Title = "Select Key File",
            Filter = "Key files (*.json)|*.json|All files (*.*)|*.*",
            CheckFileExists = true,
            Multiselect = false
        };

        if (dialog.ShowDialog(this) == DialogResult.OK)
        {
            keyPathTextBox.Text = dialog.FileName;
        }
    }

    private void OpenButton_Click(object? sender, EventArgs e)
    {
        if (string.IsNullOrWhiteSpace(vaultPathTextBox.Text))
        {
            Warn("Enter the vault folder path.", vaultPathTextBox);
            return;
        }

        if (string.IsNullOrWhiteSpace(vaultPasswordTextBox.Text))
        {
            Warn("Enter the vault password.", vaultPasswordTextBox);
            return;
        }

        VaultConnectionOptions connection = new VaultConnectionOptions(
            VaultPath: vaultPathTextBox.Text.Trim(),
            VaultPassword: vaultPasswordTextBox.Text,
            KeyPath: ResolveKeyPath(),
            KeyPassword: NormalizeOptionalText(keyPasswordTextBox.Text));

        SessionContext = VaultSessionLauncher.OpenWithRecovery(this, _toolkit, connection);
        if (SessionContext is null)
        {
            return;
        }

        PersistRecentVault();
        DialogResult = DialogResult.OK;
        Close();
    }

    /// <summary>When external-key lookup is enabled and a key is found under
    /// <c>&lt;drive&gt;\VAULT_KEYS\&lt;name&gt;</c>, that path wins; otherwise the configured key is used.
    /// The name comes from the recent-vault entry when available, otherwise it falls back to the vault
    /// folder name; if that still finds nothing, an unambiguous single key under VAULT_KEYS is used.</summary>
    private string? ResolveKeyPath()
    {
        string? configuredKeyPath = NormalizeOptionalText(keyPathTextBox.Text);
        if (preferExternalKeyCheckBox.Checked)
        {
            string? vaultName = string.IsNullOrWhiteSpace(_initialName)
                ? DeriveVaultNameFromPath(vaultPathTextBox.Text)
                : _initialName;

            string? externalKeyPath = ExternalKeyLocator.Locate(vaultName)
                ?? ExternalKeyLocator.LocateSingleCandidate();
            if (externalKeyPath is not null)
            {
                return externalKeyPath;
            }
        }

        return configuredKeyPath;
    }

    /// <summary>Derives a vault name from its folder path (the trailing folder name), used to locate the
    /// external key when no explicit name is known (e.g. opening a vault not in the recent list).</summary>
    private static string? DeriveVaultNameFromPath(string? vaultPath)
    {
        if (string.IsNullOrWhiteSpace(vaultPath))
        {
            return null;
        }

        try
        {
            return NormalizeOptionalText(Path.GetFileName(Path.TrimEndingDirectorySeparator(vaultPath.Trim())));
        }
        catch
        {
            return null;
        }
    }

    private void PersistRecentVault()
    {
        if (SessionContext is null)
        {
            return;
        }

        string? name = _initialName ?? SessionContext.Overview.Name;
        UiStateStore.Instance.RememberRecentVault(
            SessionContext.Connection.VaultPath,
            SessionContext.Connection.KeyPath,
            name,
            preferExternalKeyCheckBox.Checked);
    }

    private void Warn(string message, Control focus)
    {
        MessageBox.Show(this, message, "Missing Information", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        focus.Focus();
    }

    private static string? NormalizeOptionalText(string value)
    {
        return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }
}
