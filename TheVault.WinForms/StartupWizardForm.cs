namespace TheVault.WinForms;

public partial class StartupWizardForm : Form
{
    private readonly IVaultToolkit _toolkit;
    private readonly VaultConnectionOptions? _initialConnection;
    private int _currentStep;

    public StartupWizardForm(IVaultToolkit toolkit, VaultConnectionOptions? initialConnection = null)
    {
        _toolkit = toolkit ?? throw new ArgumentNullException(nameof(toolkit));
        _initialConnection = initialConnection;

        InitializeComponent();
        PopulateInitialValues();
        UpdateModeSpecificControls();
        UpdateStepView();
    }

    public VaultSessionContext? SessionContext { get; private set; }

    private WizardMode CurrentMode => createVaultRadioButton.Checked ? WizardMode.NewVault : WizardMode.ExistingVault;

    private void PopulateInitialValues()
    {
        vaultPathTextBox.Text = _initialConnection?.VaultPath ?? string.Empty;
        vaultPasswordTextBox.Text = _initialConnection?.VaultPassword ?? string.Empty;
        keyPathTextBox.Text = _initialConnection?.KeyPath ?? string.Empty;
        keyPasswordTextBox.Text = _initialConnection?.KeyPassword ?? string.Empty;

        if (_initialConnection is not null)
        {
            openVaultRadioButton.Checked = true;
        }
    }

    private void CreateVaultRadioButton_CheckedChanged(object? sender, EventArgs e)
    {
        UpdateModeSpecificControls();
        UpdateSummary();
    }

    private void OpenVaultRadioButton_CheckedChanged(object? sender, EventArgs e)
    {
        UpdateModeSpecificControls();
        UpdateSummary();
    }

    private void BrowseVaultPathButton_Click(object? sender, EventArgs e)
    {
        using FolderBrowserDialog dialog = new FolderBrowserDialog
        {
            Description = "Select the vault folder.",
            ShowNewFolderButton = CurrentMode == WizardMode.NewVault,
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

    private void RecentVaultPathButton_Click(object? sender, EventArgs e)
    {
        using VaultPathSelectionDialog dialog = new VaultPathSelectionDialog(
            UiStateStore.Instance.GetRecentVaults(),
            vaultPathTextBox.Text,
            CurrentMode == WizardMode.NewVault);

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
            CheckFileExists = CurrentMode == WizardMode.ExistingVault,
            Multiselect = false
        };

        if (dialog.ShowDialog(this) == DialogResult.OK)
        {
            keyPathTextBox.Text = dialog.FileName;
        }
    }

    private void BackButton_Click(object? sender, EventArgs e)
    {
        if (_currentStep <= 0)
        {
            return;
        }

        _currentStep--;
        UpdateStepView();
    }

    private void NextButton_Click(object? sender, EventArgs e)
    {
        if (!ValidateCurrentStep())
        {
            return;
        }

        _currentStep++;
        UpdateStepView();
    }

    private void FinishButton_Click(object? sender, EventArgs e)
    {
        if (!ValidateCurrentStep())
        {
            return;
        }

        try
        {
            SessionContext = CurrentMode == WizardMode.NewVault
                ? ProgressDialog.Execute(this, "Creating Vault", "Creating the vault and validating the session...", CreateNewVaultSessionAsync)
                : ProgressDialog.Execute(this, "Opening Vault", "Opening the vault and validating the session...", CreateExistingVaultSessionAsync);

            UiStateStore.Instance.RememberRecentVault(SessionContext.Connection.VaultPath, SessionContext.Connection.KeyPath);
            DialogResult = DialogResult.OK;
            Close();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Vault Setup Failed", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private async Task<VaultSessionContext> CreateNewVaultSessionAsync(VaultExecutionOptions options)
    {
        InitializeVaultRequest request = new InitializeVaultRequest(
            VaultPath: vaultPathTextBox.Text.Trim(),
            VaultPassword: vaultPasswordTextBox.Text,
            KeyPath: NormalizeOptionalText(keyPathTextBox.Text),
            KeyPassword: NormalizeOptionalText(keyPasswordTextBox.Text),
            Force: forceInitializeCheckBox.Checked);

        await _toolkit.InitializeVaultAsync(request, options.CancellationToken);
        return await CreateExistingVaultSessionAsync(options);
    }

    private async Task<VaultSessionContext> CreateExistingVaultSessionAsync(VaultExecutionOptions options)
    {
        VaultConnectionOptions connection = new VaultConnectionOptions(
            VaultPath: vaultPathTextBox.Text.Trim(),
            VaultPassword: vaultPasswordTextBox.Text,
            KeyPath: NormalizeOptionalText(keyPathTextBox.Text),
            KeyPassword: NormalizeOptionalText(keyPasswordTextBox.Text));

        IVaultClient client = _toolkit.CreateClient(connection);
        VaultOverview overview = await client.GetOverviewAsync(options.CancellationToken);
        VaultSessionInfo sessionInfo = await client.GetSessionInfoAsync(options.CancellationToken);
        return new VaultSessionContext(_toolkit, client, connection, overview, sessionInfo);
    }

    private void UpdateModeSpecificControls()
    {
        bool isNewVault = CurrentMode == WizardMode.NewVault;
        forceInitializeCheckBox.Visible = isNewVault;
        forceInitializeCheckBox.Enabled = isNewVault;
        overwriteInfoLabel.Visible = isNewVault;
    }

    private void UpdateStepView()
    {
        welcomePanel.Visible = _currentStep == 0;
        connectionPanel.Visible = _currentStep == 1;
        summaryPanel.Visible = _currentStep == 2;

        backButton.Enabled = _currentStep > 0;
        nextButton.Visible = _currentStep < 2;
        finishButton.Visible = _currentStep == 2;
        AcceptButton = _currentStep == 2 ? finishButton : nextButton;

        switch (_currentStep)
        {
            case 0:
                titleLabel.Text = "Welcome";
                subtitleLabel.Text = "Choose whether you want to create a new vault or open an existing one.";
                break;
            case 1:
                titleLabel.Text = CurrentMode == WizardMode.NewVault ? "Create Vault" : "Open Vault";
                subtitleLabel.Text = "Enter the folder, passwords and optional key details for this session.";
                break;
            default:
                titleLabel.Text = "Summary";
                subtitleLabel.Text = "Review the settings below, then finish the wizard to open the application.";
                UpdateSummary();
                break;
        }

        stepLabel.Text = $"Step {_currentStep + 1} of 3";
    }

    private void UpdateSummary()
    {
        summaryTextBox.Text =
            $"Mode: {(CurrentMode == WizardMode.NewVault ? "Create a new vault" : "Open an existing vault")}{Environment.NewLine}" +
            $"Vault folder: {vaultPathTextBox.Text.Trim()}{Environment.NewLine}" +
            $"Vault password: {(string.IsNullOrWhiteSpace(vaultPasswordTextBox.Text) ? "(missing)" : "Provided")}{Environment.NewLine}" +
            $"Key file: {FormatOptionalText(keyPathTextBox.Text)}{Environment.NewLine}" +
            $"Key password: {(string.IsNullOrWhiteSpace(keyPasswordTextBox.Text) ? "Default to vault password" : "Provided")}{Environment.NewLine}" +
            $"Overwrite existing metadata: {(forceInitializeCheckBox.Checked ? "Yes" : "No")}";
    }

    private bool ValidateCurrentStep()
    {
        if (_currentStep == 1 || _currentStep == 2)
        {
            if (string.IsNullOrWhiteSpace(vaultPathTextBox.Text))
            {
                MessageBox.Show(this, "Enter the vault folder path.", "Missing Vault Folder", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                vaultPathTextBox.Focus();
                _currentStep = 1;
                UpdateStepView();
                return false;
            }

            if (string.IsNullOrWhiteSpace(vaultPasswordTextBox.Text))
            {
                MessageBox.Show(this, "Enter the vault password.", "Missing Password", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                vaultPasswordTextBox.Focus();
                _currentStep = 1;
                UpdateStepView();
                return false;
            }
        }

        return true;
    }

    private static string? NormalizeOptionalText(string value)
    {
        return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }

    private static string FormatOptionalText(string value)
    {
        return string.IsNullOrWhiteSpace(value) ? "Use the default vault key" : value.Trim();
    }
}
