namespace TheVault.WinForms;

partial class GrantPermissionsDialog
{
    private IContainer components = null!;
    private TableLayoutPanel rootTableLayoutPanel = null!;
    private Label descriptionLabel = null!;
    private TableLayoutPanel formTableLayoutPanel = null!;
    private Label targetPathLabel = null!;
    private TextBox targetPathTextBox = null!;
    private Label publicKeyLabel = null!;
    private TableLayoutPanel publicKeyTableLayoutPanel = null!;
    private TextBox publicKeyTextBox = null!;
    private Button browsePublicKeyButton = null!;
    private Label displayNameLabel = null!;
    private TextBox displayNameTextBox = null!;
    private GroupBox rightsGroupBox = null!;
    private CheckedListBox rightsCheckedListBox = null!;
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
        ComponentResourceManager resources = new ComponentResourceManager(typeof(GrantPermissionsDialog));
        rootTableLayoutPanel = new TableLayoutPanel();
        descriptionLabel = new Label();
        formTableLayoutPanel = new TableLayoutPanel();
        targetPathLabel = new Label();
        targetPathTextBox = new TextBox();
        publicKeyLabel = new Label();
        publicKeyTableLayoutPanel = new TableLayoutPanel();
        publicKeyTextBox = new TextBox();
        browsePublicKeyButton = new Button();
        displayNameLabel = new Label();
        displayNameTextBox = new TextBox();
        rightsGroupBox = new GroupBox();
        rightsCheckedListBox = new CheckedListBox();
        buttonFlowLayoutPanel = new FlowLayoutPanel();
        okButton = new Button();
        cancelButton = new Button();
        rootTableLayoutPanel.SuspendLayout();
        formTableLayoutPanel.SuspendLayout();
        publicKeyTableLayoutPanel.SuspendLayout();
        rightsGroupBox.SuspendLayout();
        buttonFlowLayoutPanel.SuspendLayout();
        SuspendLayout();
        // 
        // rootTableLayoutPanel
        // 
        rootTableLayoutPanel.ColumnCount = 1;
        rootTableLayoutPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        rootTableLayoutPanel.Controls.Add(descriptionLabel, 0, 0);
        rootTableLayoutPanel.Controls.Add(formTableLayoutPanel, 0, 1);
        rootTableLayoutPanel.Controls.Add(rightsGroupBox, 0, 2);
        rootTableLayoutPanel.Controls.Add(buttonFlowLayoutPanel, 0, 3);
        rootTableLayoutPanel.Dock = DockStyle.Fill;
        rootTableLayoutPanel.Location = new Point(16, 16);
        rootTableLayoutPanel.Margin = new Padding(0);
        rootTableLayoutPanel.Name = "rootTableLayoutPanel";
        rootTableLayoutPanel.RowCount = 4;
        rootTableLayoutPanel.RowStyles.Add(new RowStyle());
        rootTableLayoutPanel.RowStyles.Add(new RowStyle());
        rootTableLayoutPanel.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
        rootTableLayoutPanel.RowStyles.Add(new RowStyle());
        rootTableLayoutPanel.Size = new Size(647, 471);
        rootTableLayoutPanel.TabIndex = 0;
        // 
        // descriptionLabel
        // 
        descriptionLabel.AutoSize = true;
        descriptionLabel.Dock = DockStyle.Fill;
        descriptionLabel.Location = new Point(0, 0);
        descriptionLabel.Margin = new Padding(0, 0, 0, 12);
        descriptionLabel.Name = "descriptionLabel";
        descriptionLabel.Size = new Size(647, 15);
        descriptionLabel.TabIndex = 0;
        descriptionLabel.Text = "Grant access to another public key. The selected permissions will be applied to the chosen vault path.";
        // 
        // formTableLayoutPanel
        // 
        formTableLayoutPanel.ColumnCount = 2;
        formTableLayoutPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 129F));
        formTableLayoutPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        formTableLayoutPanel.Controls.Add(targetPathLabel, 0, 0);
        formTableLayoutPanel.Controls.Add(targetPathTextBox, 1, 0);
        formTableLayoutPanel.Controls.Add(publicKeyLabel, 0, 1);
        formTableLayoutPanel.Controls.Add(publicKeyTableLayoutPanel, 1, 1);
        formTableLayoutPanel.Controls.Add(displayNameLabel, 0, 2);
        formTableLayoutPanel.Controls.Add(displayNameTextBox, 1, 2);
        formTableLayoutPanel.Dock = DockStyle.Fill;
        formTableLayoutPanel.Location = new Point(0, 27);
        formTableLayoutPanel.Margin = new Padding(0, 0, 0, 16);
        formTableLayoutPanel.Name = "formTableLayoutPanel";
        formTableLayoutPanel.RowCount = 3;
        formTableLayoutPanel.RowStyles.Add(new RowStyle());
        formTableLayoutPanel.RowStyles.Add(new RowStyle());
        formTableLayoutPanel.RowStyles.Add(new RowStyle());
        formTableLayoutPanel.Size = new Size(647, 93);
        formTableLayoutPanel.TabIndex = 1;
        // 
        // targetPathLabel
        // 
        targetPathLabel.Anchor = AnchorStyles.Left;
        targetPathLabel.AutoSize = true;
        targetPathLabel.Location = new Point(0, 8);
        targetPathLabel.Margin = new Padding(0, 0, 12, 0);
        targetPathLabel.Name = "targetPathLabel";
        targetPathLabel.Size = new Size(66, 15);
        targetPathLabel.TabIndex = 0;
        targetPathLabel.Text = "Target path";
        // 
        // targetPathTextBox
        // 
        targetPathTextBox.Dock = DockStyle.Fill;
        targetPathTextBox.Location = new Point(129, 0);
        targetPathTextBox.Margin = new Padding(0, 0, 0, 8);
        targetPathTextBox.Name = "targetPathTextBox";
        targetPathTextBox.ReadOnly = true;
        targetPathTextBox.Size = new Size(518, 23);
        targetPathTextBox.TabIndex = 1;
        // 
        // publicKeyLabel
        // 
        publicKeyLabel.Anchor = AnchorStyles.Left;
        publicKeyLabel.AutoSize = true;
        publicKeyLabel.Location = new Point(0, 43);
        publicKeyLabel.Margin = new Padding(0, 0, 12, 0);
        publicKeyLabel.Name = "publicKeyLabel";
        publicKeyLabel.Size = new Size(61, 15);
        publicKeyLabel.TabIndex = 2;
        publicKeyLabel.Text = "Public key";
        // 
        // publicKeyTableLayoutPanel
        // 
        publicKeyTableLayoutPanel.ColumnCount = 2;
        publicKeyTableLayoutPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        publicKeyTableLayoutPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 110F));
        publicKeyTableLayoutPanel.Controls.Add(publicKeyTextBox, 0, 0);
        publicKeyTableLayoutPanel.Controls.Add(browsePublicKeyButton, 1, 0);
        publicKeyTableLayoutPanel.Dock = DockStyle.Fill;
        publicKeyTableLayoutPanel.Location = new Point(129, 31);
        publicKeyTableLayoutPanel.Margin = new Padding(0, 0, 0, 8);
        publicKeyTableLayoutPanel.Name = "publicKeyTableLayoutPanel";
        publicKeyTableLayoutPanel.RowCount = 1;
        publicKeyTableLayoutPanel.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
        publicKeyTableLayoutPanel.Size = new Size(518, 31);
        publicKeyTableLayoutPanel.TabIndex = 3;
        // 
        // publicKeyTextBox
        // 
        publicKeyTextBox.Dock = DockStyle.Fill;
        publicKeyTextBox.Location = new Point(0, 0);
        publicKeyTextBox.Margin = new Padding(0, 0, 8, 0);
        publicKeyTextBox.Name = "publicKeyTextBox";
        publicKeyTextBox.Size = new Size(400, 23);
        publicKeyTextBox.TabIndex = 0;
        // 
        // browsePublicKeyButton
        // 
        browsePublicKeyButton.Location = new Point(408, 0);
        browsePublicKeyButton.Margin = new Padding(0);
        browsePublicKeyButton.Name = "browsePublicKeyButton";
        browsePublicKeyButton.Size = new Size(110, 31);
        browsePublicKeyButton.TabIndex = 1;
        browsePublicKeyButton.Text = "Browse...";
        browsePublicKeyButton.UseVisualStyleBackColor = true;
        browsePublicKeyButton.Click += BrowsePublicKeyButton_Click;
        // 
        // displayNameLabel
        // 
        displayNameLabel.Anchor = AnchorStyles.Left;
        displayNameLabel.AutoSize = true;
        displayNameLabel.Location = new Point(0, 74);
        displayNameLabel.Margin = new Padding(0, 0, 12, 0);
        displayNameLabel.Name = "displayNameLabel";
        displayNameLabel.Size = new Size(110, 15);
        displayNameLabel.TabIndex = 4;
        displayNameLabel.Text = "Display name (opt.)";
        // 
        // displayNameTextBox
        // 
        displayNameTextBox.Dock = DockStyle.Fill;
        displayNameTextBox.Location = new Point(129, 70);
        displayNameTextBox.Margin = new Padding(0);
        displayNameTextBox.Name = "displayNameTextBox";
        displayNameTextBox.Size = new Size(518, 23);
        displayNameTextBox.TabIndex = 5;
        // 
        // rightsGroupBox
        // 
        rightsGroupBox.Controls.Add(rightsCheckedListBox);
        rightsGroupBox.Dock = DockStyle.Fill;
        rightsGroupBox.Location = new Point(0, 136);
        rightsGroupBox.Margin = new Padding(0, 0, 0, 16);
        rightsGroupBox.Name = "rightsGroupBox";
        rightsGroupBox.Padding = new Padding(12);
        rightsGroupBox.Size = new Size(647, 288);
        rightsGroupBox.TabIndex = 2;
        rightsGroupBox.TabStop = false;
        rightsGroupBox.Text = "Permissions";
        // 
        // rightsCheckedListBox
        // 
        rightsCheckedListBox.CheckOnClick = true;
        rightsCheckedListBox.Dock = DockStyle.Fill;
        rightsCheckedListBox.FormattingEnabled = true;
        rightsCheckedListBox.IntegralHeight = false;
        rightsCheckedListBox.Location = new Point(12, 28);
        rightsCheckedListBox.Name = "rightsCheckedListBox";
        rightsCheckedListBox.Size = new Size(623, 248);
        rightsCheckedListBox.TabIndex = 0;
        // 
        // buttonFlowLayoutPanel
        // 
        buttonFlowLayoutPanel.AutoSize = true;
        buttonFlowLayoutPanel.Controls.Add(okButton);
        buttonFlowLayoutPanel.Controls.Add(cancelButton);
        buttonFlowLayoutPanel.Dock = DockStyle.Fill;
        buttonFlowLayoutPanel.FlowDirection = FlowDirection.RightToLeft;
        buttonFlowLayoutPanel.Location = new Point(0, 440);
        buttonFlowLayoutPanel.Margin = new Padding(0);
        buttonFlowLayoutPanel.Name = "buttonFlowLayoutPanel";
        buttonFlowLayoutPanel.Size = new Size(647, 31);
        buttonFlowLayoutPanel.TabIndex = 3;
        // 
        // okButton
        // 
        okButton.Location = new Point(554, 0);
        okButton.Margin = new Padding(0, 0, 8, 0);
        okButton.Name = "okButton";
        okButton.Size = new Size(85, 31);
        okButton.TabIndex = 0;
        okButton.Text = "Grant";
        okButton.UseVisualStyleBackColor = true;
        okButton.Click += OkButton_Click;
        // 
        // cancelButton
        // 
        cancelButton.DialogResult = DialogResult.Cancel;
        cancelButton.Location = new Point(469, 0);
        cancelButton.Margin = new Padding(0);
        cancelButton.Name = "cancelButton";
        cancelButton.Size = new Size(85, 31);
        cancelButton.TabIndex = 1;
        cancelButton.Text = "Cancel";
        cancelButton.UseVisualStyleBackColor = true;
        // 
        // GrantPermissionsDialog
        // 
        AcceptButton = okButton;
        AutoScaleDimensions = new SizeF(7F, 15F);
        AutoScaleMode = AutoScaleMode.Font;
        CancelButton = cancelButton;
        ClientSize = new Size(679, 503);
        Controls.Add(rootTableLayoutPanel);
        DoubleBuffered = true;
        Icon = (Icon)resources.GetObject("$this.Icon");
        MaximizeBox = false;
        MinimizeBox = false;
        MinimumSize = new Size(640, 528);
        Name = "GrantPermissionsDialog";
        Padding = new Padding(16);
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        Text = "Grant Permissions";
        rootTableLayoutPanel.ResumeLayout(false);
        rootTableLayoutPanel.PerformLayout();
        formTableLayoutPanel.ResumeLayout(false);
        formTableLayoutPanel.PerformLayout();
        publicKeyTableLayoutPanel.ResumeLayout(false);
        publicKeyTableLayoutPanel.PerformLayout();
        rightsGroupBox.ResumeLayout(false);
        buttonFlowLayoutPanel.ResumeLayout(false);
        ResumeLayout(false);
    }
}
