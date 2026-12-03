namespace TheVault.WinForms;

public partial class NewVaultDialog : Form
{
    private readonly IVaultToolkit _toolkit;

    public NewVaultDialog(IVaultToolkit toolkit)
    {
        _toolkit = toolkit ?? throw new ArgumentNullException(nameof(toolkit));

        InitializeComponent();
        cryptoProfileComboBox.SelectedIndex = 0;

        securityLevelComboBox.Items.AddRange(new object[]
        {
            "Standard – Argon2id, 64 MiB",
            "High – Argon2id, 256 MiB",
            "Paranoid – Argon2id, 1 GiB"
        });
        securityLevelComboBox.SelectedIndex = 0;

        compressContentCheckBox.Checked = UiStateStore.Instance.DefaultCompressContent;
        preferExternalKeyCheckBox.Checked = UiStateStore.Instance.DefaultPreferExternalKey;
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
            Description = "Select the folder for the new vault.",
            ShowNewFolderButton = true,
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
            allowFolderCreation: true);

        if (dialog.ShowDialog(this) == DialogResult.OK && !string.IsNullOrWhiteSpace(dialog.SelectedVaultPath))
        {
            vaultPathTextBox.Text = dialog.SelectedVaultPath;
        }
    }

    private void BrowseKeyPathButton_Click(object? sender, EventArgs e)
    {
        using OpenFileDialog dialog = new OpenFileDialog
        {
            Title = "Select Key File",
            Filter = "Key files (*.json)|*.json|All files (*.*)|*.*",
            CheckFileExists = false,
            Multiselect = false
        };

        if (dialog.ShowDialog(this) == DialogResult.OK)
        {
            keyPathTextBox.Text = dialog.FileName;
        }
    }

    private void CreateButton_Click(object? sender, EventArgs e)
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

        string? name = NormalizeOptionalText(nameTextBox.Text);
        string? keyPath;
        try
        {
            keyPath = ResolveCreationKeyPath(name);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Cannot Create Vault", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        (int? argonMemoryKiB, int? argonIterations, int? argonParallelism) = GetSelectedArgonProfile();
        InitializeVaultRequest request = new InitializeVaultRequest(
            VaultPath: vaultPathTextBox.Text.Trim(),
            VaultPassword: vaultPasswordTextBox.Text,
            KeyPath: keyPath,
            KeyPassword: NormalizeOptionalText(keyPasswordTextBox.Text),
            Force: forceOverwriteCheckBox.Checked,
            Compress: compressContentCheckBox.Checked,
            Name: name,
            ArgonMemoryKiB: argonMemoryKiB,
            ArgonIterations: argonIterations,
            ArgonParallelism: argonParallelism)
        {
            Profile = cryptoProfileComboBox.SelectedIndex == 1 ? VaultCryptoProfile.PostQuantum : VaultCryptoProfile.Rsa
        };

        VaultConnectionOptions connection = new VaultConnectionOptions(
            VaultPath: request.VaultPath,
            VaultPassword: request.VaultPassword,
            KeyPath: keyPath,
            KeyPassword: request.KeyPassword);

        try
        {
            SessionContext = ProgressDialog.Execute(
                this,
                "Creating Vault",
                "Creating the vault and opening the session...",
                async options =>
                {
                    await _toolkit.InitializeVaultAsync(request, options.CancellationToken);
                    return await VaultSessionLauncher.CreateSessionAsync(_toolkit, connection, options.CancellationToken);
                });
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Create Vault Failed", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }

        PersistRecentVault(name);
        DialogResult = DialogResult.OK;
        Close();
    }

    private (int? MemoryKiB, int? Iterations, int? Parallelism) GetSelectedArgonProfile()
    {
        return securityLevelComboBox.SelectedIndex switch
        {
            1 => (262144, 4, 1),
            2 => (1048576, 5, 2),
            _ => (null, null, null)
        };
    }

    /// <summary>For external-key storage (and no explicit key path), the owner key is created on an
    /// external drive under <c>&lt;drive&gt;\VAULT_KEYS\&lt;name&gt;\owner.key.json</c>; otherwise the
    /// configured/default path is used.</summary>
    private string? ResolveCreationKeyPath(string? vaultName)
    {
        string? configuredKeyPath = NormalizeOptionalText(keyPathTextBox.Text);
        if (!preferExternalKeyCheckBox.Checked || configuredKeyPath is not null)
        {
            return configuredKeyPath;
        }

        string? externalKeyPath = ExternalKeyLocator.ResolveCreationKeyPath(vaultName);
        if (externalKeyPath is null)
        {
            throw new InvalidOperationException(
                "External key storage is enabled, but the owner key cannot be placed externally. " +
                "Give the vault a name and make sure an external (non-system) drive is ready " +
                "(the key is created under \\VAULT_KEYS\\<name>), or disable external key storage.");
        }

        return externalKeyPath;
    }

    private void PersistRecentVault(string? name)
    {
        if (SessionContext is null)
        {
            return;
        }

        UiStateStore.Instance.RememberRecentVault(
            SessionContext.Connection.VaultPath,
            SessionContext.Connection.KeyPath,
            name ?? SessionContext.Overview.Name,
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
