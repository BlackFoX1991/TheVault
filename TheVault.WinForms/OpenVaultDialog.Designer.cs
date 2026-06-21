namespace TheVault.WinForms;

partial class OpenVaultDialog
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
    private Label vaultPasswordLabel = null!;
    private TextBox vaultPasswordTextBox = null!;
    private Label keyPathLabel = null!;
    private TableLayoutPanel keyPathPanel = null!;
    private TextBox keyPathTextBox = null!;
    private Button browseKeyPathButton = null!;
    private Label keyPasswordLabel = null!;
    private TextBox keyPasswordTextBox = null!;
    private CheckBox preferExternalKeyCheckBox = null!;
    private CheckBox showPasswordsCheckBox = null!;
    private FlowLayoutPanel buttonFlowLayoutPanel = null!;
    private Button openButton = null!;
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
        vaultPasswordLabel = new Label();
        vaultPasswordTextBox = new TextBox();
        keyPathLabel = new Label();
        keyPathPanel = new TableLayoutPanel();
        keyPathTextBox = new TextBox();
        browseKeyPathButton = new Button();
        keyPasswordLabel = new Label();
        keyPasswordTextBox = new TextBox();
        preferExternalKeyCheckBox = new CheckBox();
        showPasswordsCheckBox = new CheckBox();
        buttonFlowLayoutPanel = new FlowLayoutPanel();
        openButton = new Button();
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
        descriptionLabel.Text = "Open an existing vault. Enter the folder and the password for this session.";
        //
        // formTableLayoutPanel
        //
        formTableLayoutPanel.AutoSize = true;
        formTableLayoutPanel.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        formTableLayoutPanel.ColumnCount = 2;
        formTableLayoutPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 150F));
        formTableLayoutPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        formTableLayoutPanel.Controls.Add(vaultPathLabel, 0, 0);
        formTableLayoutPanel.Controls.Add(vaultPathPanel, 1, 0);
        formTableLayoutPanel.Controls.Add(vaultPasswordLabel, 0, 1);
        formTableLayoutPanel.Controls.Add(vaultPasswordTextBox, 1, 1);
        formTableLayoutPanel.Controls.Add(keyPathLabel, 0, 2);
        formTableLayoutPanel.Controls.Add(keyPathPanel, 1, 2);
        formTableLayoutPanel.Controls.Add(keyPasswordLabel, 0, 3);
        formTableLayoutPanel.Controls.Add(keyPasswordTextBox, 1, 3);
        formTableLayoutPanel.Controls.Add(preferExternalKeyCheckBox, 1, 4);
        formTableLayoutPanel.Controls.Add(showPasswordsCheckBox, 1, 5);
        formTableLayoutPanel.Dock = DockStyle.Top;
        formTableLayoutPanel.Margin = new Padding(0, 0, 0, 12);
        formTableLayoutPanel.Name = "formTableLayoutPanel";
        formTableLayoutPanel.RowCount = 6;
        for (int i = 0; i < 6; i++)
        {
            formTableLayoutPanel.RowStyles.Add(new RowStyle());
        }
        formTableLayoutPanel.TabIndex = 1;
        //
        // vaultPathLabel
        //
        vaultPathLabel.Anchor = AnchorStyles.Left;
        vaultPathLabel.AutoSize = true;
        vaultPathLabel.Margin = new Padding(0, 0, 12, 0);
        vaultPathLabel.Name = "vaultPathLabel";
        vaultPathLabel.TabIndex = 0;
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
        vaultPathPanel.TabIndex = 0;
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
        // vaultPasswordLabel
        //
        vaultPasswordLabel.Anchor = AnchorStyles.Left;
        vaultPasswordLabel.AutoSize = true;
        vaultPasswordLabel.Margin = new Padding(0, 0, 12, 0);
        vaultPasswordLabel.Name = "vaultPasswordLabel";
        vaultPasswordLabel.TabIndex = 0;
        vaultPasswordLabel.Text = "Vault password";
        //
        // vaultPasswordTextBox
        //
        vaultPasswordTextBox.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        vaultPasswordTextBox.Margin = new Padding(0, 0, 0, 8);
        vaultPasswordTextBox.Name = "vaultPasswordTextBox";
        vaultPasswordTextBox.TabIndex = 1;
        vaultPasswordTextBox.UseSystemPasswordChar = true;
        //
        // keyPathLabel
        //
        keyPathLabel.Anchor = AnchorStyles.Left;
        keyPathLabel.AutoSize = true;
        keyPathLabel.Margin = new Padding(0, 0, 12, 0);
        keyPathLabel.Name = "keyPathLabel";
        keyPathLabel.TabIndex = 0;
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
        keyPathPanel.TabIndex = 0;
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
        keyPasswordLabel.TabIndex = 0;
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
        // preferExternalKeyCheckBox
        //
        preferExternalKeyCheckBox.AutoSize = true;
        preferExternalKeyCheckBox.Margin = new Padding(0, 4, 0, 4);
        preferExternalKeyCheckBox.Name = "preferExternalKeyCheckBox";
        preferExternalKeyCheckBox.TabIndex = 4;
        preferExternalKeyCheckBox.Text = "Find private key on external drives (\\VAULT_KEYS\\<name>)";
        preferExternalKeyCheckBox.UseVisualStyleBackColor = true;
        //
        // showPasswordsCheckBox
        //
        showPasswordsCheckBox.AutoSize = true;
        showPasswordsCheckBox.Margin = new Padding(0, 4, 0, 0);
        showPasswordsCheckBox.Name = "showPasswordsCheckBox";
        showPasswordsCheckBox.TabIndex = 5;
        showPasswordsCheckBox.Text = "Show passwords";
        showPasswordsCheckBox.UseVisualStyleBackColor = true;
        showPasswordsCheckBox.CheckedChanged += ShowPasswordsCheckBox_CheckedChanged;
        //
        // buttonFlowLayoutPanel
        //
        buttonFlowLayoutPanel.AutoSize = true;
        buttonFlowLayoutPanel.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        buttonFlowLayoutPanel.Controls.Add(openButton);
        buttonFlowLayoutPanel.Controls.Add(cancelButton);
        buttonFlowLayoutPanel.Dock = DockStyle.Fill;
        buttonFlowLayoutPanel.FlowDirection = FlowDirection.RightToLeft;
        buttonFlowLayoutPanel.Margin = new Padding(0);
        buttonFlowLayoutPanel.Name = "buttonFlowLayoutPanel";
        buttonFlowLayoutPanel.TabIndex = 2;
        //
        // openButton
        //
        openButton.AutoSize = true;
        openButton.Margin = new Padding(8, 0, 0, 0);
        openButton.Name = "openButton";
        openButton.Padding = new Padding(12, 0, 12, 0);
        openButton.Text = "Open";
        openButton.UseVisualStyleBackColor = true;
        openButton.Click += OpenButton_Click;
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
        // OpenVaultDialog
        //
        AcceptButton = openButton;
        AutoScaleDimensions = new SizeF(7F, 15F);
        AutoScaleMode = AutoScaleMode.Font;
        CancelButton = cancelButton;
        ClientSize = new Size(560, 320);
        Controls.Add(rootTableLayoutPanel);
        DoubleBuffered = true;
        MaximizeBox = false;
        MinimizeBox = false;
        MinimumSize = new Size(520, 300);
        Name = "OpenVaultDialog";
        Padding = new Padding(16);
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        Text = "Open Vault";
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
