namespace TheVault.WinForms;

partial class NodePropertiesDialog
{
    private IContainer components = null!;
    private TableLayoutPanel rootTableLayoutPanel = null!;
    private TabControl detailsTabControl = null!;
    private TabPage generalTabPage = null!;
    private TabPage permissionsTabPage = null!;
    private TableLayoutPanel generalTableLayoutPanel = null!;
    private Label pathLabel = null!;
    private TextBox pathTextBox = null!;
    private Label nameLabel = null!;
    private TextBox nameTextBox = null!;
    private Label typeLabel = null!;
    private TextBox typeTextBox = null!;
    private Label parentPathLabel = null!;
    private TextBox parentPathTextBox = null!;
    private Label sizeLabel = null!;
    private TextBox sizeTextBox = null!;
    private Label createdLabel = null!;
    private TextBox createdTextBox = null!;
    private Label modifiedLabel = null!;
    private TextBox modifiedTextBox = null!;
    private Label capabilitiesLabel = null!;
    private TextBox capabilitiesTextBox = null!;
    private TableLayoutPanel permissionsTableLayoutPanel = null!;
    private Label permissionsInfoLabel = null!;
    private ListView permissionsListView = null!;
    private ColumnHeader userColumnHeader = null!;
    private ColumnHeader userIdColumnHeader = null!;
    private ColumnHeader rightsColumnHeader = null!;
    private ColumnHeader sourceColumnHeader = null!;
    private FlowLayoutPanel permissionsButtonFlowLayoutPanel = null!;
    private Button refreshButton = null!;
    private Button grantButton = null!;
    private FlowLayoutPanel footerFlowLayoutPanel = null!;
    private Button closeButton = null!;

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
        ComponentResourceManager resources = new ComponentResourceManager(typeof(NodePropertiesDialog));
        rootTableLayoutPanel = new TableLayoutPanel();
        detailsTabControl = new TabControl();
        generalTabPage = new TabPage();
        generalTableLayoutPanel = new TableLayoutPanel();
        pathLabel = new Label();
        pathTextBox = new TextBox();
        nameLabel = new Label();
        nameTextBox = new TextBox();
        typeLabel = new Label();
        typeTextBox = new TextBox();
        parentPathLabel = new Label();
        parentPathTextBox = new TextBox();
        sizeLabel = new Label();
        sizeTextBox = new TextBox();
        createdLabel = new Label();
        createdTextBox = new TextBox();
        modifiedLabel = new Label();
        modifiedTextBox = new TextBox();
        capabilitiesLabel = new Label();
        capabilitiesTextBox = new TextBox();
        permissionsTabPage = new TabPage();
        permissionsTableLayoutPanel = new TableLayoutPanel();
        permissionsInfoLabel = new Label();
        permissionsListView = new ListView();
        userColumnHeader = new ColumnHeader();
        userIdColumnHeader = new ColumnHeader();
        rightsColumnHeader = new ColumnHeader();
        sourceColumnHeader = new ColumnHeader();
        permissionsButtonFlowLayoutPanel = new FlowLayoutPanel();
        refreshButton = new Button();
        grantButton = new Button();
        footerFlowLayoutPanel = new FlowLayoutPanel();
        closeButton = new Button();
        rootTableLayoutPanel.SuspendLayout();
        detailsTabControl.SuspendLayout();
        generalTabPage.SuspendLayout();
        generalTableLayoutPanel.SuspendLayout();
        permissionsTabPage.SuspendLayout();
        permissionsTableLayoutPanel.SuspendLayout();
        permissionsButtonFlowLayoutPanel.SuspendLayout();
        footerFlowLayoutPanel.SuspendLayout();
        SuspendLayout();
        // 
        // rootTableLayoutPanel
        // 
        rootTableLayoutPanel.ColumnCount = 1;
        rootTableLayoutPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        rootTableLayoutPanel.Controls.Add(detailsTabControl, 0, 0);
        rootTableLayoutPanel.Controls.Add(footerFlowLayoutPanel, 0, 1);
        rootTableLayoutPanel.Dock = DockStyle.Fill;
        rootTableLayoutPanel.Location = new Point(16, 16);
        rootTableLayoutPanel.Margin = new Padding(0);
        rootTableLayoutPanel.Name = "rootTableLayoutPanel";
        rootTableLayoutPanel.RowCount = 2;
        rootTableLayoutPanel.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
        rootTableLayoutPanel.RowStyles.Add(new RowStyle());
        rootTableLayoutPanel.Size = new Size(752, 517);
        rootTableLayoutPanel.TabIndex = 0;
        // 
        // detailsTabControl
        // 
        detailsTabControl.Controls.Add(generalTabPage);
        detailsTabControl.Controls.Add(permissionsTabPage);
        detailsTabControl.Dock = DockStyle.Fill;
        detailsTabControl.Location = new Point(0, 0);
        detailsTabControl.Margin = new Padding(0, 0, 0, 16);
        detailsTabControl.Name = "detailsTabControl";
        detailsTabControl.SelectedIndex = 0;
        detailsTabControl.Size = new Size(752, 470);
        detailsTabControl.TabIndex = 0;
        // 
        // generalTabPage
        // 
        generalTabPage.Controls.Add(generalTableLayoutPanel);
        generalTabPage.Location = new Point(4, 24);
        generalTabPage.Name = "generalTabPage";
        generalTabPage.Padding = new Padding(12);
        generalTabPage.Size = new Size(744, 442);
        generalTabPage.TabIndex = 0;
        generalTabPage.Text = "General";
        generalTabPage.UseVisualStyleBackColor = true;
        // 
        // generalTableLayoutPanel
        // 
        generalTableLayoutPanel.ColumnCount = 2;
        generalTableLayoutPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 120F));
        generalTableLayoutPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        generalTableLayoutPanel.Controls.Add(pathLabel, 0, 0);
        generalTableLayoutPanel.Controls.Add(pathTextBox, 1, 0);
        generalTableLayoutPanel.Controls.Add(nameLabel, 0, 1);
        generalTableLayoutPanel.Controls.Add(nameTextBox, 1, 1);
        generalTableLayoutPanel.Controls.Add(typeLabel, 0, 2);
        generalTableLayoutPanel.Controls.Add(typeTextBox, 1, 2);
        generalTableLayoutPanel.Controls.Add(parentPathLabel, 0, 3);
        generalTableLayoutPanel.Controls.Add(parentPathTextBox, 1, 3);
        generalTableLayoutPanel.Controls.Add(sizeLabel, 0, 4);
        generalTableLayoutPanel.Controls.Add(sizeTextBox, 1, 4);
        generalTableLayoutPanel.Controls.Add(createdLabel, 0, 5);
        generalTableLayoutPanel.Controls.Add(createdTextBox, 1, 5);
        generalTableLayoutPanel.Controls.Add(modifiedLabel, 0, 6);
        generalTableLayoutPanel.Controls.Add(modifiedTextBox, 1, 6);
        generalTableLayoutPanel.Controls.Add(capabilitiesLabel, 0, 7);
        generalTableLayoutPanel.Controls.Add(capabilitiesTextBox, 1, 7);
        generalTableLayoutPanel.Dock = DockStyle.Fill;
        generalTableLayoutPanel.Location = new Point(12, 12);
        generalTableLayoutPanel.Name = "generalTableLayoutPanel";
        generalTableLayoutPanel.RowCount = 8;
        generalTableLayoutPanel.RowStyles.Add(new RowStyle());
        generalTableLayoutPanel.RowStyles.Add(new RowStyle());
        generalTableLayoutPanel.RowStyles.Add(new RowStyle());
        generalTableLayoutPanel.RowStyles.Add(new RowStyle());
        generalTableLayoutPanel.RowStyles.Add(new RowStyle());
        generalTableLayoutPanel.RowStyles.Add(new RowStyle());
        generalTableLayoutPanel.RowStyles.Add(new RowStyle());
        generalTableLayoutPanel.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
        generalTableLayoutPanel.Size = new Size(720, 418);
        generalTableLayoutPanel.TabIndex = 0;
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
        pathTextBox.Location = new Point(120, 0);
        pathTextBox.Margin = new Padding(0, 0, 0, 8);
        pathTextBox.Name = "pathTextBox";
        pathTextBox.ReadOnly = true;
        pathTextBox.Size = new Size(600, 23);
        pathTextBox.TabIndex = 1;
        // 
        // nameLabel
        // 
        nameLabel.Anchor = AnchorStyles.Left;
        nameLabel.AutoSize = true;
        nameLabel.Location = new Point(0, 39);
        nameLabel.Margin = new Padding(0, 0, 12, 0);
        nameLabel.Name = "nameLabel";
        nameLabel.Size = new Size(39, 15);
        nameLabel.TabIndex = 2;
        nameLabel.Text = "Name";
        // 
        // nameTextBox
        // 
        nameTextBox.Dock = DockStyle.Fill;
        nameTextBox.Location = new Point(120, 31);
        nameTextBox.Margin = new Padding(0, 0, 0, 8);
        nameTextBox.Name = "nameTextBox";
        nameTextBox.ReadOnly = true;
        nameTextBox.Size = new Size(600, 23);
        nameTextBox.TabIndex = 3;
        // 
        // typeLabel
        // 
        typeLabel.Anchor = AnchorStyles.Left;
        typeLabel.AutoSize = true;
        typeLabel.Location = new Point(0, 70);
        typeLabel.Margin = new Padding(0, 0, 12, 0);
        typeLabel.Name = "typeLabel";
        typeLabel.Size = new Size(31, 15);
        typeLabel.TabIndex = 4;
        typeLabel.Text = "Type";
        // 
        // typeTextBox
        // 
        typeTextBox.Dock = DockStyle.Fill;
        typeTextBox.Location = new Point(120, 62);
        typeTextBox.Margin = new Padding(0, 0, 0, 8);
        typeTextBox.Name = "typeTextBox";
        typeTextBox.ReadOnly = true;
        typeTextBox.Size = new Size(600, 23);
        typeTextBox.TabIndex = 5;
        // 
        // parentPathLabel
        // 
        parentPathLabel.Anchor = AnchorStyles.Left;
        parentPathLabel.AutoSize = true;
        parentPathLabel.Location = new Point(0, 101);
        parentPathLabel.Margin = new Padding(0, 0, 12, 0);
        parentPathLabel.Name = "parentPathLabel";
        parentPathLabel.Size = new Size(68, 15);
        parentPathLabel.TabIndex = 6;
        parentPathLabel.Text = "Parent path";
        // 
        // parentPathTextBox
        // 
        parentPathTextBox.Dock = DockStyle.Fill;
        parentPathTextBox.Location = new Point(120, 93);
        parentPathTextBox.Margin = new Padding(0, 0, 0, 8);
        parentPathTextBox.Name = "parentPathTextBox";
        parentPathTextBox.ReadOnly = true;
        parentPathTextBox.Size = new Size(600, 23);
        parentPathTextBox.TabIndex = 7;
        // 
        // sizeLabel
        // 
        sizeLabel.Anchor = AnchorStyles.Left;
        sizeLabel.AutoSize = true;
        sizeLabel.Location = new Point(0, 132);
        sizeLabel.Margin = new Padding(0, 0, 12, 0);
        sizeLabel.Name = "sizeLabel";
        sizeLabel.Size = new Size(27, 15);
        sizeLabel.TabIndex = 8;
        sizeLabel.Text = "Size";
        // 
        // sizeTextBox
        // 
        sizeTextBox.Dock = DockStyle.Fill;
        sizeTextBox.Location = new Point(120, 124);
        sizeTextBox.Margin = new Padding(0, 0, 0, 8);
        sizeTextBox.Name = "sizeTextBox";
        sizeTextBox.ReadOnly = true;
        sizeTextBox.Size = new Size(600, 23);
        sizeTextBox.TabIndex = 9;
        // 
        // createdLabel
        // 
        createdLabel.Anchor = AnchorStyles.Left;
        createdLabel.AutoSize = true;
        createdLabel.Location = new Point(0, 163);
        createdLabel.Margin = new Padding(0, 0, 12, 0);
        createdLabel.Name = "createdLabel";
        createdLabel.Size = new Size(48, 15);
        createdLabel.TabIndex = 10;
        createdLabel.Text = "Created";
        // 
        // createdTextBox
        // 
        createdTextBox.Dock = DockStyle.Fill;
        createdTextBox.Location = new Point(120, 155);
        createdTextBox.Margin = new Padding(0, 0, 0, 8);
        createdTextBox.Name = "createdTextBox";
        createdTextBox.ReadOnly = true;
        createdTextBox.Size = new Size(600, 23);
        createdTextBox.TabIndex = 11;
        // 
        // modifiedLabel
        // 
        modifiedLabel.Anchor = AnchorStyles.Left;
        modifiedLabel.AutoSize = true;
        modifiedLabel.Location = new Point(0, 194);
        modifiedLabel.Margin = new Padding(0, 0, 12, 0);
        modifiedLabel.Name = "modifiedLabel";
        modifiedLabel.Size = new Size(55, 15);
        modifiedLabel.TabIndex = 12;
        modifiedLabel.Text = "Modified";
        // 
        // modifiedTextBox
        // 
        modifiedTextBox.Dock = DockStyle.Fill;
        modifiedTextBox.Location = new Point(120, 186);
        modifiedTextBox.Margin = new Padding(0, 0, 0, 8);
        modifiedTextBox.Name = "modifiedTextBox";
        modifiedTextBox.ReadOnly = true;
        modifiedTextBox.Size = new Size(600, 23);
        modifiedTextBox.TabIndex = 13;
        // 
        // capabilitiesLabel
        // 
        capabilitiesLabel.Anchor = AnchorStyles.Left;
        capabilitiesLabel.AutoSize = true;
        capabilitiesLabel.Location = new Point(0, 310);
        capabilitiesLabel.Margin = new Padding(0, 0, 12, 0);
        capabilitiesLabel.Name = "capabilitiesLabel";
        capabilitiesLabel.Size = new Size(68, 15);
        capabilitiesLabel.TabIndex = 14;
        capabilitiesLabel.Text = "Capabilities";
        // 
        // capabilitiesTextBox
        // 
        capabilitiesTextBox.Dock = DockStyle.Fill;
        capabilitiesTextBox.Location = new Point(120, 217);
        capabilitiesTextBox.Margin = new Padding(0);
        capabilitiesTextBox.Multiline = true;
        capabilitiesTextBox.Name = "capabilitiesTextBox";
        capabilitiesTextBox.ReadOnly = true;
        capabilitiesTextBox.Size = new Size(600, 201);
        capabilitiesTextBox.TabIndex = 15;
        // 
        // permissionsTabPage
        // 
        permissionsTabPage.Controls.Add(permissionsTableLayoutPanel);
        permissionsTabPage.Location = new Point(4, 24);
        permissionsTabPage.Name = "permissionsTabPage";
        permissionsTabPage.Padding = new Padding(12);
        permissionsTabPage.Size = new Size(744, 442);
        permissionsTabPage.TabIndex = 1;
        permissionsTabPage.Text = "Permissions";
        permissionsTabPage.UseVisualStyleBackColor = true;
        // 
        // permissionsTableLayoutPanel
        // 
        permissionsTableLayoutPanel.ColumnCount = 1;
        permissionsTableLayoutPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        permissionsTableLayoutPanel.Controls.Add(permissionsInfoLabel, 0, 0);
        permissionsTableLayoutPanel.Controls.Add(permissionsListView, 0, 1);
        permissionsTableLayoutPanel.Controls.Add(permissionsButtonFlowLayoutPanel, 0, 2);
        permissionsTableLayoutPanel.Dock = DockStyle.Fill;
        permissionsTableLayoutPanel.Location = new Point(12, 12);
        permissionsTableLayoutPanel.Name = "permissionsTableLayoutPanel";
        permissionsTableLayoutPanel.RowCount = 3;
        permissionsTableLayoutPanel.RowStyles.Add(new RowStyle());
        permissionsTableLayoutPanel.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
        permissionsTableLayoutPanel.RowStyles.Add(new RowStyle());
        permissionsTableLayoutPanel.Size = new Size(720, 418);
        permissionsTableLayoutPanel.TabIndex = 0;
        // 
        // permissionsInfoLabel
        // 
        permissionsInfoLabel.AutoSize = true;
        permissionsInfoLabel.Dock = DockStyle.Fill;
        permissionsInfoLabel.Location = new Point(0, 0);
        permissionsInfoLabel.Margin = new Padding(0, 0, 0, 12);
        permissionsInfoLabel.Name = "permissionsInfoLabel";
        permissionsInfoLabel.Size = new Size(720, 15);
        permissionsInfoLabel.TabIndex = 0;
        permissionsInfoLabel.Text = "Direct and inherited permissions currently applied to this path.";
        // 
        // permissionsListView
        // 
        permissionsListView.Columns.AddRange(new ColumnHeader[] { userColumnHeader, userIdColumnHeader, rightsColumnHeader, sourceColumnHeader });
        permissionsListView.Dock = DockStyle.Fill;
        permissionsListView.FullRowSelect = true;
        permissionsListView.GridLines = true;
        permissionsListView.Location = new Point(0, 27);
        permissionsListView.Margin = new Padding(0, 0, 0, 12);
        permissionsListView.MultiSelect = false;
        permissionsListView.Name = "permissionsListView";
        permissionsListView.Size = new Size(720, 348);
        permissionsListView.TabIndex = 1;
        permissionsListView.UseCompatibleStateImageBehavior = false;
        permissionsListView.View = View.Details;
        // 
        // userColumnHeader
        // 
        userColumnHeader.Text = "User";
        userColumnHeader.Width = 180;
        // 
        // userIdColumnHeader
        // 
        userIdColumnHeader.Text = "User ID";
        userIdColumnHeader.Width = 200;
        // 
        // rightsColumnHeader
        // 
        rightsColumnHeader.Text = "Rights";
        rightsColumnHeader.Width = 190;
        // 
        // sourceColumnHeader
        // 
        sourceColumnHeader.Text = "Source";
        sourceColumnHeader.Width = 130;
        // 
        // permissionsButtonFlowLayoutPanel
        // 
        permissionsButtonFlowLayoutPanel.AutoSize = true;
        permissionsButtonFlowLayoutPanel.Controls.Add(refreshButton);
        permissionsButtonFlowLayoutPanel.Controls.Add(grantButton);
        permissionsButtonFlowLayoutPanel.Dock = DockStyle.Fill;
        permissionsButtonFlowLayoutPanel.FlowDirection = FlowDirection.RightToLeft;
        permissionsButtonFlowLayoutPanel.Location = new Point(0, 387);
        permissionsButtonFlowLayoutPanel.Margin = new Padding(0);
        permissionsButtonFlowLayoutPanel.Name = "permissionsButtonFlowLayoutPanel";
        permissionsButtonFlowLayoutPanel.Size = new Size(720, 31);
        permissionsButtonFlowLayoutPanel.TabIndex = 2;
        // 
        // refreshButton
        // 
        refreshButton.Location = new Point(627, 0);
        refreshButton.Margin = new Padding(0, 0, 8, 0);
        refreshButton.Name = "refreshButton";
        refreshButton.Size = new Size(85, 31);
        refreshButton.TabIndex = 0;
        refreshButton.Text = "Refresh";
        refreshButton.UseVisualStyleBackColor = true;
        refreshButton.Click += RefreshButton_Click;
        // 
        // grantButton
        // 
        grantButton.Location = new Point(542, 0);
        grantButton.Margin = new Padding(0);
        grantButton.Name = "grantButton";
        grantButton.Size = new Size(85, 31);
        grantButton.TabIndex = 1;
        grantButton.Text = "Grant...";
        grantButton.UseVisualStyleBackColor = true;
        grantButton.Click += GrantButton_Click;
        // 
        // footerFlowLayoutPanel
        // 
        footerFlowLayoutPanel.AutoSize = true;
        footerFlowLayoutPanel.Controls.Add(closeButton);
        footerFlowLayoutPanel.Dock = DockStyle.Fill;
        footerFlowLayoutPanel.FlowDirection = FlowDirection.RightToLeft;
        footerFlowLayoutPanel.Location = new Point(0, 486);
        footerFlowLayoutPanel.Margin = new Padding(0);
        footerFlowLayoutPanel.Name = "footerFlowLayoutPanel";
        footerFlowLayoutPanel.Size = new Size(752, 31);
        footerFlowLayoutPanel.TabIndex = 1;
        // 
        // closeButton
        // 
        closeButton.DialogResult = DialogResult.Cancel;
        closeButton.Location = new Point(667, 0);
        closeButton.Margin = new Padding(0);
        closeButton.Name = "closeButton";
        closeButton.Size = new Size(85, 31);
        closeButton.TabIndex = 0;
        closeButton.Text = "Close";
        closeButton.UseVisualStyleBackColor = true;
        // 
        // NodePropertiesDialog
        // 
        AutoScaleDimensions = new SizeF(7F, 15F);
        AutoScaleMode = AutoScaleMode.Font;
        CancelButton = closeButton;
        ClientSize = new Size(784, 549);
        Controls.Add(rootTableLayoutPanel);
        DoubleBuffered = true;
        Icon = (Icon)resources.GetObject("$this.Icon");
        MinimumSize = new Size(800, 588);
        Name = "NodePropertiesDialog";
        Padding = new Padding(16);
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        Text = "Properties";
        rootTableLayoutPanel.ResumeLayout(false);
        rootTableLayoutPanel.PerformLayout();
        detailsTabControl.ResumeLayout(false);
        generalTabPage.ResumeLayout(false);
        generalTableLayoutPanel.ResumeLayout(false);
        generalTableLayoutPanel.PerformLayout();
        permissionsTabPage.ResumeLayout(false);
        permissionsTableLayoutPanel.ResumeLayout(false);
        permissionsTableLayoutPanel.PerformLayout();
        permissionsButtonFlowLayoutPanel.ResumeLayout(false);
        footerFlowLayoutPanel.ResumeLayout(false);
        ResumeLayout(false);
    }
}
