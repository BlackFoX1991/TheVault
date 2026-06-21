namespace TheVault.WinForms;

partial class AppSettingsDialog
{
    private IContainer components = null!;
    private TableLayoutPanel rootTableLayoutPanel = null!;
    private Label descriptionLabel = null!;
    private GroupBox generalGroupBox = null!;
    private TableLayoutPanel generalTableLayoutPanel = null!;
    private CheckBox rememberLayoutCheckBox = null!;
    private CheckBox verifyOnOpenCheckBox = null!;
    private Label autoLockLabel = null!;
    private NumericUpDown autoLockNumericUpDown = null!;
    private CheckBox defaultCompressCheckBox = null!;
    private CheckBox defaultPreferExternalKeyCheckBox = null!;
    private GroupBox recentGroupBox = null!;
    private TableLayoutPanel recentTableLayoutPanel = null!;
    private ListView recentListView = null!;
    private ColumnHeader recentNameColumn = null!;
    private ColumnHeader recentPathColumn = null!;
    private FlowLayoutPanel recentButtonFlowLayoutPanel = null!;
    private Button removeRecentButton = null!;
    private Button clearRecentButton = null!;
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
        rememberLayoutCheckBox = new CheckBox();
        verifyOnOpenCheckBox = new CheckBox();
        autoLockLabel = new Label();
        autoLockNumericUpDown = new NumericUpDown();
        defaultCompressCheckBox = new CheckBox();
        defaultPreferExternalKeyCheckBox = new CheckBox();
        recentGroupBox = new GroupBox();
        recentTableLayoutPanel = new TableLayoutPanel();
        recentListView = new ListView();
        recentNameColumn = new ColumnHeader();
        recentPathColumn = new ColumnHeader();
        recentButtonFlowLayoutPanel = new FlowLayoutPanel();
        removeRecentButton = new Button();
        clearRecentButton = new Button();
        buttonFlowLayoutPanel = new FlowLayoutPanel();
        okButton = new Button();
        cancelButton = new Button();
        rootTableLayoutPanel.SuspendLayout();
        generalGroupBox.SuspendLayout();
        generalTableLayoutPanel.SuspendLayout();
        ((ISupportInitialize)autoLockNumericUpDown).BeginInit();
        recentGroupBox.SuspendLayout();
        recentTableLayoutPanel.SuspendLayout();
        recentButtonFlowLayoutPanel.SuspendLayout();
        buttonFlowLayoutPanel.SuspendLayout();
        SuspendLayout();
        //
        // rootTableLayoutPanel
        //
        rootTableLayoutPanel.ColumnCount = 1;
        rootTableLayoutPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        rootTableLayoutPanel.Controls.Add(descriptionLabel, 0, 0);
        rootTableLayoutPanel.Controls.Add(generalGroupBox, 0, 1);
        rootTableLayoutPanel.Controls.Add(recentGroupBox, 0, 2);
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
        rootTableLayoutPanel.Size = new Size(528, 524);
        rootTableLayoutPanel.TabIndex = 0;
        //
        // descriptionLabel
        //
        descriptionLabel.AutoSize = true;
        descriptionLabel.Dock = DockStyle.Fill;
        descriptionLabel.Margin = new Padding(0, 0, 0, 12);
        descriptionLabel.Name = "descriptionLabel";
        descriptionLabel.TabIndex = 0;
        descriptionLabel.Text = "Application-wide settings. These apply to the GUI, not to a single vault.";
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
        generalTableLayoutPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 220F));
        generalTableLayoutPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        generalTableLayoutPanel.Controls.Add(rememberLayoutCheckBox, 0, 0);
        generalTableLayoutPanel.SetColumnSpan(rememberLayoutCheckBox, 2);
        generalTableLayoutPanel.Controls.Add(verifyOnOpenCheckBox, 0, 1);
        generalTableLayoutPanel.SetColumnSpan(verifyOnOpenCheckBox, 2);
        generalTableLayoutPanel.Controls.Add(autoLockLabel, 0, 2);
        generalTableLayoutPanel.Controls.Add(autoLockNumericUpDown, 1, 2);
        generalTableLayoutPanel.Controls.Add(defaultCompressCheckBox, 0, 3);
        generalTableLayoutPanel.SetColumnSpan(defaultCompressCheckBox, 2);
        generalTableLayoutPanel.Controls.Add(defaultPreferExternalKeyCheckBox, 0, 4);
        generalTableLayoutPanel.SetColumnSpan(defaultPreferExternalKeyCheckBox, 2);
        generalTableLayoutPanel.Dock = DockStyle.Fill;
        generalTableLayoutPanel.Name = "generalTableLayoutPanel";
        generalTableLayoutPanel.RowCount = 5;
        generalTableLayoutPanel.RowStyles.Add(new RowStyle());
        generalTableLayoutPanel.RowStyles.Add(new RowStyle());
        generalTableLayoutPanel.RowStyles.Add(new RowStyle());
        generalTableLayoutPanel.RowStyles.Add(new RowStyle());
        generalTableLayoutPanel.RowStyles.Add(new RowStyle());
        generalTableLayoutPanel.TabIndex = 0;
        //
        // rememberLayoutCheckBox
        //
        rememberLayoutCheckBox.AutoSize = true;
        rememberLayoutCheckBox.Margin = new Padding(0, 4, 0, 4);
        rememberLayoutCheckBox.Name = "rememberLayoutCheckBox";
        rememberLayoutCheckBox.TabIndex = 1;
        rememberLayoutCheckBox.Text = "Remember window size, position and splitter layout";
        rememberLayoutCheckBox.UseVisualStyleBackColor = true;
        //
        // verifyOnOpenCheckBox
        //
        verifyOnOpenCheckBox.AutoSize = true;
        verifyOnOpenCheckBox.Margin = new Padding(0, 4, 0, 4);
        verifyOnOpenCheckBox.Name = "verifyOnOpenCheckBox";
        verifyOnOpenCheckBox.TabIndex = 2;
        verifyOnOpenCheckBox.Text = "Verify vault integrity automatically when opening";
        verifyOnOpenCheckBox.UseVisualStyleBackColor = true;
        //
        // autoLockLabel
        //
        autoLockLabel.Anchor = AnchorStyles.Left;
        autoLockLabel.AutoSize = true;
        autoLockLabel.Margin = new Padding(0, 8, 12, 0);
        autoLockLabel.Name = "autoLockLabel";
        autoLockLabel.TabIndex = 3;
        autoLockLabel.Text = "Auto-lock after (minutes, 0 = off)";
        //
        // autoLockNumericUpDown
        //
        autoLockNumericUpDown.Anchor = AnchorStyles.Left;
        autoLockNumericUpDown.Margin = new Padding(0, 6, 0, 4);
        autoLockNumericUpDown.Maximum = new decimal(new int[] { 1440, 0, 0, 0 });
        autoLockNumericUpDown.Name = "autoLockNumericUpDown";
        autoLockNumericUpDown.Size = new Size(80, 23);
        autoLockNumericUpDown.TabIndex = 4;
        //
        // defaultCompressCheckBox
        //
        defaultCompressCheckBox.AutoSize = true;
        defaultCompressCheckBox.Margin = new Padding(0, 8, 0, 4);
        defaultCompressCheckBox.Name = "defaultCompressCheckBox";
        defaultCompressCheckBox.TabIndex = 5;
        defaultCompressCheckBox.Text = "New vaults: compress file contents before encryption";
        defaultCompressCheckBox.UseVisualStyleBackColor = true;
        //
        // defaultPreferExternalKeyCheckBox
        //
        defaultPreferExternalKeyCheckBox.AutoSize = true;
        defaultPreferExternalKeyCheckBox.Margin = new Padding(0, 4, 0, 4);
        defaultPreferExternalKeyCheckBox.Name = "defaultPreferExternalKeyCheckBox";
        defaultPreferExternalKeyCheckBox.TabIndex = 6;
        defaultPreferExternalKeyCheckBox.Text = "New vaults: find private key on external drives by default";
        defaultPreferExternalKeyCheckBox.UseVisualStyleBackColor = true;
        //
        // recentGroupBox
        //
        recentGroupBox.Controls.Add(recentTableLayoutPanel);
        recentGroupBox.Dock = DockStyle.Fill;
        recentGroupBox.Margin = new Padding(0, 0, 0, 12);
        recentGroupBox.Name = "recentGroupBox";
        recentGroupBox.Padding = new Padding(12);
        recentGroupBox.TabIndex = 2;
        recentGroupBox.TabStop = false;
        recentGroupBox.Text = "Recent vaults";
        //
        // recentTableLayoutPanel
        //
        recentTableLayoutPanel.ColumnCount = 1;
        recentTableLayoutPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        recentTableLayoutPanel.Controls.Add(recentListView, 0, 0);
        recentTableLayoutPanel.Controls.Add(recentButtonFlowLayoutPanel, 0, 1);
        recentTableLayoutPanel.Dock = DockStyle.Fill;
        recentTableLayoutPanel.Name = "recentTableLayoutPanel";
        recentTableLayoutPanel.RowCount = 2;
        recentTableLayoutPanel.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
        recentTableLayoutPanel.RowStyles.Add(new RowStyle());
        recentTableLayoutPanel.TabIndex = 0;
        //
        // recentListView
        //
        recentListView.Columns.AddRange(new ColumnHeader[] { recentNameColumn, recentPathColumn });
        recentListView.Dock = DockStyle.Fill;
        recentListView.FullRowSelect = true;
        recentListView.HideSelection = false;
        recentListView.Margin = new Padding(0, 0, 0, 8);
        recentListView.Name = "recentListView";
        recentListView.TabIndex = 0;
        recentListView.UseCompatibleStateImageBehavior = false;
        recentListView.View = View.Details;
        //
        // recentNameColumn
        //
        recentNameColumn.Text = "Name";
        recentNameColumn.Width = 140;
        //
        // recentPathColumn
        //
        recentPathColumn.Text = "Folder";
        recentPathColumn.Width = 330;
        //
        // recentButtonFlowLayoutPanel
        //
        recentButtonFlowLayoutPanel.AutoSize = true;
        recentButtonFlowLayoutPanel.Controls.Add(removeRecentButton);
        recentButtonFlowLayoutPanel.Controls.Add(clearRecentButton);
        recentButtonFlowLayoutPanel.Dock = DockStyle.Fill;
        recentButtonFlowLayoutPanel.Margin = new Padding(0);
        recentButtonFlowLayoutPanel.Name = "recentButtonFlowLayoutPanel";
        recentButtonFlowLayoutPanel.TabIndex = 1;
        //
        // removeRecentButton
        //
        removeRecentButton.AutoSize = true;
        removeRecentButton.Margin = new Padding(0, 0, 8, 0);
        removeRecentButton.Name = "removeRecentButton";
        removeRecentButton.Size = new Size(120, 31);
        removeRecentButton.TabIndex = 0;
        removeRecentButton.Text = "Remove selected";
        removeRecentButton.UseVisualStyleBackColor = true;
        removeRecentButton.Click += RemoveRecentButton_Click;
        //
        // clearRecentButton
        //
        clearRecentButton.AutoSize = true;
        clearRecentButton.Margin = new Padding(0);
        clearRecentButton.Name = "clearRecentButton";
        clearRecentButton.Size = new Size(90, 31);
        clearRecentButton.TabIndex = 1;
        clearRecentButton.Text = "Clear all";
        clearRecentButton.UseVisualStyleBackColor = true;
        clearRecentButton.Click += ClearRecentButton_Click;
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
        buttonFlowLayoutPanel.TabIndex = 3;
        //
        // okButton
        //
        okButton.AutoSize = true;
        okButton.Margin = new Padding(0, 0, 8, 0);
        okButton.Name = "okButton";
        okButton.Size = new Size(90, 31);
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
        cancelButton.Text = "Cancel";
        cancelButton.UseVisualStyleBackColor = true;
        //
        // AppSettingsDialog
        //
        AutoScaleDimensions = new SizeF(7F, 15F);
        AutoScaleMode = AutoScaleMode.Font;
        CancelButton = cancelButton;
        ClientSize = new Size(560, 556);
        Controls.Add(rootTableLayoutPanel);
        DoubleBuffered = true;
        MinimizeBox = false;
        MinimumSize = new Size(576, 595);
        Name = "AppSettingsDialog";
        Padding = new Padding(16);
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        Text = "Application Settings";
        rootTableLayoutPanel.ResumeLayout(false);
        rootTableLayoutPanel.PerformLayout();
        generalGroupBox.ResumeLayout(false);
        generalGroupBox.PerformLayout();
        generalTableLayoutPanel.ResumeLayout(false);
        generalTableLayoutPanel.PerformLayout();
        ((ISupportInitialize)autoLockNumericUpDown).EndInit();
        recentGroupBox.ResumeLayout(false);
        recentTableLayoutPanel.ResumeLayout(false);
        recentTableLayoutPanel.PerformLayout();
        recentButtonFlowLayoutPanel.ResumeLayout(false);
        recentButtonFlowLayoutPanel.PerformLayout();
        buttonFlowLayoutPanel.ResumeLayout(false);
        buttonFlowLayoutPanel.PerformLayout();
        ResumeLayout(false);
        PerformLayout();
    }
}
