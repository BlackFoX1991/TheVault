namespace TheVault.WinForms;

partial class VaultSettingsDialog
{
    private IContainer components = null!;
    private TableLayoutPanel rootTableLayoutPanel = null!;
    private Label descriptionLabel = null!;
    private GroupBox generalGroupBox = null!;
    private TableLayoutPanel generalTableLayoutPanel = null!;
    private Label nameLabel = null!;
    private TextBox nameTextBox = null!;
    private CheckBox preferExternalKeyCheckBox = null!;
    private GroupBox infoGroupBox = null!;
    private ListView infoListView = null!;
    private ColumnHeader infoKeyColumn = null!;
    private ColumnHeader infoValueColumn = null!;
    private GroupBox maintenanceGroupBox = null!;
    private FlowLayoutPanel maintenanceFlowLayoutPanel = null!;
    private Button changeVaultPasswordButton = null!;
    private Button changeKeyPasswordButton = null!;
    private Button verifyButton = null!;
    private Button repairButton = null!;
    private FlowLayoutPanel buttonFlowLayoutPanel = null!;
    private Button okButton = null!;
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
        generalGroupBox = new GroupBox();
        generalTableLayoutPanel = new TableLayoutPanel();
        nameLabel = new Label();
        nameTextBox = new TextBox();
        preferExternalKeyCheckBox = new CheckBox();
        infoGroupBox = new GroupBox();
        infoListView = new ListView();
        infoKeyColumn = new ColumnHeader();
        infoValueColumn = new ColumnHeader();
        maintenanceGroupBox = new GroupBox();
        maintenanceFlowLayoutPanel = new FlowLayoutPanel();
        changeVaultPasswordButton = new Button();
        changeKeyPasswordButton = new Button();
        verifyButton = new Button();
        repairButton = new Button();
        buttonFlowLayoutPanel = new FlowLayoutPanel();
        okButton = new Button();
        cancelButton = new Button();
        rootTableLayoutPanel.SuspendLayout();
        generalGroupBox.SuspendLayout();
        generalTableLayoutPanel.SuspendLayout();
        infoGroupBox.SuspendLayout();
        maintenanceGroupBox.SuspendLayout();
        maintenanceFlowLayoutPanel.SuspendLayout();
        buttonFlowLayoutPanel.SuspendLayout();
        SuspendLayout();
        //
        // rootTableLayoutPanel
        //
        rootTableLayoutPanel.ColumnCount = 1;
        rootTableLayoutPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        rootTableLayoutPanel.Controls.Add(descriptionLabel, 0, 0);
        rootTableLayoutPanel.Controls.Add(generalGroupBox, 0, 1);
        rootTableLayoutPanel.Controls.Add(infoGroupBox, 0, 2);
        rootTableLayoutPanel.Controls.Add(maintenanceGroupBox, 0, 3);
        rootTableLayoutPanel.Controls.Add(buttonFlowLayoutPanel, 0, 4);
        rootTableLayoutPanel.Dock = DockStyle.Fill;
        rootTableLayoutPanel.Location = new Point(16, 16);
        rootTableLayoutPanel.Margin = new Padding(0);
        rootTableLayoutPanel.Name = "rootTableLayoutPanel";
        rootTableLayoutPanel.RowCount = 5;
        rootTableLayoutPanel.RowStyles.Add(new RowStyle());
        rootTableLayoutPanel.RowStyles.Add(new RowStyle());
        rootTableLayoutPanel.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
        rootTableLayoutPanel.RowStyles.Add(new RowStyle());
        rootTableLayoutPanel.RowStyles.Add(new RowStyle());
        rootTableLayoutPanel.Size = new Size(528, 504);
        rootTableLayoutPanel.TabIndex = 0;
        //
        // descriptionLabel
        //
        descriptionLabel.AutoSize = true;
        descriptionLabel.Dock = DockStyle.Fill;
        descriptionLabel.Margin = new Padding(0, 0, 0, 12);
        descriptionLabel.Name = "descriptionLabel";
        descriptionLabel.TabIndex = 0;
        descriptionLabel.Text = "Settings for the currently open vault.";
        //
        // generalGroupBox
        //
        generalGroupBox.AutoSize = true;
        generalGroupBox.Controls.Add(generalTableLayoutPanel);
        generalGroupBox.Dock = DockStyle.Fill;
        generalGroupBox.Margin = new Padding(0, 0, 0, 12);
        generalGroupBox.Name = "generalGroupBox";
        generalGroupBox.Padding = new Padding(12);
        generalGroupBox.TabIndex = 1;
        generalGroupBox.TabStop = false;
        generalGroupBox.Text = "General";
        //
        // generalTableLayoutPanel
        //
        generalTableLayoutPanel.AutoSize = true;
        generalTableLayoutPanel.ColumnCount = 2;
        generalTableLayoutPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 150F));
        generalTableLayoutPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        generalTableLayoutPanel.Controls.Add(nameLabel, 0, 0);
        generalTableLayoutPanel.Controls.Add(nameTextBox, 1, 0);
        generalTableLayoutPanel.Controls.Add(preferExternalKeyCheckBox, 1, 1);
        generalTableLayoutPanel.Dock = DockStyle.Fill;
        generalTableLayoutPanel.Name = "generalTableLayoutPanel";
        generalTableLayoutPanel.RowCount = 2;
        generalTableLayoutPanel.RowStyles.Add(new RowStyle());
        generalTableLayoutPanel.RowStyles.Add(new RowStyle());
        generalTableLayoutPanel.TabIndex = 0;
        //
        // nameLabel
        //
        nameLabel.Anchor = AnchorStyles.Left;
        nameLabel.AutoSize = true;
        nameLabel.Margin = new Padding(0, 0, 12, 0);
        nameLabel.Name = "nameLabel";
        nameLabel.TabIndex = 0;
        nameLabel.Text = "Vault name";
        //
        // nameTextBox
        //
        nameTextBox.Dock = DockStyle.Fill;
        nameTextBox.Margin = new Padding(0, 0, 0, 8);
        nameTextBox.Name = "nameTextBox";
        nameTextBox.TabIndex = 0;
        //
        // preferExternalKeyCheckBox
        //
        preferExternalKeyCheckBox.AutoSize = true;
        preferExternalKeyCheckBox.Margin = new Padding(0, 4, 0, 0);
        preferExternalKeyCheckBox.Name = "preferExternalKeyCheckBox";
        preferExternalKeyCheckBox.TabIndex = 1;
        preferExternalKeyCheckBox.Text = "Find private key on external drives (\\VAULT_KEYS\\<name>)";
        preferExternalKeyCheckBox.UseVisualStyleBackColor = true;
        //
        // infoGroupBox
        //
        infoGroupBox.Controls.Add(infoListView);
        infoGroupBox.Dock = DockStyle.Fill;
        infoGroupBox.Margin = new Padding(0, 0, 0, 12);
        infoGroupBox.Name = "infoGroupBox";
        infoGroupBox.Padding = new Padding(12);
        infoGroupBox.TabIndex = 2;
        infoGroupBox.TabStop = false;
        infoGroupBox.Text = "Information";
        //
        // infoListView
        //
        infoListView.Columns.AddRange(new ColumnHeader[] { infoKeyColumn, infoValueColumn });
        infoListView.Dock = DockStyle.Fill;
        infoListView.FullRowSelect = true;
        infoListView.GridLines = true;
        infoListView.HeaderStyle = ColumnHeaderStyle.Nonclickable;
        infoListView.MultiSelect = false;
        infoListView.Name = "infoListView";
        infoListView.TabIndex = 0;
        infoListView.UseCompatibleStateImageBehavior = false;
        infoListView.View = View.Details;
        //
        // infoKeyColumn
        //
        infoKeyColumn.Text = "Property";
        infoKeyColumn.Width = 150;
        //
        // infoValueColumn
        //
        infoValueColumn.Text = "Value";
        infoValueColumn.Width = 320;
        //
        // maintenanceGroupBox
        //
        maintenanceGroupBox.AutoSize = true;
        maintenanceGroupBox.Controls.Add(maintenanceFlowLayoutPanel);
        maintenanceGroupBox.Dock = DockStyle.Fill;
        maintenanceGroupBox.Margin = new Padding(0, 0, 0, 12);
        maintenanceGroupBox.Name = "maintenanceGroupBox";
        maintenanceGroupBox.Padding = new Padding(12);
        maintenanceGroupBox.TabIndex = 3;
        maintenanceGroupBox.TabStop = false;
        maintenanceGroupBox.Text = "Maintenance";
        //
        // maintenanceFlowLayoutPanel
        //
        maintenanceFlowLayoutPanel.AutoSize = true;
        maintenanceFlowLayoutPanel.Controls.Add(changeVaultPasswordButton);
        maintenanceFlowLayoutPanel.Controls.Add(changeKeyPasswordButton);
        maintenanceFlowLayoutPanel.Controls.Add(verifyButton);
        maintenanceFlowLayoutPanel.Controls.Add(repairButton);
        maintenanceFlowLayoutPanel.Dock = DockStyle.Fill;
        maintenanceFlowLayoutPanel.Name = "maintenanceFlowLayoutPanel";
        maintenanceFlowLayoutPanel.TabIndex = 0;
        maintenanceFlowLayoutPanel.WrapContents = true;
        //
        // changeVaultPasswordButton
        //
        changeVaultPasswordButton.AutoSize = true;
        changeVaultPasswordButton.Margin = new Padding(0, 0, 8, 0);
        changeVaultPasswordButton.Name = "changeVaultPasswordButton";
        changeVaultPasswordButton.Size = new Size(150, 31);
        changeVaultPasswordButton.TabIndex = 0;
        changeVaultPasswordButton.Text = "Change Vault Password...";
        changeVaultPasswordButton.UseVisualStyleBackColor = true;
        changeVaultPasswordButton.Click += ChangeVaultPasswordButton_Click;
        //
        // changeKeyPasswordButton
        //
        changeKeyPasswordButton.AutoSize = true;
        changeKeyPasswordButton.Margin = new Padding(0, 0, 8, 0);
        changeKeyPasswordButton.Name = "changeKeyPasswordButton";
        changeKeyPasswordButton.Size = new Size(150, 31);
        changeKeyPasswordButton.TabIndex = 1;
        changeKeyPasswordButton.Text = "Change Key Password...";
        changeKeyPasswordButton.UseVisualStyleBackColor = true;
        changeKeyPasswordButton.Click += ChangeKeyPasswordButton_Click;
        //
        // verifyButton
        //
        verifyButton.AutoSize = true;
        verifyButton.Margin = new Padding(0, 0, 8, 0);
        verifyButton.Name = "verifyButton";
        verifyButton.Size = new Size(120, 31);
        verifyButton.TabIndex = 2;
        verifyButton.Text = "Verify Integrity";
        verifyButton.UseVisualStyleBackColor = true;
        verifyButton.Click += VerifyButton_Click;
        //
        // repairButton
        //
        repairButton.AutoSize = true;
        repairButton.Margin = new Padding(0);
        repairButton.Name = "repairButton";
        repairButton.Size = new Size(90, 31);
        repairButton.TabIndex = 3;
        repairButton.Text = "Repair...";
        repairButton.UseVisualStyleBackColor = true;
        repairButton.Click += RepairButton_Click;
        //
        // buttonFlowLayoutPanel
        //
        buttonFlowLayoutPanel.AutoSize = true;
        buttonFlowLayoutPanel.Controls.Add(okButton);
        buttonFlowLayoutPanel.Controls.Add(cancelButton);
        buttonFlowLayoutPanel.Dock = DockStyle.Fill;
        buttonFlowLayoutPanel.FlowDirection = FlowDirection.RightToLeft;
        buttonFlowLayoutPanel.Margin = new Padding(0);
        buttonFlowLayoutPanel.Name = "buttonFlowLayoutPanel";
        buttonFlowLayoutPanel.TabIndex = 4;
        //
        // okButton
        //
        okButton.AutoSize = true;
        okButton.Margin = new Padding(0, 0, 8, 0);
        okButton.Name = "okButton";
        okButton.Size = new Size(120, 31);
        okButton.TabIndex = 0;
        okButton.Text = "Save";
        okButton.UseVisualStyleBackColor = true;
        okButton.Click += OkButton_Click;
        //
        // cancelButton
        //
        cancelButton.AutoSize = true;
        cancelButton.DialogResult = DialogResult.Cancel;
        cancelButton.Margin = new Padding(0);
        cancelButton.Name = "cancelButton";
        cancelButton.Size = new Size(90, 31);
        cancelButton.TabIndex = 1;
        cancelButton.Text = "Close";
        cancelButton.UseVisualStyleBackColor = true;
        //
        // VaultSettingsDialog
        //
        AutoScaleDimensions = new SizeF(7F, 15F);
        AutoScaleMode = AutoScaleMode.Font;
        CancelButton = cancelButton;
        ClientSize = new Size(560, 536);
        Controls.Add(rootTableLayoutPanel);
        DoubleBuffered = true;
        MinimizeBox = false;
        MinimumSize = new Size(576, 575);
        Name = "VaultSettingsDialog";
        Padding = new Padding(16);
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        Text = "Vault Settings";
        rootTableLayoutPanel.ResumeLayout(false);
        rootTableLayoutPanel.PerformLayout();
        generalGroupBox.ResumeLayout(false);
        generalGroupBox.PerformLayout();
        generalTableLayoutPanel.ResumeLayout(false);
        generalTableLayoutPanel.PerformLayout();
        infoGroupBox.ResumeLayout(false);
        maintenanceGroupBox.ResumeLayout(false);
        maintenanceGroupBox.PerformLayout();
        maintenanceFlowLayoutPanel.ResumeLayout(false);
        maintenanceFlowLayoutPanel.PerformLayout();
        buttonFlowLayoutPanel.ResumeLayout(false);
        buttonFlowLayoutPanel.PerformLayout();
        ResumeLayout(false);
        PerformLayout();
    }
}
