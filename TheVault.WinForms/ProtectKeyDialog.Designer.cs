namespace TheVault.WinForms;

partial class ProtectKeyDialog
{
    private IContainer components = null!;
    private TableLayoutPanel rootTableLayoutPanel = null!;
    private Label descriptionLabel = null!;
    private TableLayoutPanel formTableLayoutPanel = null!;
    private Label sourceLabel = null!;
    private TableLayoutPanel sourceTableLayoutPanel = null!;
    private TextBox sourcePathTextBox = null!;
    private Button browseSourceButton = null!;
    private Label outputLabel = null!;
    private TableLayoutPanel outputTableLayoutPanel = null!;
    private TextBox outputPathTextBox = null!;
    private Button browseOutputButton = null!;
    private Label passwordLabel = null!;
    private TextBox passwordTextBox = null!;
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
        ComponentResourceManager resources = new ComponentResourceManager(typeof(ProtectKeyDialog));
        rootTableLayoutPanel = new TableLayoutPanel();
        descriptionLabel = new Label();
        formTableLayoutPanel = new TableLayoutPanel();
        sourceLabel = new Label();
        sourceTableLayoutPanel = new TableLayoutPanel();
        sourcePathTextBox = new TextBox();
        browseSourceButton = new Button();
        outputLabel = new Label();
        outputTableLayoutPanel = new TableLayoutPanel();
        outputPathTextBox = new TextBox();
        browseOutputButton = new Button();
        passwordLabel = new Label();
        passwordTextBox = new TextBox();
        buttonFlowLayoutPanel = new FlowLayoutPanel();
        okButton = new Button();
        cancelButton = new Button();
        rootTableLayoutPanel.SuspendLayout();
        formTableLayoutPanel.SuspendLayout();
        sourceTableLayoutPanel.SuspendLayout();
        outputTableLayoutPanel.SuspendLayout();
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
        rootTableLayoutPanel.Location = new Point(16, 16);
        rootTableLayoutPanel.Margin = new Padding(0);
        rootTableLayoutPanel.Name = "rootTableLayoutPanel";
        rootTableLayoutPanel.RowCount = 3;
        rootTableLayoutPanel.RowStyles.Add(new RowStyle());
        rootTableLayoutPanel.RowStyles.Add(new RowStyle());
        rootTableLayoutPanel.RowStyles.Add(new RowStyle());
        rootTableLayoutPanel.Size = new Size(592, 224);
        rootTableLayoutPanel.TabIndex = 0;
        // 
        // descriptionLabel
        // 
        descriptionLabel.AutoSize = true;
        descriptionLabel.Dock = DockStyle.Fill;
        descriptionLabel.Location = new Point(0, 0);
        descriptionLabel.Margin = new Padding(0, 0, 0, 12);
        descriptionLabel.Name = "descriptionLabel";
        descriptionLabel.Size = new Size(592, 15);
        descriptionLabel.TabIndex = 0;
        descriptionLabel.Text = "Wrap an existing private key into a protected TheVault key container.";
        // 
        // formTableLayoutPanel
        // 
        formTableLayoutPanel.ColumnCount = 2;
        formTableLayoutPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 120F));
        formTableLayoutPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        formTableLayoutPanel.Controls.Add(sourceLabel, 0, 0);
        formTableLayoutPanel.Controls.Add(sourceTableLayoutPanel, 1, 0);
        formTableLayoutPanel.Controls.Add(outputLabel, 0, 1);
        formTableLayoutPanel.Controls.Add(outputTableLayoutPanel, 1, 1);
        formTableLayoutPanel.Controls.Add(passwordLabel, 0, 2);
        formTableLayoutPanel.Controls.Add(passwordTextBox, 1, 2);
        formTableLayoutPanel.AutoSize = true;
        formTableLayoutPanel.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        formTableLayoutPanel.Dock = DockStyle.Fill;
        formTableLayoutPanel.Location = new Point(0, 27);
        formTableLayoutPanel.Margin = new Padding(0, 0, 0, 16);
        formTableLayoutPanel.Name = "formTableLayoutPanel";
        formTableLayoutPanel.RowCount = 3;
        formTableLayoutPanel.RowStyles.Add(new RowStyle());
        formTableLayoutPanel.RowStyles.Add(new RowStyle());
        formTableLayoutPanel.RowStyles.Add(new RowStyle());
        formTableLayoutPanel.Size = new Size(592, 150);
        formTableLayoutPanel.TabIndex = 1;
        // 
        // sourceLabel
        // 
        sourceLabel.Anchor = AnchorStyles.Left;
        sourceLabel.AutoSize = true;
        sourceLabel.Location = new Point(0, 12);
        sourceLabel.Margin = new Padding(0, 0, 12, 0);
        sourceLabel.Name = "sourceLabel";
        sourceLabel.Size = new Size(64, 15);
        sourceLabel.TabIndex = 0;
        sourceLabel.Text = "Source key";
        // 
        // sourceTableLayoutPanel
        // 
        sourceTableLayoutPanel.ColumnCount = 2;
        sourceTableLayoutPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        sourceTableLayoutPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 110F));
        sourceTableLayoutPanel.Controls.Add(sourcePathTextBox, 0, 0);
        sourceTableLayoutPanel.Controls.Add(browseSourceButton, 1, 0);
        sourceTableLayoutPanel.AutoSize = true;
        sourceTableLayoutPanel.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        sourceTableLayoutPanel.Dock = DockStyle.Fill;
        sourceTableLayoutPanel.Location = new Point(120, 0);
        sourceTableLayoutPanel.Margin = new Padding(0, 0, 0, 8);
        sourceTableLayoutPanel.Name = "sourceTableLayoutPanel";
        sourceTableLayoutPanel.RowCount = 1;
        sourceTableLayoutPanel.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
        sourceTableLayoutPanel.Size = new Size(472, 31);
        sourceTableLayoutPanel.TabIndex = 1;
        // 
        // sourcePathTextBox
        // 
        sourcePathTextBox.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        sourcePathTextBox.Location = new Point(0, 0);
        sourcePathTextBox.Margin = new Padding(0, 0, 8, 0);
        sourcePathTextBox.Name = "sourcePathTextBox";
        sourcePathTextBox.Size = new Size(354, 23);
        sourcePathTextBox.TabIndex = 0;
        // 
        // browseSourceButton
        // 
        browseSourceButton.Location = new Point(362, 0);
        browseSourceButton.Margin = new Padding(0);
        browseSourceButton.Name = "browseSourceButton";
        browseSourceButton.Size = new Size(110, 31);
        browseSourceButton.TabIndex = 1;
        browseSourceButton.Text = "Browse...";
        browseSourceButton.UseVisualStyleBackColor = true;
        browseSourceButton.Click += BrowseSourceButton_Click;
        // 
        // outputLabel
        // 
        outputLabel.Anchor = AnchorStyles.Left;
        outputLabel.AutoSize = true;
        outputLabel.Location = new Point(0, 51);
        outputLabel.Margin = new Padding(0, 0, 12, 0);
        outputLabel.Name = "outputLabel";
        outputLabel.Size = new Size(72, 15);
        outputLabel.TabIndex = 2;
        outputLabel.Text = "Output path";
        // 
        // outputTableLayoutPanel
        // 
        outputTableLayoutPanel.ColumnCount = 2;
        outputTableLayoutPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        outputTableLayoutPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 110F));
        outputTableLayoutPanel.Controls.Add(outputPathTextBox, 0, 0);
        outputTableLayoutPanel.Controls.Add(browseOutputButton, 1, 0);
        outputTableLayoutPanel.AutoSize = true;
        outputTableLayoutPanel.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        outputTableLayoutPanel.Dock = DockStyle.Fill;
        outputTableLayoutPanel.Location = new Point(120, 39);
        outputTableLayoutPanel.Margin = new Padding(0, 0, 0, 8);
        outputTableLayoutPanel.Name = "outputTableLayoutPanel";
        outputTableLayoutPanel.RowCount = 1;
        outputTableLayoutPanel.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
        outputTableLayoutPanel.Size = new Size(472, 31);
        outputTableLayoutPanel.TabIndex = 3;
        // 
        // outputPathTextBox
        // 
        outputPathTextBox.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        outputPathTextBox.Location = new Point(0, 0);
        outputPathTextBox.Margin = new Padding(0, 0, 8, 0);
        outputPathTextBox.Name = "outputPathTextBox";
        outputPathTextBox.Size = new Size(354, 23);
        outputPathTextBox.TabIndex = 0;
        // 
        // browseOutputButton
        // 
        browseOutputButton.Location = new Point(362, 0);
        browseOutputButton.Margin = new Padding(0);
        browseOutputButton.Name = "browseOutputButton";
        browseOutputButton.Size = new Size(110, 31);
        browseOutputButton.TabIndex = 1;
        browseOutputButton.Text = "Browse...";
        browseOutputButton.UseVisualStyleBackColor = true;
        browseOutputButton.Click += BrowseOutputButton_Click;
        // 
        // passwordLabel
        // 
        passwordLabel.Anchor = AnchorStyles.Left;
        passwordLabel.AutoSize = true;
        passwordLabel.Location = new Point(0, 106);
        passwordLabel.Margin = new Padding(0, 0, 12, 0);
        passwordLabel.Name = "passwordLabel";
        passwordLabel.Size = new Size(57, 15);
        passwordLabel.TabIndex = 4;
        passwordLabel.Text = "Password";
        // 
        // passwordTextBox
        // 
        passwordTextBox.Dock = DockStyle.Fill;
        passwordTextBox.Location = new Point(120, 78);
        passwordTextBox.Margin = new Padding(0);
        passwordTextBox.Name = "passwordTextBox";
        passwordTextBox.Size = new Size(472, 23);
        passwordTextBox.TabIndex = 5;
        passwordTextBox.UseSystemPasswordChar = true;
        // 
        // buttonFlowLayoutPanel
        // 
        buttonFlowLayoutPanel.AutoSize = true;
        buttonFlowLayoutPanel.Controls.Add(okButton);
        buttonFlowLayoutPanel.Controls.Add(cancelButton);
        buttonFlowLayoutPanel.Dock = DockStyle.Fill;
        buttonFlowLayoutPanel.FlowDirection = FlowDirection.RightToLeft;
        buttonFlowLayoutPanel.Location = new Point(0, 193);
        buttonFlowLayoutPanel.Margin = new Padding(0);
        buttonFlowLayoutPanel.Name = "buttonFlowLayoutPanel";
        buttonFlowLayoutPanel.Size = new Size(592, 31);
        buttonFlowLayoutPanel.TabIndex = 2;
        // 
        // okButton
        // 
        okButton.Location = new Point(499, 0);
        okButton.Margin = new Padding(0, 0, 8, 0);
        okButton.Name = "okButton";
        okButton.Size = new Size(85, 31);
        okButton.TabIndex = 0;
        okButton.Text = "Protect";
        okButton.UseVisualStyleBackColor = true;
        okButton.Click += OkButton_Click;
        // 
        // cancelButton
        // 
        cancelButton.DialogResult = DialogResult.Cancel;
        cancelButton.Location = new Point(414, 0);
        cancelButton.Margin = new Padding(0);
        cancelButton.Name = "cancelButton";
        cancelButton.Size = new Size(85, 31);
        cancelButton.TabIndex = 1;
        cancelButton.Text = "Cancel";
        cancelButton.UseVisualStyleBackColor = true;
        // 
        // ProtectKeyDialog
        // 
        AutoScaleDimensions = new SizeF(7F, 15F);
        AutoScaleMode = AutoScaleMode.Font;
        CancelButton = cancelButton;
        ClientSize = new Size(624, 256);
        Controls.Add(rootTableLayoutPanel);
        DoubleBuffered = true;
        Icon = (Icon)resources.GetObject("$this.Icon");
        MaximizeBox = false;
        MinimizeBox = false;
        MinimumSize = new Size(640, 295);
        Name = "ProtectKeyDialog";
        Padding = new Padding(16);
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        Text = "Protect Existing Key";
        rootTableLayoutPanel.ResumeLayout(false);
        rootTableLayoutPanel.PerformLayout();
        formTableLayoutPanel.ResumeLayout(false);
        formTableLayoutPanel.PerformLayout();
        sourceTableLayoutPanel.ResumeLayout(false);
        sourceTableLayoutPanel.PerformLayout();
        outputTableLayoutPanel.ResumeLayout(false);
        outputTableLayoutPanel.PerformLayout();
        buttonFlowLayoutPanel.ResumeLayout(false);
        ResumeLayout(false);
    }
}
