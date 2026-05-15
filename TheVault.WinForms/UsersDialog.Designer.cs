namespace TheVault.WinForms;

partial class UsersDialog
{
    private IContainer components = null!;
    private TableLayoutPanel rootTableLayoutPanel = null!;
    private Label infoLabel = null!;
    private ListView usersListView = null!;
    private ColumnHeader nameColumnHeader = null!;
    private ColumnHeader idColumnHeader = null!;
    private TableLayoutPanel footerTableLayoutPanel = null!;
    private Label countLabel = null!;
    private FlowLayoutPanel buttonFlowLayoutPanel = null!;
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
        ComponentResourceManager resources = new ComponentResourceManager(typeof(UsersDialog));
        rootTableLayoutPanel = new TableLayoutPanel();
        infoLabel = new Label();
        usersListView = new ListView();
        nameColumnHeader = new ColumnHeader();
        idColumnHeader = new ColumnHeader();
        footerTableLayoutPanel = new TableLayoutPanel();
        countLabel = new Label();
        buttonFlowLayoutPanel = new FlowLayoutPanel();
        closeButton = new Button();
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
        rootTableLayoutPanel.Controls.Add(usersListView, 0, 1);
        rootTableLayoutPanel.Controls.Add(footerTableLayoutPanel, 0, 2);
        rootTableLayoutPanel.Dock = DockStyle.Fill;
        rootTableLayoutPanel.Location = new Point(16, 16);
        rootTableLayoutPanel.Margin = new Padding(0);
        rootTableLayoutPanel.Name = "rootTableLayoutPanel";
        rootTableLayoutPanel.RowCount = 3;
        rootTableLayoutPanel.RowStyles.Add(new RowStyle());
        rootTableLayoutPanel.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
        rootTableLayoutPanel.RowStyles.Add(new RowStyle());
        rootTableLayoutPanel.Size = new Size(592, 417);
        rootTableLayoutPanel.TabIndex = 0;
        // 
        // infoLabel
        // 
        infoLabel.AutoSize = true;
        infoLabel.Dock = DockStyle.Fill;
        infoLabel.Location = new Point(0, 0);
        infoLabel.Margin = new Padding(0, 0, 0, 12);
        infoLabel.Name = "infoLabel";
        infoLabel.Size = new Size(592, 15);
        infoLabel.TabIndex = 0;
        infoLabel.Text = "Users currently known to the selected vault.";
        // 
        // usersListView
        // 
        usersListView.Columns.AddRange(new ColumnHeader[] { nameColumnHeader, idColumnHeader });
        usersListView.Dock = DockStyle.Fill;
        usersListView.FullRowSelect = true;
        usersListView.GridLines = true;
        usersListView.Location = new Point(0, 27);
        usersListView.Margin = new Padding(0, 0, 0, 12);
        usersListView.MultiSelect = false;
        usersListView.Name = "usersListView";
        usersListView.Size = new Size(592, 347);
        usersListView.TabIndex = 1;
        usersListView.UseCompatibleStateImageBehavior = false;
        usersListView.View = View.Details;
        // 
        // nameColumnHeader
        // 
        nameColumnHeader.Text = "Name";
        nameColumnHeader.Width = 220;
        // 
        // idColumnHeader
        // 
        idColumnHeader.Text = "User ID";
        idColumnHeader.Width = 340;
        // 
        // footerTableLayoutPanel
        // 
        footerTableLayoutPanel.ColumnCount = 2;
        footerTableLayoutPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        footerTableLayoutPanel.ColumnStyles.Add(new ColumnStyle());
        footerTableLayoutPanel.Controls.Add(countLabel, 0, 0);
        footerTableLayoutPanel.Controls.Add(buttonFlowLayoutPanel, 1, 0);
        footerTableLayoutPanel.Dock = DockStyle.Fill;
        footerTableLayoutPanel.Location = new Point(0, 386);
        footerTableLayoutPanel.Margin = new Padding(0);
        footerTableLayoutPanel.Name = "footerTableLayoutPanel";
        footerTableLayoutPanel.RowCount = 1;
        footerTableLayoutPanel.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
        footerTableLayoutPanel.Size = new Size(592, 31);
        footerTableLayoutPanel.TabIndex = 2;
        // 
        // countLabel
        // 
        countLabel.Anchor = AnchorStyles.Left;
        countLabel.AutoSize = true;
        countLabel.Location = new Point(0, 8);
        countLabel.Margin = new Padding(0);
        countLabel.Name = "countLabel";
        countLabel.Size = new Size(86, 15);
        countLabel.TabIndex = 0;
        countLabel.Text = "Known users: 0";
        // 
        // buttonFlowLayoutPanel
        // 
        buttonFlowLayoutPanel.AutoSize = true;
        buttonFlowLayoutPanel.Controls.Add(closeButton);
        buttonFlowLayoutPanel.Dock = DockStyle.Fill;
        buttonFlowLayoutPanel.FlowDirection = FlowDirection.RightToLeft;
        buttonFlowLayoutPanel.Location = new Point(507, 0);
        buttonFlowLayoutPanel.Margin = new Padding(0);
        buttonFlowLayoutPanel.Name = "buttonFlowLayoutPanel";
        buttonFlowLayoutPanel.Size = new Size(85, 31);
        buttonFlowLayoutPanel.TabIndex = 1;
        // 
        // closeButton
        // 
        closeButton.DialogResult = DialogResult.Cancel;
        closeButton.Location = new Point(0, 0);
        closeButton.Margin = new Padding(0);
        closeButton.Name = "closeButton";
        closeButton.Size = new Size(85, 31);
        closeButton.TabIndex = 0;
        closeButton.Text = "Close";
        closeButton.UseVisualStyleBackColor = true;
        // 
        // UsersDialog
        // 
        AutoScaleDimensions = new SizeF(7F, 15F);
        AutoScaleMode = AutoScaleMode.Font;
        CancelButton = closeButton;
        ClientSize = new Size(624, 449);
        Controls.Add(rootTableLayoutPanel);
        DoubleBuffered = true;
        Icon = (Icon)resources.GetObject("$this.Icon");
        MinimumSize = new Size(640, 488);
        Name = "UsersDialog";
        Padding = new Padding(16);
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        Text = "Known Users";
        rootTableLayoutPanel.ResumeLayout(false);
        rootTableLayoutPanel.PerformLayout();
        footerTableLayoutPanel.ResumeLayout(false);
        footerTableLayoutPanel.PerformLayout();
        buttonFlowLayoutPanel.ResumeLayout(false);
        ResumeLayout(false);
    }
}
