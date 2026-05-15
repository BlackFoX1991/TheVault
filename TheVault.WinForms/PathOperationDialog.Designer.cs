namespace TheVault.WinForms;

partial class PathOperationDialog
{
    private IContainer components = null!;
    private TableLayoutPanel rootTableLayoutPanel = null!;
    private Label descriptionLabel = null!;
    private TableLayoutPanel formTableLayoutPanel = null!;
    private Label sourcePathLabel = null!;
    private TextBox sourcePathTextBox = null!;
    private GroupBox destinationGroupBox = null!;
    private TableLayoutPanel destinationTableLayoutPanel = null!;
    private TextBox destinationPathTextBox = null!;
    private Button browseDestinationButton = null!;
    private GroupBox renameGroupBox = null!;
    private TableLayoutPanel renameTableLayoutPanel = null!;
    private Label newNameLabel = null!;
    private TextBox newNameTextBox = null!;
    private Label previewPathLabel = null!;
    private TextBox previewPathTextBox = null!;
    private FlowLayoutPanel buttonFlowLayoutPanel = null!;
    private Button actionButton = null!;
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
        ComponentResourceManager resources = new ComponentResourceManager(typeof(PathOperationDialog));
        rootTableLayoutPanel = new TableLayoutPanel();
        descriptionLabel = new Label();
        formTableLayoutPanel = new TableLayoutPanel();
        sourcePathLabel = new Label();
        sourcePathTextBox = new TextBox();
        destinationGroupBox = new GroupBox();
        destinationTableLayoutPanel = new TableLayoutPanel();
        destinationPathTextBox = new TextBox();
        browseDestinationButton = new Button();
        renameGroupBox = new GroupBox();
        renameTableLayoutPanel = new TableLayoutPanel();
        newNameLabel = new Label();
        newNameTextBox = new TextBox();
        previewPathLabel = new Label();
        previewPathTextBox = new TextBox();
        buttonFlowLayoutPanel = new FlowLayoutPanel();
        actionButton = new Button();
        cancelButton = new Button();
        rootTableLayoutPanel.SuspendLayout();
        formTableLayoutPanel.SuspendLayout();
        destinationGroupBox.SuspendLayout();
        destinationTableLayoutPanel.SuspendLayout();
        renameGroupBox.SuspendLayout();
        renameTableLayoutPanel.SuspendLayout();
        buttonFlowLayoutPanel.SuspendLayout();
        SuspendLayout();
        // 
        // rootTableLayoutPanel
        // 
        rootTableLayoutPanel.ColumnCount = 1;
        rootTableLayoutPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        rootTableLayoutPanel.Controls.Add(descriptionLabel, 0, 0);
        rootTableLayoutPanel.Controls.Add(formTableLayoutPanel, 0, 1);
        rootTableLayoutPanel.Controls.Add(destinationGroupBox, 0, 2);
        rootTableLayoutPanel.Controls.Add(renameGroupBox, 0, 3);
        rootTableLayoutPanel.Controls.Add(buttonFlowLayoutPanel, 0, 4);
        rootTableLayoutPanel.Dock = DockStyle.Fill;
        rootTableLayoutPanel.Location = new Point(16, 16);
        rootTableLayoutPanel.Margin = new Padding(0);
        rootTableLayoutPanel.Name = "rootTableLayoutPanel";
        rootTableLayoutPanel.RowCount = 5;
        rootTableLayoutPanel.RowStyles.Add(new RowStyle());
        rootTableLayoutPanel.RowStyles.Add(new RowStyle());
        rootTableLayoutPanel.RowStyles.Add(new RowStyle());
        rootTableLayoutPanel.RowStyles.Add(new RowStyle());
        rootTableLayoutPanel.RowStyles.Add(new RowStyle());
        rootTableLayoutPanel.Size = new Size(592, 308);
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
        descriptionLabel.Text = "Enter the destination path.";
        // 
        // formTableLayoutPanel
        // 
        formTableLayoutPanel.ColumnCount = 2;
        formTableLayoutPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 90F));
        formTableLayoutPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        formTableLayoutPanel.Controls.Add(sourcePathLabel, 0, 0);
        formTableLayoutPanel.Controls.Add(sourcePathTextBox, 1, 0);
        formTableLayoutPanel.Dock = DockStyle.Fill;
        formTableLayoutPanel.Location = new Point(0, 27);
        formTableLayoutPanel.Margin = new Padding(0, 0, 0, 16);
        formTableLayoutPanel.Name = "formTableLayoutPanel";
        formTableLayoutPanel.RowCount = 1;
        formTableLayoutPanel.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
        formTableLayoutPanel.Size = new Size(592, 31);
        formTableLayoutPanel.TabIndex = 1;
        // 
        // sourcePathLabel
        // 
        sourcePathLabel.Anchor = AnchorStyles.Left;
        sourcePathLabel.AutoSize = true;
        sourcePathLabel.Location = new Point(0, 8);
        sourcePathLabel.Margin = new Padding(0, 0, 12, 0);
        sourcePathLabel.Name = "sourcePathLabel";
        sourcePathLabel.Size = new Size(43, 15);
        sourcePathLabel.TabIndex = 0;
        sourcePathLabel.Text = "Source";
        // 
        // sourcePathTextBox
        // 
        sourcePathTextBox.Dock = DockStyle.Fill;
        sourcePathTextBox.Location = new Point(90, 0);
        sourcePathTextBox.Margin = new Padding(0);
        sourcePathTextBox.Name = "sourcePathTextBox";
        sourcePathTextBox.ReadOnly = true;
        sourcePathTextBox.Size = new Size(502, 23);
        sourcePathTextBox.TabIndex = 1;
        // 
        // destinationGroupBox
        // 
        destinationGroupBox.AutoSize = true;
        destinationGroupBox.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        destinationGroupBox.Controls.Add(destinationTableLayoutPanel);
        destinationGroupBox.Dock = DockStyle.Fill;
        destinationGroupBox.Location = new Point(0, 74);
        destinationGroupBox.Margin = new Padding(0, 0, 0, 16);
        destinationGroupBox.Name = "destinationGroupBox";
        destinationGroupBox.Padding = new Padding(12);
        destinationGroupBox.Size = new Size(592, 71);
        destinationGroupBox.TabIndex = 2;
        destinationGroupBox.TabStop = false;
        destinationGroupBox.Text = "Destination";
        // 
        // destinationTableLayoutPanel
        // 
        destinationTableLayoutPanel.AutoSize = true;
        destinationTableLayoutPanel.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        destinationTableLayoutPanel.ColumnCount = 2;
        destinationTableLayoutPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        destinationTableLayoutPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 110F));
        destinationTableLayoutPanel.Controls.Add(destinationPathTextBox, 0, 0);
        destinationTableLayoutPanel.Controls.Add(browseDestinationButton, 1, 0);
        destinationTableLayoutPanel.Dock = DockStyle.Fill;
        destinationTableLayoutPanel.Location = new Point(12, 28);
        destinationTableLayoutPanel.Name = "destinationTableLayoutPanel";
        destinationTableLayoutPanel.RowCount = 1;
        destinationTableLayoutPanel.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
        destinationTableLayoutPanel.Size = new Size(568, 31);
        destinationTableLayoutPanel.TabIndex = 0;
        // 
        // destinationPathTextBox
        // 
        destinationPathTextBox.Dock = DockStyle.Fill;
        destinationPathTextBox.Location = new Point(0, 0);
        destinationPathTextBox.Margin = new Padding(0, 0, 8, 0);
        destinationPathTextBox.Name = "destinationPathTextBox";
        destinationPathTextBox.Size = new Size(450, 23);
        destinationPathTextBox.TabIndex = 0;
        // 
        // browseDestinationButton
        // 
        browseDestinationButton.Location = new Point(458, 0);
        browseDestinationButton.Margin = new Padding(0);
        browseDestinationButton.Name = "browseDestinationButton";
        browseDestinationButton.Size = new Size(110, 31);
        browseDestinationButton.TabIndex = 1;
        browseDestinationButton.Text = "Edit...";
        browseDestinationButton.UseVisualStyleBackColor = true;
        browseDestinationButton.Click += BrowseDestinationButton_Click;
        // 
        // renameGroupBox
        // 
        renameGroupBox.AutoSize = true;
        renameGroupBox.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        renameGroupBox.Controls.Add(renameTableLayoutPanel);
        renameGroupBox.Dock = DockStyle.Fill;
        renameGroupBox.Location = new Point(0, 161);
        renameGroupBox.Margin = new Padding(0, 0, 0, 16);
        renameGroupBox.Name = "renameGroupBox";
        renameGroupBox.Padding = new Padding(12);
        renameGroupBox.Size = new Size(592, 94);
        renameGroupBox.TabIndex = 3;
        renameGroupBox.TabStop = false;
        renameGroupBox.Text = "Rename";
        // 
        // renameTableLayoutPanel
        // 
        renameTableLayoutPanel.AutoSize = true;
        renameTableLayoutPanel.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        renameTableLayoutPanel.ColumnCount = 2;
        renameTableLayoutPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 100F));
        renameTableLayoutPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        renameTableLayoutPanel.Controls.Add(newNameLabel, 0, 0);
        renameTableLayoutPanel.Controls.Add(newNameTextBox, 1, 0);
        renameTableLayoutPanel.Controls.Add(previewPathLabel, 0, 1);
        renameTableLayoutPanel.Controls.Add(previewPathTextBox, 1, 1);
        renameTableLayoutPanel.Dock = DockStyle.Fill;
        renameTableLayoutPanel.Location = new Point(12, 28);
        renameTableLayoutPanel.Name = "renameTableLayoutPanel";
        renameTableLayoutPanel.RowCount = 2;
        renameTableLayoutPanel.RowStyles.Add(new RowStyle());
        renameTableLayoutPanel.RowStyles.Add(new RowStyle());
        renameTableLayoutPanel.Size = new Size(568, 54);
        renameTableLayoutPanel.TabIndex = 0;
        // 
        // newNameLabel
        // 
        newNameLabel.Anchor = AnchorStyles.Left;
        newNameLabel.AutoSize = true;
        newNameLabel.Location = new Point(0, 8);
        newNameLabel.Margin = new Padding(0, 0, 12, 0);
        newNameLabel.Name = "newNameLabel";
        newNameLabel.Size = new Size(64, 15);
        newNameLabel.TabIndex = 0;
        newNameLabel.Text = "New name";
        // 
        // newNameTextBox
        // 
        newNameTextBox.Dock = DockStyle.Fill;
        newNameTextBox.Location = new Point(100, 0);
        newNameTextBox.Margin = new Padding(0, 0, 0, 8);
        newNameTextBox.Name = "newNameTextBox";
        newNameTextBox.Size = new Size(468, 23);
        newNameTextBox.TabIndex = 1;
        newNameTextBox.TextChanged += NewNameTextBox_TextChanged;
        // 
        // previewPathLabel
        // 
        previewPathLabel.Anchor = AnchorStyles.Left;
        previewPathLabel.AutoSize = true;
        previewPathLabel.Location = new Point(0, 35);
        previewPathLabel.Margin = new Padding(0, 0, 12, 0);
        previewPathLabel.Name = "previewPathLabel";
        previewPathLabel.Size = new Size(48, 15);
        previewPathLabel.TabIndex = 2;
        previewPathLabel.Text = "Preview";
        // 
        // previewPathTextBox
        // 
        previewPathTextBox.Dock = DockStyle.Fill;
        previewPathTextBox.Location = new Point(100, 31);
        previewPathTextBox.Margin = new Padding(0);
        previewPathTextBox.Name = "previewPathTextBox";
        previewPathTextBox.ReadOnly = true;
        previewPathTextBox.Size = new Size(468, 23);
        previewPathTextBox.TabIndex = 3;
        // 
        // buttonFlowLayoutPanel
        // 
        buttonFlowLayoutPanel.AutoSize = true;
        buttonFlowLayoutPanel.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        buttonFlowLayoutPanel.Controls.Add(actionButton);
        buttonFlowLayoutPanel.Controls.Add(cancelButton);
        buttonFlowLayoutPanel.Dock = DockStyle.Fill;
        buttonFlowLayoutPanel.FlowDirection = FlowDirection.RightToLeft;
        buttonFlowLayoutPanel.Location = new Point(0, 271);
        buttonFlowLayoutPanel.Margin = new Padding(0);
        buttonFlowLayoutPanel.Name = "buttonFlowLayoutPanel";
        buttonFlowLayoutPanel.Size = new Size(592, 37);
        buttonFlowLayoutPanel.TabIndex = 4;
        // 
        // actionButton
        // 
        actionButton.Location = new Point(499, 0);
        actionButton.Margin = new Padding(0, 0, 8, 0);
        actionButton.Name = "actionButton";
        actionButton.Size = new Size(85, 31);
        actionButton.TabIndex = 0;
        actionButton.Text = "OK";
        actionButton.UseVisualStyleBackColor = true;
        actionButton.Click += ActionButton_Click;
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
        // PathOperationDialog
        // 
        AutoScaleDimensions = new SizeF(7F, 15F);
        AutoScaleMode = AutoScaleMode.Font;
        CancelButton = cancelButton;
        ClientSize = new Size(624, 340);
        Controls.Add(rootTableLayoutPanel);
        DoubleBuffered = true;
        Icon = (Icon)resources.GetObject("$this.Icon");
        MaximizeBox = false;
        MinimizeBox = false;
        MinimumSize = new Size(640, 379);
        Name = "PathOperationDialog";
        Padding = new Padding(16);
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        Text = "Path Operation";
        rootTableLayoutPanel.ResumeLayout(false);
        rootTableLayoutPanel.PerformLayout();
        formTableLayoutPanel.ResumeLayout(false);
        formTableLayoutPanel.PerformLayout();
        destinationGroupBox.ResumeLayout(false);
        destinationGroupBox.PerformLayout();
        destinationTableLayoutPanel.ResumeLayout(false);
        destinationTableLayoutPanel.PerformLayout();
        renameGroupBox.ResumeLayout(false);
        renameGroupBox.PerformLayout();
        renameTableLayoutPanel.ResumeLayout(false);
        renameTableLayoutPanel.PerformLayout();
        buttonFlowLayoutPanel.ResumeLayout(false);
        ResumeLayout(false);
    }
}
