namespace TheVault.WinForms;

partial class TextFileEditorDialog
{
    private IContainer components = null!;
    private TableLayoutPanel rootTableLayoutPanel = null!;
    private Label descriptionLabel = null!;
    private TableLayoutPanel headerTableLayoutPanel = null!;
    private Label pathLabel = null!;
    private TextBox pathTextBox = null!;
    private TextBox contentTextBox = null!;
    private Label statusLabel = null!;
    private FlowLayoutPanel buttonFlowLayoutPanel = null!;
    private Button saveButton = null!;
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
        ComponentResourceManager resources = new ComponentResourceManager(typeof(TextFileEditorDialog));
        rootTableLayoutPanel = new TableLayoutPanel();
        descriptionLabel = new Label();
        headerTableLayoutPanel = new TableLayoutPanel();
        pathLabel = new Label();
        pathTextBox = new TextBox();
        contentTextBox = new TextBox();
        statusLabel = new Label();
        buttonFlowLayoutPanel = new FlowLayoutPanel();
        saveButton = new Button();
        cancelButton = new Button();
        rootTableLayoutPanel.SuspendLayout();
        headerTableLayoutPanel.SuspendLayout();
        buttonFlowLayoutPanel.SuspendLayout();
        SuspendLayout();
        // 
        // rootTableLayoutPanel
        // 
        rootTableLayoutPanel.ColumnCount = 1;
        rootTableLayoutPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        rootTableLayoutPanel.Controls.Add(descriptionLabel, 0, 0);
        rootTableLayoutPanel.Controls.Add(headerTableLayoutPanel, 0, 1);
        rootTableLayoutPanel.Controls.Add(contentTextBox, 0, 2);
        rootTableLayoutPanel.Controls.Add(statusLabel, 0, 3);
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
        rootTableLayoutPanel.Size = new Size(752, 517);
        rootTableLayoutPanel.TabIndex = 0;
        // 
        // descriptionLabel
        // 
        descriptionLabel.AutoSize = true;
        descriptionLabel.Dock = DockStyle.Fill;
        descriptionLabel.Location = new Point(0, 0);
        descriptionLabel.Margin = new Padding(0, 0, 0, 12);
        descriptionLabel.Name = "descriptionLabel";
        descriptionLabel.Size = new Size(752, 15);
        descriptionLabel.TabIndex = 0;
        descriptionLabel.Text = "Edit the text content.";
        // 
        // headerTableLayoutPanel
        // 
        headerTableLayoutPanel.ColumnCount = 2;
        headerTableLayoutPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 80F));
        headerTableLayoutPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        headerTableLayoutPanel.Controls.Add(pathLabel, 0, 0);
        headerTableLayoutPanel.Controls.Add(pathTextBox, 1, 0);
        headerTableLayoutPanel.Dock = DockStyle.Fill;
        headerTableLayoutPanel.Location = new Point(0, 27);
        headerTableLayoutPanel.Margin = new Padding(0, 0, 0, 12);
        headerTableLayoutPanel.Name = "headerTableLayoutPanel";
        headerTableLayoutPanel.RowCount = 1;
        headerTableLayoutPanel.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
        headerTableLayoutPanel.Size = new Size(752, 31);
        headerTableLayoutPanel.TabIndex = 1;
        // 
        // pathLabel
        // 
        pathLabel.Anchor = AnchorStyles.Left;
        pathLabel.AutoSize = true;
        pathLabel.Location = new Point(0, 8);
        pathLabel.Margin = new Padding(0, 0, 12, 0);
        pathLabel.Name = "pathLabel";
        pathLabel.Size = new Size(31, 15);
        pathLabel.TabIndex = 0;
        pathLabel.Text = "Path";
        // 
        // pathTextBox
        // 
        pathTextBox.Dock = DockStyle.Fill;
        pathTextBox.Location = new Point(80, 0);
        pathTextBox.Margin = new Padding(0);
        pathTextBox.Name = "pathTextBox";
        pathTextBox.Size = new Size(672, 23);
        pathTextBox.TabIndex = 1;
        // 
        // contentTextBox
        // 
        contentTextBox.AcceptsReturn = true;
        contentTextBox.AcceptsTab = true;
        contentTextBox.Dock = DockStyle.Fill;
        contentTextBox.Location = new Point(0, 70);
        contentTextBox.Margin = new Padding(0, 0, 0, 12);
        contentTextBox.Multiline = true;
        contentTextBox.Name = "contentTextBox";
        contentTextBox.ScrollBars = ScrollBars.Both;
        contentTextBox.Size = new Size(752, 377);
        contentTextBox.TabIndex = 2;
        contentTextBox.WordWrap = false;
        // 
        // statusLabel
        // 
        statusLabel.AutoSize = true;
        statusLabel.Dock = DockStyle.Fill;
        statusLabel.ForeColor = SystemColors.GrayText;
        statusLabel.Location = new Point(0, 459);
        statusLabel.Margin = new Padding(0, 0, 0, 12);
        statusLabel.Name = "statusLabel";
        statusLabel.Size = new Size(752, 15);
        statusLabel.TabIndex = 3;
        statusLabel.Text = "Status";
        // 
        // buttonFlowLayoutPanel
        // 
        buttonFlowLayoutPanel.AutoSize = true;
        buttonFlowLayoutPanel.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        buttonFlowLayoutPanel.Controls.Add(saveButton);
        buttonFlowLayoutPanel.Controls.Add(cancelButton);
        buttonFlowLayoutPanel.Dock = DockStyle.Fill;
        buttonFlowLayoutPanel.FlowDirection = FlowDirection.RightToLeft;
        buttonFlowLayoutPanel.Location = new Point(0, 486);
        buttonFlowLayoutPanel.Margin = new Padding(0);
        buttonFlowLayoutPanel.Name = "buttonFlowLayoutPanel";
        buttonFlowLayoutPanel.Size = new Size(752, 31);
        buttonFlowLayoutPanel.TabIndex = 4;
        // 
        // saveButton
        // 
        saveButton.Location = new Point(659, 0);
        saveButton.Margin = new Padding(0, 0, 8, 0);
        saveButton.Name = "saveButton";
        saveButton.Size = new Size(85, 31);
        saveButton.TabIndex = 0;
        saveButton.Text = "Save";
        saveButton.UseVisualStyleBackColor = true;
        saveButton.Click += SaveButton_Click;
        // 
        // cancelButton
        // 
        cancelButton.DialogResult = DialogResult.Cancel;
        cancelButton.Location = new Point(574, 0);
        cancelButton.Margin = new Padding(0);
        cancelButton.Name = "cancelButton";
        cancelButton.Size = new Size(85, 31);
        cancelButton.TabIndex = 1;
        cancelButton.Text = "Close";
        cancelButton.UseVisualStyleBackColor = true;
        // 
        // TextFileEditorDialog
        // 
        AutoScaleDimensions = new SizeF(7F, 15F);
        AutoScaleMode = AutoScaleMode.Font;
        CancelButton = cancelButton;
        ClientSize = new Size(784, 549);
        Controls.Add(rootTableLayoutPanel);
        DoubleBuffered = true;
        Icon = (Icon)resources.GetObject("$this.Icon");
        MinimumSize = new Size(800, 588);
        Name = "TextFileEditorDialog";
        Padding = new Padding(16);
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        Text = "Text File";
        rootTableLayoutPanel.ResumeLayout(false);
        rootTableLayoutPanel.PerformLayout();
        headerTableLayoutPanel.ResumeLayout(false);
        headerTableLayoutPanel.PerformLayout();
        buttonFlowLayoutPanel.ResumeLayout(false);
        ResumeLayout(false);
    }
}
