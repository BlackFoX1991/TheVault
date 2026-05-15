namespace TheVault.WinForms;

partial class GenerateKeyDialog
{
    private IContainer components = null!;
    private TableLayoutPanel rootTableLayoutPanel = null!;
    private Label descriptionLabel = null!;
    private TableLayoutPanel formTableLayoutPanel = null!;
    private Label outputPathLabel = null!;
    private TableLayoutPanel outputPathTableLayoutPanel = null!;
    private TextBox outputPathTextBox = null!;
    private Button browseOutputButton = null!;
    private Label passwordLabel = null!;
    private TextBox passwordTextBox = null!;
    private Label bitsLabel = null!;
    private ComboBox bitsComboBox = null!;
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
        ComponentResourceManager resources = new ComponentResourceManager(typeof(GenerateKeyDialog));
        rootTableLayoutPanel = new TableLayoutPanel();
        descriptionLabel = new Label();
        formTableLayoutPanel = new TableLayoutPanel();
        outputPathLabel = new Label();
        outputPathTableLayoutPanel = new TableLayoutPanel();
        outputPathTextBox = new TextBox();
        browseOutputButton = new Button();
        passwordLabel = new Label();
        passwordTextBox = new TextBox();
        bitsLabel = new Label();
        bitsComboBox = new ComboBox();
        buttonFlowLayoutPanel = new FlowLayoutPanel();
        okButton = new Button();
        cancelButton = new Button();
        rootTableLayoutPanel.SuspendLayout();
        formTableLayoutPanel.SuspendLayout();
        outputPathTableLayoutPanel.SuspendLayout();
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
        rootTableLayoutPanel.Size = new Size(592, 185);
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
        descriptionLabel.Text = "Generate a new encrypted private key container.";
        // 
        // formTableLayoutPanel
        // 
        formTableLayoutPanel.ColumnCount = 2;
        formTableLayoutPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 120F));
        formTableLayoutPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        formTableLayoutPanel.Controls.Add(outputPathLabel, 0, 0);
        formTableLayoutPanel.Controls.Add(outputPathTableLayoutPanel, 1, 0);
        formTableLayoutPanel.Controls.Add(passwordLabel, 0, 1);
        formTableLayoutPanel.Controls.Add(passwordTextBox, 1, 1);
        formTableLayoutPanel.Controls.Add(bitsLabel, 0, 2);
        formTableLayoutPanel.Controls.Add(bitsComboBox, 1, 2);
        formTableLayoutPanel.Dock = DockStyle.Fill;
        formTableLayoutPanel.Location = new Point(0, 27);
        formTableLayoutPanel.Margin = new Padding(0, 0, 0, 16);
        formTableLayoutPanel.Name = "formTableLayoutPanel";
        formTableLayoutPanel.RowCount = 3;
        formTableLayoutPanel.RowStyles.Add(new RowStyle());
        formTableLayoutPanel.RowStyles.Add(new RowStyle());
        formTableLayoutPanel.RowStyles.Add(new RowStyle());
        formTableLayoutPanel.Size = new Size(592, 111);
        formTableLayoutPanel.TabIndex = 1;
        // 
        // outputPathLabel
        // 
        outputPathLabel.Anchor = AnchorStyles.Left;
        outputPathLabel.AutoSize = true;
        outputPathLabel.Location = new Point(0, 12);
        outputPathLabel.Margin = new Padding(0, 0, 12, 0);
        outputPathLabel.Name = "outputPathLabel";
        outputPathLabel.Size = new Size(72, 15);
        outputPathLabel.TabIndex = 0;
        outputPathLabel.Text = "Output path";
        // 
        // outputPathTableLayoutPanel
        // 
        outputPathTableLayoutPanel.ColumnCount = 2;
        outputPathTableLayoutPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        outputPathTableLayoutPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 110F));
        outputPathTableLayoutPanel.Controls.Add(outputPathTextBox, 0, 0);
        outputPathTableLayoutPanel.Controls.Add(browseOutputButton, 1, 0);
        outputPathTableLayoutPanel.Dock = DockStyle.Fill;
        outputPathTableLayoutPanel.Location = new Point(120, 0);
        outputPathTableLayoutPanel.Margin = new Padding(0, 0, 0, 8);
        outputPathTableLayoutPanel.Name = "outputPathTableLayoutPanel";
        outputPathTableLayoutPanel.RowCount = 1;
        outputPathTableLayoutPanel.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
        outputPathTableLayoutPanel.Size = new Size(472, 31);
        outputPathTableLayoutPanel.TabIndex = 1;
        // 
        // outputPathTextBox
        // 
        outputPathTextBox.Dock = DockStyle.Fill;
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
        passwordLabel.Location = new Point(0, 47);
        passwordLabel.Margin = new Padding(0, 0, 12, 0);
        passwordLabel.Name = "passwordLabel";
        passwordLabel.Size = new Size(57, 15);
        passwordLabel.TabIndex = 2;
        passwordLabel.Text = "Password";
        // 
        // passwordTextBox
        // 
        passwordTextBox.Dock = DockStyle.Fill;
        passwordTextBox.Location = new Point(120, 39);
        passwordTextBox.Margin = new Padding(0, 0, 0, 8);
        passwordTextBox.Name = "passwordTextBox";
        passwordTextBox.Size = new Size(472, 23);
        passwordTextBox.TabIndex = 3;
        passwordTextBox.UseSystemPasswordChar = true;
        // 
        // bitsLabel
        // 
        bitsLabel.Anchor = AnchorStyles.Left;
        bitsLabel.AutoSize = true;
        bitsLabel.Location = new Point(0, 83);
        bitsLabel.Margin = new Padding(0, 0, 12, 0);
        bitsLabel.Name = "bitsLabel";
        bitsLabel.Size = new Size(26, 15);
        bitsLabel.TabIndex = 4;
        bitsLabel.Text = "Bits";
        // 
        // bitsComboBox
        // 
        bitsComboBox.Dock = DockStyle.Left;
        bitsComboBox.DropDownStyle = ComboBoxStyle.DropDownList;
        bitsComboBox.FormattingEnabled = true;
        bitsComboBox.Items.AddRange(new object[] { "2048", "3072", "4096" });
        bitsComboBox.Location = new Point(120, 70);
        bitsComboBox.Margin = new Padding(0);
        bitsComboBox.Name = "bitsComboBox";
        bitsComboBox.Size = new Size(121, 23);
        bitsComboBox.TabIndex = 5;
        // 
        // buttonFlowLayoutPanel
        // 
        buttonFlowLayoutPanel.AutoSize = true;
        buttonFlowLayoutPanel.Controls.Add(okButton);
        buttonFlowLayoutPanel.Controls.Add(cancelButton);
        buttonFlowLayoutPanel.Dock = DockStyle.Fill;
        buttonFlowLayoutPanel.FlowDirection = FlowDirection.RightToLeft;
        buttonFlowLayoutPanel.Location = new Point(0, 154);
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
        okButton.Text = "Generate";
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
        // GenerateKeyDialog
        // 
        AutoScaleDimensions = new SizeF(7F, 15F);
        AutoScaleMode = AutoScaleMode.Font;
        CancelButton = cancelButton;
        ClientSize = new Size(624, 217);
        Controls.Add(rootTableLayoutPanel);
        DoubleBuffered = true;
        Icon = (Icon)resources.GetObject("$this.Icon");
        MaximizeBox = false;
        MinimizeBox = false;
        MinimumSize = new Size(640, 256);
        Name = "GenerateKeyDialog";
        Padding = new Padding(16);
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        Text = "Generate Key";
        rootTableLayoutPanel.ResumeLayout(false);
        rootTableLayoutPanel.PerformLayout();
        formTableLayoutPanel.ResumeLayout(false);
        formTableLayoutPanel.PerformLayout();
        outputPathTableLayoutPanel.ResumeLayout(false);
        outputPathTableLayoutPanel.PerformLayout();
        buttonFlowLayoutPanel.ResumeLayout(false);
        ResumeLayout(false);
    }
}
