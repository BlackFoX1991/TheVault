namespace TheVault.WinForms;

partial class VaultPathSelectionDialog
{
    private IContainer components = null!;
    private TableLayoutPanel rootTableLayoutPanel = null!;
    private Label infoLabel = null!;
    private ListView recentVaultsListView = null!;
    private ColumnHeader vaultPathColumnHeader = null!;
    private ColumnHeader keyPathColumnHeader = null!;
    private ColumnHeader lastOpenedColumnHeader = null!;
    private TableLayoutPanel footerTableLayoutPanel = null!;
    private Label hintLabel = null!;
    private FlowLayoutPanel buttonFlowLayoutPanel = null!;
    private Button useSelectedButton = null!;
    private Button browseFolderButton = null!;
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
        ComponentResourceManager resources = new ComponentResourceManager(typeof(VaultPathSelectionDialog));
        rootTableLayoutPanel = new TableLayoutPanel();
        infoLabel = new Label();
        recentVaultsListView = new ListView();
        vaultPathColumnHeader = new ColumnHeader();
        keyPathColumnHeader = new ColumnHeader();
        lastOpenedColumnHeader = new ColumnHeader();
        footerTableLayoutPanel = new TableLayoutPanel();
        hintLabel = new Label();
        buttonFlowLayoutPanel = new FlowLayoutPanel();
        useSelectedButton = new Button();
        browseFolderButton = new Button();
        cancelButton = new Button();
        rootTableLayoutPanel.SuspendLayout();
        footerTableLayoutPanel.SuspendLayout();
        buttonFlowLayoutPanel.SuspendLayout();
        SuspendLayout();
        // 
        // rootTableLayoutPanel
        // 
        rootTableLayoutPanel.ColumnCount = 1;
        rootTableLayoutPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        rootTableLayoutPanel.Controls.Add(infoLabel, 0, 0);
        rootTableLayoutPanel.Controls.Add(recentVaultsListView, 0, 1);
        rootTableLayoutPanel.Controls.Add(footerTableLayoutPanel, 0, 2);
        rootTableLayoutPanel.Dock = DockStyle.Fill;
        rootTableLayoutPanel.Location = new Point(16, 16);
        rootTableLayoutPanel.Margin = new Padding(0);
        rootTableLayoutPanel.Name = "rootTableLayoutPanel";
        rootTableLayoutPanel.RowCount = 3;
        rootTableLayoutPanel.RowStyles.Add(new RowStyle());
        rootTableLayoutPanel.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
        rootTableLayoutPanel.RowStyles.Add(new RowStyle());
        rootTableLayoutPanel.Size = new Size(852, 417);
        rootTableLayoutPanel.TabIndex = 0;
        // 
        // infoLabel
        // 
        infoLabel.AutoSize = true;
        infoLabel.Dock = DockStyle.Fill;
        infoLabel.Location = new Point(0, 0);
        infoLabel.Margin = new Padding(0, 0, 0, 12);
        infoLabel.Name = "infoLabel";
        infoLabel.Size = new Size(852, 15);
        infoLabel.TabIndex = 0;
        infoLabel.Text = "Select one of the recently opened vaults below or browse to another folder. Recent entries can also prefill the last used key file.";
        // 
        // recentVaultsListView
        // 
        recentVaultsListView.Columns.AddRange(new ColumnHeader[] { vaultPathColumnHeader, keyPathColumnHeader, lastOpenedColumnHeader });
        recentVaultsListView.Dock = DockStyle.Fill;
        recentVaultsListView.FullRowSelect = true;
        recentVaultsListView.GridLines = true;
        recentVaultsListView.Location = new Point(0, 27);
        recentVaultsListView.Margin = new Padding(0, 0, 0, 12);
        recentVaultsListView.MultiSelect = false;
        recentVaultsListView.Name = "recentVaultsListView";
        recentVaultsListView.Size = new Size(852, 347);
        recentVaultsListView.TabIndex = 1;
        recentVaultsListView.UseCompatibleStateImageBehavior = false;
        recentVaultsListView.View = View.Details;
        recentVaultsListView.ItemActivate += RecentVaultsListView_ItemActivate;
        recentVaultsListView.SelectedIndexChanged += RecentVaultsListView_SelectedIndexChanged;
        // 
        // vaultPathColumnHeader
        // 
        vaultPathColumnHeader.Text = "Vault Folder";
        vaultPathColumnHeader.Width = 360;
        // 
        // keyPathColumnHeader
        // 
        keyPathColumnHeader.Text = "Key File";
        keyPathColumnHeader.Width = 330;
        // 
        // lastOpenedColumnHeader
        // 
        lastOpenedColumnHeader.Text = "Last Opened";
        lastOpenedColumnHeader.Width = 140;
        // 
        // footerTableLayoutPanel
        // 
        footerTableLayoutPanel.ColumnCount = 2;
        footerTableLayoutPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        footerTableLayoutPanel.ColumnStyles.Add(new ColumnStyle());
        footerTableLayoutPanel.Controls.Add(hintLabel, 0, 0);
        footerTableLayoutPanel.Controls.Add(buttonFlowLayoutPanel, 1, 0);
        footerTableLayoutPanel.Dock = DockStyle.Fill;
        footerTableLayoutPanel.Location = new Point(0, 386);
        footerTableLayoutPanel.Margin = new Padding(0);
        footerTableLayoutPanel.Name = "footerTableLayoutPanel";
        footerTableLayoutPanel.RowCount = 1;
        footerTableLayoutPanel.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
        footerTableLayoutPanel.Size = new Size(852, 31);
        footerTableLayoutPanel.TabIndex = 2;
        // 
        // hintLabel
        // 
        hintLabel.Anchor = AnchorStyles.Left;
        hintLabel.AutoSize = true;
        hintLabel.Location = new Point(0, 8);
        hintLabel.Margin = new Padding(0);
        hintLabel.Name = "hintLabel";
        hintLabel.Size = new Size(206, 15);
        hintLabel.TabIndex = 0;
        hintLabel.Text = "Double-click a recent vault to reuse it.";
        // 
        // buttonFlowLayoutPanel
        // 
        buttonFlowLayoutPanel.AutoSize = true;
        buttonFlowLayoutPanel.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        buttonFlowLayoutPanel.Controls.Add(useSelectedButton);
        buttonFlowLayoutPanel.Controls.Add(browseFolderButton);
        buttonFlowLayoutPanel.Controls.Add(cancelButton);
        buttonFlowLayoutPanel.Dock = DockStyle.Fill;
        buttonFlowLayoutPanel.FlowDirection = FlowDirection.RightToLeft;
        buttonFlowLayoutPanel.Location = new Point(746, 0);
        buttonFlowLayoutPanel.Margin = new Padding(0);
        buttonFlowLayoutPanel.Name = "buttonFlowLayoutPanel";
        buttonFlowLayoutPanel.Size = new Size(106, 31);
        buttonFlowLayoutPanel.TabIndex = 1;
        // 
        // useSelectedButton
        // 
        useSelectedButton.Location = new Point(8, 0);
        useSelectedButton.Margin = new Padding(0, 0, 8, 0);
        useSelectedButton.Name = "useSelectedButton";
        useSelectedButton.Size = new Size(90, 31);
        useSelectedButton.TabIndex = 0;
        useSelectedButton.Text = "Use Selected";
        useSelectedButton.UseVisualStyleBackColor = true;
        useSelectedButton.Click += UseSelectedButton_Click;
        // 
        // browseFolderButton
        // 
        browseFolderButton.Location = new Point(0, 31);
        browseFolderButton.Margin = new Padding(0, 0, 8, 0);
        browseFolderButton.Name = "browseFolderButton";
        browseFolderButton.Size = new Size(98, 31);
        browseFolderButton.TabIndex = 1;
        browseFolderButton.Text = "Browse Folder...";
        browseFolderButton.UseVisualStyleBackColor = true;
        browseFolderButton.Click += BrowseFolderButton_Click;
        // 
        // cancelButton
        // 
        cancelButton.DialogResult = DialogResult.Cancel;
        cancelButton.Location = new Point(16, 62);
        cancelButton.Margin = new Padding(0);
        cancelButton.Name = "cancelButton";
        cancelButton.Size = new Size(90, 31);
        cancelButton.TabIndex = 2;
        cancelButton.Text = "Cancel";
        cancelButton.UseVisualStyleBackColor = true;
        // 
        // VaultPathSelectionDialog
        // 
        AcceptButton = useSelectedButton;
        AutoScaleDimensions = new SizeF(7F, 15F);
        AutoScaleMode = AutoScaleMode.Font;
        CancelButton = cancelButton;
        ClientSize = new Size(884, 449);
        Controls.Add(rootTableLayoutPanel);
        DoubleBuffered = true;
        Icon = (Icon)resources.GetObject("$this.Icon");
        MinimumSize = new Size(820, 420);
        Name = "VaultPathSelectionDialog";
        Padding = new Padding(16);
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        Text = "Select Vault Folder";
        rootTableLayoutPanel.ResumeLayout(false);
        rootTableLayoutPanel.PerformLayout();
        footerTableLayoutPanel.ResumeLayout(false);
        footerTableLayoutPanel.PerformLayout();
        buttonFlowLayoutPanel.ResumeLayout(false);
        ResumeLayout(false);
    }
}
