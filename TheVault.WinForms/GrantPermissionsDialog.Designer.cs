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
        rootTableLayoutPanel.Location = new Point(30, 34);
        rootTableLayoutPanel.Margin = new Padding(0);
        rootTableLayoutPanel.Name = "rootTableLayoutPanel";
        rootTableLayoutPanel.RowCount = 4;
        rootTableLayoutPanel.RowStyles.Add(new RowStyle());
        rootTableLayoutPanel.RowStyles.Add(new RowStyle());
        rootTableLayoutPanel.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
        rootTableLayoutPanel.RowStyles.Add(new RowStyle());
        rootTableLayoutPanel.Size = new Size(1201, 1005);
        rootTableLayoutPanel.TabIndex = 0;
        // 
        // descriptionLabel
        // 
        descriptionLabel.AutoSize = true;
        descriptionLabel.Dock = DockStyle.Fill;
        descriptionLabel.Location = new Point(0, 0);
        descriptionLabel.Margin = new Padding(0, 0, 0, 26);
        descriptionLabel.Name = "descriptionLabel";
        descriptionLabel.Size = new Size(1201, 32);
        descriptionLabel.TabIndex = 0;
        descriptionLabel.Text = "Grant access to another public key. The selected permissions will be applied to the chosen vault path.";
        // 
        // formTableLayoutPanel
        // 
        formTableLayoutPanel.ColumnCount = 2;
        formTableLayoutPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 240F));
        formTableLayoutPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        formTableLayoutPanel.Controls.Add(targetPathLabel, 0, 0);
        formTableLayoutPanel.Controls.Add(targetPathTextBox, 1, 0);
        formTableLayoutPanel.Controls.Add(publicKeyLabel, 0, 1);
        formTableLayoutPanel.Controls.Add(publicKeyTableLayoutPanel, 1, 1);
        formTableLayoutPanel.Controls.Add(displayNameLabel, 0, 2);
        formTableLayoutPanel.Controls.Add(displayNameTextBox, 1, 2);
        formTableLayoutPanel.AutoSize = true;
        formTableLayoutPanel.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        formTableLayoutPanel.Dock = DockStyle.Fill;
        formTableLayoutPanel.Location = new Point(0, 58);
        formTableLayoutPanel.Margin = new Padding(0, 0, 0, 34);
        formTableLayoutPanel.Name = "formTableLayoutPanel";
        formTableLayoutPanel.RowCount = 3;
        formTableLayoutPanel.RowStyles.Add(new RowStyle());
        formTableLayoutPanel.RowStyles.Add(new RowStyle());
        formTableLayoutPanel.RowStyles.Add(new RowStyle());
        formTableLayoutPanel.Size = new Size(1201, 198);
        formTableLayoutPanel.TabIndex = 1;
        // 
        // targetPathLabel
        // 
        targetPathLabel.Anchor = AnchorStyles.Left;
        targetPathLabel.AutoSize = true;
        targetPathLabel.Location = new Point(0, 12);
        targetPathLabel.Margin = new Padding(0, 0, 22, 0);
        targetPathLabel.Name = "targetPathLabel";
        targetPathLabel.Size = new Size(134, 32);
        targetPathLabel.TabIndex = 0;
        targetPathLabel.Text = "Target path";
        // 
        // targetPathTextBox
        // 
        targetPathTextBox.Dock = DockStyle.Fill;
        targetPathTextBox.Location = new Point(240, 0);
        targetPathTextBox.Margin = new Padding(0, 0, 0, 17);
        targetPathTextBox.Name = "targetPathTextBox";
        targetPathTextBox.ReadOnly = true;
        targetPathTextBox.Size = new Size(961, 39);
        targetPathTextBox.TabIndex = 1;
        // 
        // publicKeyLabel
        // 
        publicKeyLabel.Anchor = AnchorStyles.Left;
        publicKeyLabel.AutoSize = true;
        publicKeyLabel.Location = new Point(0, 108);
        publicKeyLabel.Margin = new Padding(0, 0, 22, 0);
        publicKeyLabel.Name = "publicKeyLabel";
        publicKeyLabel.Size = new Size(122, 32);
        publicKeyLabel.TabIndex = 2;
        publicKeyLabel.Text = "Public key";
        // 
        // publicKeyTableLayoutPanel
        // 
        publicKeyTableLayoutPanel.ColumnCount = 2;
        publicKeyTableLayoutPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        publicKeyTableLayoutPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 204F));
        publicKeyTableLayoutPanel.Controls.Add(publicKeyTextBox, 0, 0);
        publicKeyTableLayoutPanel.Controls.Add(browsePublicKeyButton, 1, 0);
        publicKeyTableLayoutPanel.AutoSize = true;
        publicKeyTableLayoutPanel.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        publicKeyTableLayoutPanel.Dock = DockStyle.Fill;
        publicKeyTableLayoutPanel.Location = new Point(240, 56);
        publicKeyTableLayoutPanel.Margin = new Padding(0, 0, 0, 17);
        publicKeyTableLayoutPanel.Name = "publicKeyTableLayoutPanel";
        publicKeyTableLayoutPanel.RowCount = 1;
        publicKeyTableLayoutPanel.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
        publicKeyTableLayoutPanel.Size = new Size(961, 119);
        publicKeyTableLayoutPanel.TabIndex = 3;
        // 
        // publicKeyTextBox
        // 
        publicKeyTextBox.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        publicKeyTextBox.Location = new Point(0, 0);
        publicKeyTextBox.Margin = new Padding(0, 0, 15, 0);
        publicKeyTextBox.Name = "publicKeyTextBox";
        publicKeyTextBox.Size = new Size(742, 39);
        publicKeyTextBox.TabIndex = 0;
        // 
        // browsePublicKeyButton
        // 
        browsePublicKeyButton.Location = new Point(757, 0);
        browsePublicKeyButton.Margin = new Padding(0);
        browsePublicKeyButton.Name = "browsePublicKeyButton";
        browsePublicKeyButton.Size = new Size(204, 66);
        browsePublicKeyButton.TabIndex = 1;
        browsePublicKeyButton.Text = "Browse...";
        browsePublicKeyButton.UseVisualStyleBackColor = true;
        browsePublicKeyButton.Click += BrowsePublicKeyButton_Click;
        // 
        // displayNameLabel
        // 
        displayNameLabel.Anchor = AnchorStyles.Left;
        displayNameLabel.AutoSize = true;
        displayNameLabel.Location = new Point(0, 192);
        displayNameLabel.Margin = new Padding(0, 0, 22, 0);
        displayNameLabel.Name = "displayNameLabel";
        displayNameLabel.Size = new Size(165, 64);
        displayNameLabel.TabIndex = 4;
        displayNameLabel.Text = "Display name (opt.)";
        // 
        // displayNameTextBox
        // 
        displayNameTextBox.Dock = DockStyle.Fill;
        displayNameTextBox.Location = new Point(240, 192);
        displayNameTextBox.Margin = new Padding(0);
        displayNameTextBox.Name = "displayNameTextBox";
        displayNameTextBox.Size = new Size(961, 39);
        displayNameTextBox.TabIndex = 5;
        // 
        // rightsGroupBox
        // 
        rightsGroupBox.Controls.Add(rightsCheckedListBox);
        rightsGroupBox.Dock = DockStyle.Fill;
        rightsGroupBox.Location = new Point(0, 290);
        rightsGroupBox.Margin = new Padding(0, 0, 0, 34);
        rightsGroupBox.Name = "rightsGroupBox";
        rightsGroupBox.Padding = new Padding(22, 26, 22, 26);
        rightsGroupBox.Size = new Size(1201, 615);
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
        rightsCheckedListBox.Location = new Point(22, 58);
        rightsCheckedListBox.Margin = new Padding(6, 6, 6, 6);
        rightsCheckedListBox.Name = "rightsCheckedListBox";
        rightsCheckedListBox.Size = new Size(1157, 531);
        rightsCheckedListBox.TabIndex = 0;
        // 
        // buttonFlowLayoutPanel
        // 
        buttonFlowLayoutPanel.AutoSize = true;
        buttonFlowLayoutPanel.Controls.Add(okButton);
        buttonFlowLayoutPanel.Controls.Add(cancelButton);
        buttonFlowLayoutPanel.Dock = DockStyle.Fill;
        buttonFlowLayoutPanel.FlowDirection = FlowDirection.RightToLeft;
        buttonFlowLayoutPanel.Location = new Point(0, 939);
        buttonFlowLayoutPanel.Margin = new Padding(0);
        buttonFlowLayoutPanel.Name = "buttonFlowLayoutPanel";
        buttonFlowLayoutPanel.Size = new Size(1201, 66);
        buttonFlowLayoutPanel.TabIndex = 3;
        // 
        // okButton
        // 
        okButton.Location = new Point(1028, 0);
        okButton.Margin = new Padding(0, 0, 15, 0);
        okButton.Name = "okButton";
        okButton.Size = new Size(158, 66);
        okButton.TabIndex = 0;
        okButton.Text = "Grant";
        okButton.UseVisualStyleBackColor = true;
        okButton.Click += OkButton_Click;
        // 
        // cancelButton
        // 
        cancelButton.DialogResult = DialogResult.Cancel;
        cancelButton.Location = new Point(870, 0);
        cancelButton.Margin = new Padding(0);
        cancelButton.Name = "cancelButton";
        cancelButton.Size = new Size(158, 66);
        cancelButton.TabIndex = 1;
        cancelButton.Text = "Cancel";
        cancelButton.UseVisualStyleBackColor = true;
        // 
        // GrantPermissionsDialog
        // 
        AcceptButton = okButton;
        AutoScaleDimensions = new SizeF(13F, 32F);
        AutoScaleMode = AutoScaleMode.Font;
        CancelButton = cancelButton;
        ClientSize = new Size(1261, 1073);
        Controls.Add(rootTableLayoutPanel);
        DoubleBuffered = true;
        Icon = (Icon)resources.GetObject("$this.Icon");
        Margin = new Padding(6, 6, 6, 6);
        MaximizeBox = false;
        MinimizeBox = false;
        MinimumSize = new Size(1166, 1046);
        Name = "GrantPermissionsDialog";
        Padding = new Padding(30, 34, 30, 34);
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
