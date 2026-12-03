namespace TheVault.WinForms;

partial class NewVaultDialog
{
    private IContainer components = null!;
    private TableLayoutPanel rootTableLayoutPanel = null!;
    private Label descriptionLabel = null!;
    private TableLayoutPanel formTableLayoutPanel = null!;
    private Label vaultPathLabel = null!;
    private TableLayoutPanel vaultPathPanel = null!;
    private TextBox vaultPathTextBox = null!;
    private Button browseVaultPathButton = null!;
    private Button recentVaultButton = null!;
    private Label nameLabel = null!;
    private TextBox nameTextBox = null!;
    private Label vaultPasswordLabel = null!;
    private TextBox vaultPasswordTextBox = null!;
    private Label keyPathLabel = null!;
    private TableLayoutPanel keyPathPanel = null!;
    private TextBox keyPathTextBox = null!;
    private Button browseKeyPathButton = null!;
    private Label keyPasswordLabel = null!;
    private TextBox keyPasswordTextBox = null!;
    private Label securityLevelLabel = null!;
    private ComboBox securityLevelComboBox = null!;
    private CheckBox preferExternalKeyCheckBox = null!;
    private ComboBox cryptoProfileComboBox = null!;
    private CheckBox compressContentCheckBox = null!;
    private CheckBox forceOverwriteCheckBox = null!;
    private Label overwriteInfoLabel = null!;
    private CheckBox showPasswordsCheckBox = null!;
    private FlowLayoutPanel buttonFlowLayoutPanel = null!;
    private Button createButton = null!;
    private Button cancelButton = null!;

    protected override void Dispose(bool disposing)
    {
        if (disposing && components is not null)
        {
            components.Dispose();
        }

        base.Dispose(disposing);
    }

    private void InitializeComponent()
    {
        rootTableLayoutPanel = new TableLayoutPanel();
        descriptionLabel = new Label();
        formTableLayoutPanel = new TableLayoutPanel();
        vaultPathLabel = new Label();
        vaultPathPanel = new TableLayoutPanel();
        vaultPathTextBox = new TextBox();
        browseVaultPathButton = new Button();
        recentVaultButton = new Button();
        nameLabel = new Label();
        nameTextBox = new TextBox();
        vaultPasswordLabel = new Label();
        vaultPasswordTextBox = new TextBox();
        keyPathLabel = new Label();
        keyPathPanel = new TableLayoutPanel();
        keyPathTextBox = new TextBox();
        browseKeyPathButton = new Button();
        keyPasswordLabel = new Label();
        keyPasswordTextBox = new TextBox();
        securityLevelLabel = new Label();
        securityLevelComboBox = new ComboBox();
        preferExternalKeyCheckBox = new CheckBox();
        cryptoProfileComboBox = new ComboBox();
        Label cryptoProfileLabel = new Label();
        compressContentCheckBox = new CheckBox();
        forceOverwriteCheckBox = new CheckBox();
        overwriteInfoLabel = new Label();
        showPasswordsCheckBox = new CheckBox();
        buttonFlowLayoutPanel = new FlowLayoutPanel();
        createButton = new Button();
        cancelButton = new Button();
        rootTableLayoutPanel.SuspendLayout();
        formTableLayoutPanel.SuspendLayout();
        vaultPathPanel.SuspendLayout();
        keyPathPanel.SuspendLayout();
        buttonFlowLayoutPanel.SuspendLayout();
        SuspendLayout();
        //
        // rootTableLayoutPanel
        //
        rootTableLayoutPanel.ColumnCount = 1;
        rootTableLayoutPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        rootTableLayoutPanel.Controls.Add(descriptionLabel, 0, 0);
        rootTableLayoutPanel.Controls.Add(formTableLayoutPanel, 0, 1);
        rootTableLayoutPanel.Controls.Add(buttonFlowLayoutPanel, 0, 2);
        rootTableLayoutPanel.Dock = DockStyle.Fill;
        rootTableLayoutPanel.Margin = new Padding(0);
        rootTableLayoutPanel.Name = "rootTableLayoutPanel";
        rootTableLayoutPanel.RowCount = 3;
        rootTableLayoutPanel.RowStyles.Add(new RowStyle());
        rootTableLayoutPanel.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
        rootTableLayoutPanel.RowStyles.Add(new RowStyle());
        rootTableLayoutPanel.TabIndex = 0;
        //
        // descriptionLabel
        //
        descriptionLabel.AutoSize = true;
        descriptionLabel.Dock = DockStyle.Fill;
        descriptionLabel.Margin = new Padding(0, 0, 0, 12);
        descriptionLabel.Name = "descriptionLabel";
        descriptionLabel.TabIndex = 0;
        descriptionLabel.Text = "Create a new vault. The owner key is generated automatically if the key file does not exist.";
        //
        // formTableLayoutPanel
        //
        formTableLayoutPanel.AutoSize = true;
        formTableLayoutPanel.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        formTableLayoutPanel.ColumnCount = 2;
        formTableLayoutPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 160F));
        formTableLayoutPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        formTableLayoutPanel.Controls.Add(vaultPathLabel, 0, 0);
        formTableLayoutPanel.Controls.Add(vaultPathPanel, 1, 0);
        formTableLayoutPanel.Controls.Add(nameLabel, 0, 1);
        formTableLayoutPanel.Controls.Add(nameTextBox, 1, 1);
        formTableLayoutPanel.Controls.Add(vaultPasswordLabel, 0, 2);
        formTableLayoutPanel.Controls.Add(vaultPasswordTextBox, 1, 2);
        formTableLayoutPanel.Controls.Add(keyPathLabel, 0, 3);
        formTableLayoutPanel.Controls.Add(keyPathPanel, 1, 3);
        formTableLayoutPanel.Controls.Add(keyPasswordLabel, 0, 4);
        formTableLayoutPanel.Controls.Add(keyPasswordTextBox, 1, 4);
        formTableLayoutPanel.Controls.Add(securityLevelLabel, 0, 5);
        formTableLayoutPanel.Controls.Add(securityLevelComboBox, 1, 5);
        formTableLayoutPanel.Controls.Add(cryptoProfileLabel, 0, 6);
        formTableLayoutPanel.Controls.Add(cryptoProfileComboBox, 1, 6);
        formTableLayoutPanel.Controls.Add(preferExternalKeyCheckBox, 1, 7);
        formTableLayoutPanel.Controls.Add(compressContentCheckBox, 1, 8);
        formTableLayoutPanel.Controls.Add(forceOverwriteCheckBox, 1, 9);
        formTableLayoutPanel.Controls.Add(overwriteInfoLabel, 1, 10);
        formTableLayoutPanel.Controls.Add(showPasswordsCheckBox, 1, 11);
        formTableLayoutPanel.Dock = DockStyle.Top;
        formTableLayoutPanel.Margin = new Padding(0, 0, 0, 12);
        formTableLayoutPanel.Name = "formTableLayoutPanel";
        formTableLayoutPanel.RowCount = 12;
        for (int i = 0; i < 12; i++)
        {
            formTableLayoutPanel.RowStyles.Add(new RowStyle());
        }
        formTableLayoutPanel.TabIndex = 1;
        cryptoProfileLabel.Anchor = AnchorStyles.Left;
        cryptoProfileLabel.AutoSize = true;
        cryptoProfileLabel.Text = "Crypto profile";
        cryptoProfileComboBox.Name = "cryptoProfileComboBox";
        cryptoProfileComboBox.Dock = DockStyle.Fill;
        cryptoProfileComboBox.DropDownStyle = ComboBoxStyle.DropDownList;
        cryptoProfileComboBox.Items.AddRange(new object[] { "RSA", "Post-quantum (ML-KEM-768 + ML-DSA-65)" });
        //
        // vaultPathLabel
        //
        vaultPathLabel.Anchor = AnchorStyles.Left;
        vaultPathLabel.AutoSize = true;
        vaultPathLabel.Margin = new Padding(0, 0, 12, 0);
        vaultPathLabel.Name = "vaultPathLabel";
        vaultPathLabel.Text = "Vault folder";
        //
        // vaultPathPanel
        //
        vaultPathPanel.AutoSize = true;
        vaultPathPanel.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        vaultPathPanel.ColumnCount = 3;
        vaultPathPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        vaultPathPanel.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        vaultPathPanel.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        vaultPathPanel.Controls.Add(vaultPathTextBox, 0, 0);
        vaultPathPanel.Controls.Add(browseVaultPathButton, 1, 0);
        vaultPathPanel.Controls.Add(recentVaultButton, 2, 0);
        vaultPathPanel.Dock = DockStyle.Fill;
        vaultPathPanel.Margin = new Padding(0, 0, 0, 8);
        vaultPathPanel.Name = "vaultPathPanel";
        vaultPathPanel.RowCount = 1;
        vaultPathPanel.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
        //
        // vaultPathTextBox
        //
        vaultPathTextBox.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        vaultPathTextBox.Margin = new Padding(0, 0, 6, 0);
        vaultPathTextBox.Name = "vaultPathTextBox";
        vaultPathTextBox.TabIndex = 0;
        //
        // browseVaultPathButton
        //
        browseVaultPathButton.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        browseVaultPathButton.AutoSize = true;
        browseVaultPathButton.Margin = new Padding(0, 0, 6, 0);
        browseVaultPathButton.Name = "browseVaultPathButton";
        browseVaultPathButton.Text = "Browse...";
        browseVaultPathButton.UseVisualStyleBackColor = true;
        browseVaultPathButton.Click += BrowseVaultPathButton_Click;
        //
        // recentVaultButton
        //
        recentVaultButton.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        recentVaultButton.AutoSize = true;
        recentVaultButton.Margin = new Padding(0);
        recentVaultButton.Name = "recentVaultButton";
        recentVaultButton.Text = "Recent...";
        recentVaultButton.UseVisualStyleBackColor = true;
        recentVaultButton.Click += RecentVaultButton_Click;
        //
        // nameLabel
        //
        nameLabel.Anchor = AnchorStyles.Left;
        nameLabel.AutoSize = true;
        nameLabel.Margin = new Padding(0, 0, 12, 0);
        nameLabel.Name = "nameLabel";
        nameLabel.Text = "Vault name (opt.)";
        //
        // nameTextBox
        //
        nameTextBox.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        nameTextBox.Margin = new Padding(0, 0, 0, 8);
        nameTextBox.Name = "nameTextBox";
        nameTextBox.TabIndex = 1;
        //
        // vaultPasswordLabel
        //
        vaultPasswordLabel.Anchor = AnchorStyles.Left;
        vaultPasswordLabel.AutoSize = true;
        vaultPasswordLabel.Margin = new Padding(0, 0, 12, 0);
        vaultPasswordLabel.Name = "vaultPasswordLabel";
        vaultPasswordLabel.Text = "Vault password";
        //
        // vaultPasswordTextBox
        //
        vaultPasswordTextBox.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        vaultPasswordTextBox.Margin = new Padding(0, 0, 0, 8);
        vaultPasswordTextBox.Name = "vaultPasswordTextBox";
        vaultPasswordTextBox.TabIndex = 2;
        vaultPasswordTextBox.UseSystemPasswordChar = true;
        //
        // keyPathLabel
        //
        keyPathLabel.Anchor = AnchorStyles.Left;
        keyPathLabel.AutoSize = true;
        keyPathLabel.Margin = new Padding(0, 0, 12, 0);
        keyPathLabel.Name = "keyPathLabel";
        keyPathLabel.Text = "Key file (opt.)";
        //
        // keyPathPanel
        //
        keyPathPanel.AutoSize = true;
        keyPathPanel.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        keyPathPanel.ColumnCount = 2;
        keyPathPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        keyPathPanel.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        keyPathPanel.Controls.Add(keyPathTextBox, 0, 0);
        keyPathPanel.Controls.Add(browseKeyPathButton, 1, 0);
        keyPathPanel.Dock = DockStyle.Fill;
        keyPathPanel.Margin = new Padding(0, 0, 0, 8);
        keyPathPanel.Name = "keyPathPanel";
        keyPathPanel.RowCount = 1;
        keyPathPanel.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
        //
        // keyPathTextBox
        //
        keyPathTextBox.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        keyPathTextBox.Margin = new Padding(0, 0, 6, 0);
        keyPathTextBox.Name = "keyPathTextBox";
        keyPathTextBox.TabIndex = 0;
        //
        // browseKeyPathButton
        //
        browseKeyPathButton.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        browseKeyPathButton.AutoSize = true;
        browseKeyPathButton.Margin = new Padding(0);
        browseKeyPathButton.Name = "browseKeyPathButton";
        browseKeyPathButton.Text = "Browse...";
        browseKeyPathButton.UseVisualStyleBackColor = true;
        browseKeyPathButton.Click += BrowseKeyPathButton_Click;
        //
        // keyPasswordLabel
        //
        keyPasswordLabel.Anchor = AnchorStyles.Left;
        keyPasswordLabel.AutoSize = true;
        keyPasswordLabel.Margin = new Padding(0, 0, 12, 0);
        keyPasswordLabel.Name = "keyPasswordLabel";
        keyPasswordLabel.Text = "Key password (opt.)";
        //
        // keyPasswordTextBox
        //
        keyPasswordTextBox.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        keyPasswordTextBox.Margin = new Padding(0, 0, 0, 8);
        keyPasswordTextBox.Name = "keyPasswordTextBox";
        keyPasswordTextBox.TabIndex = 3;
        keyPasswordTextBox.UseSystemPasswordChar = true;
        //
        // securityLevelLabel
        //
        securityLevelLabel.Anchor = AnchorStyles.Left;
        securityLevelLabel.AutoSize = true;
        securityLevelLabel.Margin = new Padding(0, 0, 12, 0);
        securityLevelLabel.Name = "securityLevelLabel";
        securityLevelLabel.Text = "Security level";
        //
        // securityLevelComboBox
        //
        securityLevelComboBox.Anchor = AnchorStyles.Left;
        securityLevelComboBox.DropDownStyle = ComboBoxStyle.DropDownList;
        securityLevelComboBox.FormattingEnabled = true;
        securityLevelComboBox.Margin = new Padding(0, 0, 0, 8);
        securityLevelComboBox.Name = "securityLevelComboBox";
        securityLevelComboBox.Size = new Size(300, 23);
        securityLevelComboBox.TabIndex = 4;
        //
        // preferExternalKeyCheckBox
        //
        preferExternalKeyCheckBox.AutoSize = true;
        preferExternalKeyCheckBox.Margin = new Padding(0, 4, 0, 4);
        preferExternalKeyCheckBox.Name = "preferExternalKeyCheckBox";
        preferExternalKeyCheckBox.TabIndex = 5;
        preferExternalKeyCheckBox.Text = "Store/find private key on external drives (\\VAULT_KEYS\\<name>)";
        preferExternalKeyCheckBox.UseVisualStyleBackColor = true;
        //
        // compressContentCheckBox
        //
        compressContentCheckBox.AutoSize = true;
        compressContentCheckBox.Margin = new Padding(0, 4, 0, 4);
        compressContentCheckBox.Name = "compressContentCheckBox";
        compressContentCheckBox.TabIndex = 6;
        compressContentCheckBox.Text = "Compress file contents before encryption";
        compressContentCheckBox.UseVisualStyleBackColor = true;
        //
        // forceOverwriteCheckBox
        //
        forceOverwriteCheckBox.AutoSize = true;
        forceOverwriteCheckBox.Margin = new Padding(0, 4, 0, 0);
        forceOverwriteCheckBox.Name = "forceOverwriteCheckBox";
        forceOverwriteCheckBox.TabIndex = 7;
        forceOverwriteCheckBox.Text = "Overwrite existing vault metadata and encrypted index (force)";
        forceOverwriteCheckBox.UseVisualStyleBackColor = true;
        //
        // overwriteInfoLabel
        //
        overwriteInfoLabel.AutoSize = true;
        overwriteInfoLabel.ForeColor = SystemColors.GrayText;
        overwriteInfoLabel.Margin = new Padding(20, 0, 0, 4);
        overwriteInfoLabel.Name = "overwriteInfoLabel";
        overwriteInfoLabel.Text = "Force re-initializes the vault and discards its current encrypted contents.";
        //
        // showPasswordsCheckBox
        //
        showPasswordsCheckBox.AutoSize = true;
        showPasswordsCheckBox.Margin = new Padding(0, 4, 0, 0);
        showPasswordsCheckBox.Name = "showPasswordsCheckBox";
        showPasswordsCheckBox.TabIndex = 8;
        showPasswordsCheckBox.Text = "Show passwords";
        showPasswordsCheckBox.UseVisualStyleBackColor = true;
        showPasswordsCheckBox.CheckedChanged += ShowPasswordsCheckBox_CheckedChanged;
        //
        // buttonFlowLayoutPanel
        //
        buttonFlowLayoutPanel.AutoSize = true;
        buttonFlowLayoutPanel.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        buttonFlowLayoutPanel.Controls.Add(createButton);
        buttonFlowLayoutPanel.Controls.Add(cancelButton);
        buttonFlowLayoutPanel.Dock = DockStyle.Fill;
        buttonFlowLayoutPanel.FlowDirection = FlowDirection.RightToLeft;
        buttonFlowLayoutPanel.Margin = new Padding(0);
        buttonFlowLayoutPanel.Name = "buttonFlowLayoutPanel";
        buttonFlowLayoutPanel.TabIndex = 2;
        //
        // createButton
        //
        createButton.AutoSize = true;
        createButton.Margin = new Padding(8, 0, 0, 0);
        createButton.Name = "createButton";
        createButton.Padding = new Padding(12, 0, 12, 0);
        createButton.Text = "Create";
        createButton.UseVisualStyleBackColor = true;
        createButton.Click += CreateButton_Click;
        //
        // cancelButton
        //
        cancelButton.AutoSize = true;
        cancelButton.DialogResult = DialogResult.Cancel;
        cancelButton.Margin = new Padding(0);
        cancelButton.Name = "cancelButton";
        cancelButton.Padding = new Padding(12, 0, 12, 0);
        cancelButton.Text = "Cancel";
        cancelButton.UseVisualStyleBackColor = true;
        //
        // NewVaultDialog
        //
        AcceptButton = createButton;
        AutoScaleDimensions = new SizeF(7F, 15F);
        AutoScaleMode = AutoScaleMode.Font;
        CancelButton = cancelButton;
        ClientSize = new Size(620, 504);
        Controls.Add(rootTableLayoutPanel);
        DoubleBuffered = true;
        MaximizeBox = false;
        MinimizeBox = false;
        MinimumSize = new Size(560, 494);
        Name = "NewVaultDialog";
        Padding = new Padding(16);
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        Text = "New Vault";
        rootTableLayoutPanel.ResumeLayout(false);
        rootTableLayoutPanel.PerformLayout();
        formTableLayoutPanel.ResumeLayout(false);
        formTableLayoutPanel.PerformLayout();
        vaultPathPanel.ResumeLayout(false);
        vaultPathPanel.PerformLayout();
        keyPathPanel.ResumeLayout(false);
        keyPathPanel.PerformLayout();
        buttonFlowLayoutPanel.ResumeLayout(false);
        buttonFlowLayoutPanel.PerformLayout();
        ResumeLayout(false);
        PerformLayout();
    }
}
