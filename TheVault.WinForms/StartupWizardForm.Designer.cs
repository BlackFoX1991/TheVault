namespace TheVault.WinForms;

partial class StartupWizardForm
{
    private IContainer components = null!;
    private TableLayoutPanel rootTableLayoutPanel = null!;
    private TableLayoutPanel headerTableLayoutPanel = null!;
    private Label titleLabel = null!;
    private Label subtitleLabel = null!;
    private Panel contentPanel = null!;
    private Panel welcomePanel = null!;
    private TableLayoutPanel welcomeTableLayoutPanel = null!;
    private Label welcomeInfoLabel = null!;
    private GroupBox modeGroupBox = null!;
    private TableLayoutPanel modeTableLayoutPanel = null!;
    private RadioButton createVaultRadioButton = null!;
    private RadioButton openVaultRadioButton = null!;
    private Panel connectionPanel = null!;
    private TableLayoutPanel connectionTableLayoutPanel = null!;
    private Label connectionInfoLabel = null!;
    private TableLayoutPanel connectionFormTableLayoutPanel = null!;
    private Label vaultPathLabel = null!;
    private TableLayoutPanel vaultPathTableLayoutPanel = null!;
    private TextBox vaultPathTextBox = null!;
    private Button browseVaultPathButton = null!;
    private Button recentVaultPathButton = null!;
    private Label vaultPasswordLabel = null!;
    private TextBox vaultPasswordTextBox = null!;
    private Label keyPathLabel = null!;
    private TableLayoutPanel keyPathTableLayoutPanel = null!;
    private TextBox keyPathTextBox = null!;
    private Button browseKeyPathButton = null!;
    private Label keyPasswordLabel = null!;
    private TextBox keyPasswordTextBox = null!;
    private CheckBox forceInitializeCheckBox = null!;
    private Label overwriteInfoLabel = null!;
    private Panel summaryPanel = null!;
    private TableLayoutPanel summaryTableLayoutPanel = null!;
    private Label summaryInfoLabel = null!;
    private TextBox summaryTextBox = null!;
    private TableLayoutPanel footerTableLayoutPanel = null!;
    private Label stepLabel = null!;
    private FlowLayoutPanel navigationFlowLayoutPanel = null!;
    private Button finishButton = null!;
    private Button nextButton = null!;
    private Button backButton = null!;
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
        ComponentResourceManager resources = new ComponentResourceManager(typeof(StartupWizardForm));
        rootTableLayoutPanel = new TableLayoutPanel();
        headerTableLayoutPanel = new TableLayoutPanel();
        titleLabel = new Label();
        subtitleLabel = new Label();
        contentPanel = new Panel();
        welcomePanel = new Panel();
        welcomeTableLayoutPanel = new TableLayoutPanel();
        welcomeInfoLabel = new Label();
        modeGroupBox = new GroupBox();
        modeTableLayoutPanel = new TableLayoutPanel();
        createVaultRadioButton = new RadioButton();
        openVaultRadioButton = new RadioButton();
        pictureBox1 = new PictureBox();
        connectionPanel = new Panel();
        connectionTableLayoutPanel = new TableLayoutPanel();
        connectionInfoLabel = new Label();
        connectionFormTableLayoutPanel = new TableLayoutPanel();
        vaultPathLabel = new Label();
        vaultPathTableLayoutPanel = new TableLayoutPanel();
        vaultPathTextBox = new TextBox();
        browseVaultPathButton = new Button();
        recentVaultPathButton = new Button();
        vaultPasswordLabel = new Label();
        vaultPasswordTextBox = new TextBox();
        keyPathLabel = new Label();
        keyPathTableLayoutPanel = new TableLayoutPanel();
        keyPathTextBox = new TextBox();
        browseKeyPathButton = new Button();
        keyPasswordLabel = new Label();
        keyPasswordTextBox = new TextBox();
        forceInitializeCheckBox = new CheckBox();
        overwriteInfoLabel = new Label();
        summaryPanel = new Panel();
        summaryTableLayoutPanel = new TableLayoutPanel();
        summaryInfoLabel = new Label();
        summaryTextBox = new TextBox();
        footerTableLayoutPanel = new TableLayoutPanel();
        stepLabel = new Label();
        navigationFlowLayoutPanel = new FlowLayoutPanel();
        finishButton = new Button();
        nextButton = new Button();
        backButton = new Button();
        cancelButton = new Button();
        rootTableLayoutPanel.SuspendLayout();
        headerTableLayoutPanel.SuspendLayout();
        contentPanel.SuspendLayout();
        welcomePanel.SuspendLayout();
        welcomeTableLayoutPanel.SuspendLayout();
        modeGroupBox.SuspendLayout();
        modeTableLayoutPanel.SuspendLayout();
        ((ISupportInitialize)pictureBox1).BeginInit();
        connectionPanel.SuspendLayout();
        connectionTableLayoutPanel.SuspendLayout();
        connectionFormTableLayoutPanel.SuspendLayout();
        vaultPathTableLayoutPanel.SuspendLayout();
        keyPathTableLayoutPanel.SuspendLayout();
        summaryPanel.SuspendLayout();
        summaryTableLayoutPanel.SuspendLayout();
        footerTableLayoutPanel.SuspendLayout();
        navigationFlowLayoutPanel.SuspendLayout();
        SuspendLayout();
        // 
        // rootTableLayoutPanel
        // 
        rootTableLayoutPanel.ColumnCount = 1;
        rootTableLayoutPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        rootTableLayoutPanel.Controls.Add(headerTableLayoutPanel, 0, 0);
        rootTableLayoutPanel.Controls.Add(contentPanel, 0, 1);
        rootTableLayoutPanel.Controls.Add(footerTableLayoutPanel, 0, 2);
        rootTableLayoutPanel.Dock = DockStyle.Fill;
        rootTableLayoutPanel.Location = new Point(16, 16);
        rootTableLayoutPanel.Margin = new Padding(0);
        rootTableLayoutPanel.Name = "rootTableLayoutPanel";
        rootTableLayoutPanel.RowCount = 3;
        rootTableLayoutPanel.RowStyles.Add(new RowStyle());
        rootTableLayoutPanel.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
        rootTableLayoutPanel.RowStyles.Add(new RowStyle());
        rootTableLayoutPanel.Size = new Size(712, 516);
        rootTableLayoutPanel.TabIndex = 0;
        // 
        // headerTableLayoutPanel
        // 
        headerTableLayoutPanel.ColumnCount = 1;
        headerTableLayoutPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        headerTableLayoutPanel.Controls.Add(titleLabel, 0, 0);
        headerTableLayoutPanel.Controls.Add(subtitleLabel, 0, 1);
        headerTableLayoutPanel.Dock = DockStyle.Fill;
        headerTableLayoutPanel.Location = new Point(0, 0);
        headerTableLayoutPanel.Margin = new Padding(0, 0, 0, 16);
        headerTableLayoutPanel.Name = "headerTableLayoutPanel";
        headerTableLayoutPanel.RowCount = 2;
        headerTableLayoutPanel.RowStyles.Add(new RowStyle());
        headerTableLayoutPanel.RowStyles.Add(new RowStyle());
        headerTableLayoutPanel.Size = new Size(712, 53);
        headerTableLayoutPanel.TabIndex = 0;
        // 
        // titleLabel
        // 
        titleLabel.AutoSize = true;
        titleLabel.Dock = DockStyle.Fill;
        titleLabel.Font = new Font("Segoe UI", 15F, FontStyle.Bold);
        titleLabel.Location = new Point(0, 0);
        titleLabel.Margin = new Padding(0, 0, 0, 8);
        titleLabel.Name = "titleLabel";
        titleLabel.Size = new Size(712, 28);
        titleLabel.TabIndex = 0;
        titleLabel.Text = "Welcome";
        // 
        // subtitleLabel
        // 
        subtitleLabel.AutoSize = true;
        subtitleLabel.Dock = DockStyle.Fill;
        subtitleLabel.Location = new Point(0, 36);
        subtitleLabel.Margin = new Padding(0);
        subtitleLabel.Name = "subtitleLabel";
        subtitleLabel.Size = new Size(712, 17);
        subtitleLabel.TabIndex = 1;
        subtitleLabel.Text = "Choose whether you want to create a new vault or open an existing one.";
        // 
        // contentPanel
        // 
        contentPanel.Controls.Add(welcomePanel);
        contentPanel.Controls.Add(connectionPanel);
        contentPanel.Controls.Add(summaryPanel);
        contentPanel.Dock = DockStyle.Fill;
        contentPanel.Location = new Point(0, 69);
        contentPanel.Margin = new Padding(0, 0, 0, 16);
        contentPanel.Name = "contentPanel";
        contentPanel.Size = new Size(712, 384);
        contentPanel.TabIndex = 1;
        // 
        // welcomePanel
        // 
        welcomePanel.Controls.Add(welcomeTableLayoutPanel);
        welcomePanel.Dock = DockStyle.Fill;
        welcomePanel.Location = new Point(0, 0);
        welcomePanel.Name = "welcomePanel";
        welcomePanel.Size = new Size(712, 384);
        welcomePanel.TabIndex = 0;
        // 
        // welcomeTableLayoutPanel
        // 
        welcomeTableLayoutPanel.ColumnCount = 2;
        welcomeTableLayoutPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 66.6666641F));
        welcomeTableLayoutPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.3333321F));
        welcomeTableLayoutPanel.Controls.Add(welcomeInfoLabel, 0, 0);
        welcomeTableLayoutPanel.Controls.Add(modeGroupBox, 0, 1);
        welcomeTableLayoutPanel.Controls.Add(pictureBox1, 1, 1);
        welcomeTableLayoutPanel.Dock = DockStyle.Fill;
        welcomeTableLayoutPanel.Location = new Point(0, 0);
        welcomeTableLayoutPanel.Name = "welcomeTableLayoutPanel";
        welcomeTableLayoutPanel.RowCount = 3;
        welcomeTableLayoutPanel.RowStyles.Add(new RowStyle());
        welcomeTableLayoutPanel.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
        welcomeTableLayoutPanel.RowStyles.Add(new RowStyle(SizeType.Absolute, 20F));
        welcomeTableLayoutPanel.Size = new Size(712, 384);
        welcomeTableLayoutPanel.TabIndex = 0;
        // 
        // welcomeInfoLabel
        // 
        welcomeInfoLabel.AutoSize = true;
        welcomeInfoLabel.Dock = DockStyle.Fill;
        welcomeInfoLabel.Location = new Point(0, 0);
        welcomeInfoLabel.Margin = new Padding(0, 0, 0, 16);
        welcomeInfoLabel.Name = "welcomeInfoLabel";
        welcomeInfoLabel.Size = new Size(474, 30);
        welcomeInfoLabel.TabIndex = 0;
        welcomeInfoLabel.Text = "This wizard collects the vault details first. When it finishes, the main window opens with the tree view, file list and vault actions.";
        // 
        // modeGroupBox
        // 
        modeGroupBox.Controls.Add(modeTableLayoutPanel);
        modeGroupBox.Dock = DockStyle.Top;
        modeGroupBox.Location = new Point(0, 46);
        modeGroupBox.Margin = new Padding(0);
        modeGroupBox.Name = "modeGroupBox";
        modeGroupBox.Padding = new Padding(16, 14, 16, 16);
        modeGroupBox.Size = new Size(474, 138);
        modeGroupBox.TabIndex = 1;
        modeGroupBox.TabStop = false;
        modeGroupBox.Text = "Vault mode";
        // 
        // modeTableLayoutPanel
        // 
        modeTableLayoutPanel.ColumnCount = 1;
        modeTableLayoutPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        modeTableLayoutPanel.Controls.Add(createVaultRadioButton, 0, 0);
        modeTableLayoutPanel.Controls.Add(openVaultRadioButton, 0, 1);
        modeTableLayoutPanel.Dock = DockStyle.Fill;
        modeTableLayoutPanel.Location = new Point(16, 30);
        modeTableLayoutPanel.Name = "modeTableLayoutPanel";
        modeTableLayoutPanel.RowCount = 2;
        modeTableLayoutPanel.RowStyles.Add(new RowStyle());
        modeTableLayoutPanel.RowStyles.Add(new RowStyle());
        modeTableLayoutPanel.Size = new Size(442, 92);
        modeTableLayoutPanel.TabIndex = 0;
        // 
        // createVaultRadioButton
        // 
        createVaultRadioButton.AutoSize = true;
        createVaultRadioButton.Checked = true;
        createVaultRadioButton.Location = new Point(0, 0);
        createVaultRadioButton.Margin = new Padding(0, 0, 0, 12);
        createVaultRadioButton.Name = "createVaultRadioButton";
        createVaultRadioButton.Size = new Size(243, 19);
        createVaultRadioButton.TabIndex = 0;
        createVaultRadioButton.TabStop = true;
        createVaultRadioButton.Text = "Create a new vault and owner key session";
        createVaultRadioButton.UseVisualStyleBackColor = true;
        createVaultRadioButton.CheckedChanged += CreateVaultRadioButton_CheckedChanged;
        // 
        // openVaultRadioButton
        // 
        openVaultRadioButton.AutoSize = true;
        openVaultRadioButton.Location = new Point(0, 31);
        openVaultRadioButton.Margin = new Padding(0);
        openVaultRadioButton.Name = "openVaultRadioButton";
        openVaultRadioButton.Size = new Size(206, 19);
        openVaultRadioButton.TabIndex = 1;
        openVaultRadioButton.Text = "Open an existing vault connection";
        openVaultRadioButton.UseVisualStyleBackColor = true;
        openVaultRadioButton.CheckedChanged += OpenVaultRadioButton_CheckedChanged;
        // 
        // pictureBox1
        // 
        pictureBox1.Image = (Image)resources.GetObject("pictureBox1.Image");
        pictureBox1.Location = new Point(477, 49);
        pictureBox1.Name = "pictureBox1";
        pictureBox1.Size = new Size(232, 202);
        pictureBox1.SizeMode = PictureBoxSizeMode.StretchImage;
        pictureBox1.TabIndex = 2;
        pictureBox1.TabStop = false;
        // 
        // connectionPanel
        // 
        connectionPanel.Controls.Add(connectionTableLayoutPanel);
        connectionPanel.Dock = DockStyle.Fill;
        connectionPanel.Location = new Point(0, 0);
        connectionPanel.Name = "connectionPanel";
        connectionPanel.Size = new Size(712, 384);
        connectionPanel.TabIndex = 1;
        // 
        // connectionTableLayoutPanel
        // 
        connectionTableLayoutPanel.ColumnCount = 1;
        connectionTableLayoutPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        connectionTableLayoutPanel.Controls.Add(connectionInfoLabel, 0, 0);
        connectionTableLayoutPanel.Controls.Add(connectionFormTableLayoutPanel, 0, 1);
        connectionTableLayoutPanel.Dock = DockStyle.Fill;
        connectionTableLayoutPanel.Location = new Point(0, 0);
        connectionTableLayoutPanel.Name = "connectionTableLayoutPanel";
        connectionTableLayoutPanel.RowCount = 2;
        connectionTableLayoutPanel.RowStyles.Add(new RowStyle());
        connectionTableLayoutPanel.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
        connectionTableLayoutPanel.Size = new Size(712, 384);
        connectionTableLayoutPanel.TabIndex = 0;
        // 
        // connectionInfoLabel
        // 
        connectionInfoLabel.AutoSize = true;
        connectionInfoLabel.Dock = DockStyle.Fill;
        connectionInfoLabel.Location = new Point(0, 0);
        connectionInfoLabel.Margin = new Padding(0, 0, 0, 16);
        connectionInfoLabel.Name = "connectionInfoLabel";
        connectionInfoLabel.Size = new Size(712, 15);
        connectionInfoLabel.TabIndex = 0;
        connectionInfoLabel.Text = "Enter the vault location and the passwords that should be used for this session.";
        // 
        // connectionFormTableLayoutPanel
        // 
        connectionFormTableLayoutPanel.ColumnCount = 2;
        connectionFormTableLayoutPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 150F));
        connectionFormTableLayoutPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        connectionFormTableLayoutPanel.Controls.Add(vaultPathLabel, 0, 0);
        connectionFormTableLayoutPanel.Controls.Add(vaultPathTableLayoutPanel, 1, 0);
        connectionFormTableLayoutPanel.Controls.Add(vaultPasswordLabel, 0, 1);
        connectionFormTableLayoutPanel.Controls.Add(vaultPasswordTextBox, 1, 1);
        connectionFormTableLayoutPanel.Controls.Add(keyPathLabel, 0, 2);
        connectionFormTableLayoutPanel.Controls.Add(keyPathTableLayoutPanel, 1, 2);
        connectionFormTableLayoutPanel.Controls.Add(keyPasswordLabel, 0, 3);
        connectionFormTableLayoutPanel.Controls.Add(keyPasswordTextBox, 1, 3);
        connectionFormTableLayoutPanel.Controls.Add(forceInitializeCheckBox, 1, 4);
        connectionFormTableLayoutPanel.Controls.Add(overwriteInfoLabel, 1, 5);
        connectionFormTableLayoutPanel.Dock = DockStyle.Top;
        connectionFormTableLayoutPanel.Location = new Point(0, 31);
        connectionFormTableLayoutPanel.Margin = new Padding(0);
        connectionFormTableLayoutPanel.Name = "connectionFormTableLayoutPanel";
        connectionFormTableLayoutPanel.RowCount = 6;
        connectionFormTableLayoutPanel.RowStyles.Add(new RowStyle());
        connectionFormTableLayoutPanel.RowStyles.Add(new RowStyle());
        connectionFormTableLayoutPanel.RowStyles.Add(new RowStyle());
        connectionFormTableLayoutPanel.RowStyles.Add(new RowStyle());
        connectionFormTableLayoutPanel.RowStyles.Add(new RowStyle());
        connectionFormTableLayoutPanel.RowStyles.Add(new RowStyle());
        connectionFormTableLayoutPanel.Size = new Size(712, 220);
        connectionFormTableLayoutPanel.TabIndex = 1;
        // 
        // vaultPathLabel
        // 
        vaultPathLabel.Anchor = AnchorStyles.Left;
        vaultPathLabel.AutoSize = true;
        vaultPathLabel.Location = new Point(0, 16);
        vaultPathLabel.Margin = new Padding(0, 0, 12, 0);
        vaultPathLabel.Name = "vaultPathLabel";
        vaultPathLabel.Size = new Size(67, 15);
        vaultPathLabel.TabIndex = 0;
        vaultPathLabel.Text = "Vault folder";
        // 
        // vaultPathTableLayoutPanel
        // 
        vaultPathTableLayoutPanel.ColumnCount = 3;
        vaultPathTableLayoutPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        vaultPathTableLayoutPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 110F));
        vaultPathTableLayoutPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 110F));
        vaultPathTableLayoutPanel.Controls.Add(vaultPathTextBox, 0, 0);
        vaultPathTableLayoutPanel.Controls.Add(browseVaultPathButton, 1, 0);
        vaultPathTableLayoutPanel.Controls.Add(recentVaultPathButton, 2, 0);
        vaultPathTableLayoutPanel.Dock = DockStyle.Fill;
        vaultPathTableLayoutPanel.Location = new Point(150, 0);
        vaultPathTableLayoutPanel.Margin = new Padding(0, 0, 0, 12);
        vaultPathTableLayoutPanel.Name = "vaultPathTableLayoutPanel";
        vaultPathTableLayoutPanel.RowCount = 1;
        vaultPathTableLayoutPanel.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
        vaultPathTableLayoutPanel.Size = new Size(562, 35);
        vaultPathTableLayoutPanel.TabIndex = 1;
        // 
        // vaultPathTextBox
        // 
        vaultPathTextBox.Dock = DockStyle.Fill;
        vaultPathTextBox.Location = new Point(0, 0);
        vaultPathTextBox.Margin = new Padding(0, 0, 8, 0);
        vaultPathTextBox.Name = "vaultPathTextBox";
        vaultPathTextBox.Size = new Size(334, 23);
        vaultPathTextBox.TabIndex = 0;
        // 
        // browseVaultPathButton
        // 
        browseVaultPathButton.Location = new Point(342, 0);
        browseVaultPathButton.Margin = new Padding(0, 0, 8, 0);
        browseVaultPathButton.Name = "browseVaultPathButton";
        browseVaultPathButton.Size = new Size(102, 31);
        browseVaultPathButton.TabIndex = 1;
        browseVaultPathButton.Text = "Browse...";
        browseVaultPathButton.UseVisualStyleBackColor = true;
        browseVaultPathButton.Click += BrowseVaultPathButton_Click;
        // 
        // recentVaultPathButton
        // 
        recentVaultPathButton.Location = new Point(452, 0);
        recentVaultPathButton.Margin = new Padding(0);
        recentVaultPathButton.Name = "recentVaultPathButton";
        recentVaultPathButton.Size = new Size(110, 31);
        recentVaultPathButton.TabIndex = 2;
        recentVaultPathButton.Text = "Recent...";
        recentVaultPathButton.UseVisualStyleBackColor = true;
        recentVaultPathButton.Click += RecentVaultPathButton_Click;
        // 
        // vaultPasswordLabel
        // 
        vaultPasswordLabel.Anchor = AnchorStyles.Left;
        vaultPasswordLabel.AutoSize = true;
        vaultPasswordLabel.Location = new Point(0, 57);
        vaultPasswordLabel.Margin = new Padding(0, 0, 12, 0);
        vaultPasswordLabel.Name = "vaultPasswordLabel";
        vaultPasswordLabel.Size = new Size(86, 15);
        vaultPasswordLabel.TabIndex = 2;
        vaultPasswordLabel.Text = "Vault password";
        // 
        // vaultPasswordTextBox
        // 
        vaultPasswordTextBox.Dock = DockStyle.Fill;
        vaultPasswordTextBox.Location = new Point(150, 47);
        vaultPasswordTextBox.Margin = new Padding(0, 0, 0, 12);
        vaultPasswordTextBox.Name = "vaultPasswordTextBox";
        vaultPasswordTextBox.Size = new Size(562, 23);
        vaultPasswordTextBox.TabIndex = 3;
        vaultPasswordTextBox.UseSystemPasswordChar = true;
        // 
        // keyPathLabel
        // 
        keyPathLabel.Anchor = AnchorStyles.Left;
        keyPathLabel.AutoSize = true;
        keyPathLabel.Location = new Point(0, 98);
        keyPathLabel.Margin = new Padding(0, 0, 12, 0);
        keyPathLabel.Name = "keyPathLabel";
        keyPathLabel.Size = new Size(100, 15);
        keyPathLabel.TabIndex = 4;
        keyPathLabel.Text = "Key file (optional)";
        // 
        // keyPathTableLayoutPanel
        // 
        keyPathTableLayoutPanel.ColumnCount = 2;
        keyPathTableLayoutPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        keyPathTableLayoutPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 110F));
        keyPathTableLayoutPanel.Controls.Add(keyPathTextBox, 0, 0);
        keyPathTableLayoutPanel.Controls.Add(browseKeyPathButton, 1, 0);
        keyPathTableLayoutPanel.Dock = DockStyle.Fill;
        keyPathTableLayoutPanel.Location = new Point(150, 82);
        keyPathTableLayoutPanel.Margin = new Padding(0, 0, 0, 12);
        keyPathTableLayoutPanel.Name = "keyPathTableLayoutPanel";
        keyPathTableLayoutPanel.RowCount = 1;
        keyPathTableLayoutPanel.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
        keyPathTableLayoutPanel.Size = new Size(562, 35);
        keyPathTableLayoutPanel.TabIndex = 5;
        // 
        // keyPathTextBox
        // 
        keyPathTextBox.Dock = DockStyle.Fill;
        keyPathTextBox.Location = new Point(0, 0);
        keyPathTextBox.Margin = new Padding(0, 0, 8, 0);
        keyPathTextBox.Name = "keyPathTextBox";
        keyPathTextBox.Size = new Size(444, 23);
        keyPathTextBox.TabIndex = 0;
        // 
        // browseKeyPathButton
        // 
        browseKeyPathButton.Location = new Point(452, 0);
        browseKeyPathButton.Margin = new Padding(0);
        browseKeyPathButton.Name = "browseKeyPathButton";
        browseKeyPathButton.Size = new Size(110, 31);
        browseKeyPathButton.TabIndex = 1;
        browseKeyPathButton.Text = "Browse...";
        browseKeyPathButton.UseVisualStyleBackColor = true;
        browseKeyPathButton.Click += BrowseKeyPathButton_Click;
        // 
        // keyPasswordLabel
        // 
        keyPasswordLabel.Anchor = AnchorStyles.Left;
        keyPasswordLabel.AutoSize = true;
        keyPasswordLabel.Location = new Point(0, 139);
        keyPasswordLabel.Margin = new Padding(0, 0, 12, 0);
        keyPasswordLabel.Name = "keyPasswordLabel";
        keyPasswordLabel.Size = new Size(111, 15);
        keyPasswordLabel.TabIndex = 6;
        keyPasswordLabel.Text = "Key password (opt.)";
        // 
        // keyPasswordTextBox
        // 
        keyPasswordTextBox.Dock = DockStyle.Fill;
        keyPasswordTextBox.Location = new Point(150, 129);
        keyPasswordTextBox.Margin = new Padding(0, 0, 0, 12);
        keyPasswordTextBox.Name = "keyPasswordTextBox";
        keyPasswordTextBox.Size = new Size(562, 23);
        keyPasswordTextBox.TabIndex = 7;
        keyPasswordTextBox.UseSystemPasswordChar = true;
        // 
        // forceInitializeCheckBox
        // 
        forceInitializeCheckBox.AutoSize = true;
        forceInitializeCheckBox.Location = new Point(150, 164);
        forceInitializeCheckBox.Margin = new Padding(0, 0, 0, 8);
        forceInitializeCheckBox.Name = "forceInitializeCheckBox";
        forceInitializeCheckBox.Size = new Size(255, 19);
        forceInitializeCheckBox.TabIndex = 8;
        forceInitializeCheckBox.Text = "Overwrite existing vault metadata if needed";
        forceInitializeCheckBox.UseVisualStyleBackColor = true;
        // 
        // overwriteInfoLabel
        // 
        overwriteInfoLabel.AutoSize = true;
        overwriteInfoLabel.Dock = DockStyle.Fill;
        overwriteInfoLabel.ForeColor = SystemColors.GrayText;
        overwriteInfoLabel.Location = new Point(150, 191);
        overwriteInfoLabel.Margin = new Padding(0);
        overwriteInfoLabel.Name = "overwriteInfoLabel";
        overwriteInfoLabel.Size = new Size(562, 29);
        overwriteInfoLabel.TabIndex = 9;
        overwriteInfoLabel.Text = "Use this only when you intentionally want to reuse the folder and replace the vault metadata.";
        // 
        // summaryPanel
        // 
        summaryPanel.Controls.Add(summaryTableLayoutPanel);
        summaryPanel.Dock = DockStyle.Fill;
        summaryPanel.Location = new Point(0, 0);
        summaryPanel.Name = "summaryPanel";
        summaryPanel.Size = new Size(712, 384);
        summaryPanel.TabIndex = 2;
        // 
        // summaryTableLayoutPanel
        // 
        summaryTableLayoutPanel.ColumnCount = 1;
        summaryTableLayoutPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        summaryTableLayoutPanel.Controls.Add(summaryInfoLabel, 0, 0);
        summaryTableLayoutPanel.Controls.Add(summaryTextBox, 0, 1);
        summaryTableLayoutPanel.Dock = DockStyle.Fill;
        summaryTableLayoutPanel.Location = new Point(0, 0);
        summaryTableLayoutPanel.Name = "summaryTableLayoutPanel";
        summaryTableLayoutPanel.RowCount = 2;
        summaryTableLayoutPanel.RowStyles.Add(new RowStyle());
        summaryTableLayoutPanel.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
        summaryTableLayoutPanel.Size = new Size(712, 384);
        summaryTableLayoutPanel.TabIndex = 0;
        // 
        // summaryInfoLabel
        // 
        summaryInfoLabel.AutoSize = true;
        summaryInfoLabel.Dock = DockStyle.Fill;
        summaryInfoLabel.Location = new Point(0, 0);
        summaryInfoLabel.Margin = new Padding(0, 0, 0, 16);
        summaryInfoLabel.Name = "summaryInfoLabel";
        summaryInfoLabel.Size = new Size(712, 15);
        summaryInfoLabel.TabIndex = 0;
        summaryInfoLabel.Text = "Review the collected settings. When you finish, the wizard validates the vault session and opens the main window.";
        // 
        // summaryTextBox
        // 
        summaryTextBox.Dock = DockStyle.Fill;
        summaryTextBox.Location = new Point(0, 31);
        summaryTextBox.Margin = new Padding(0);
        summaryTextBox.Multiline = true;
        summaryTextBox.Name = "summaryTextBox";
        summaryTextBox.ReadOnly = true;
        summaryTextBox.ScrollBars = ScrollBars.Vertical;
        summaryTextBox.Size = new Size(712, 353);
        summaryTextBox.TabIndex = 1;
        // 
        // footerTableLayoutPanel
        // 
        footerTableLayoutPanel.ColumnCount = 2;
        footerTableLayoutPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        footerTableLayoutPanel.ColumnStyles.Add(new ColumnStyle());
        footerTableLayoutPanel.Controls.Add(stepLabel, 0, 0);
        footerTableLayoutPanel.Controls.Add(navigationFlowLayoutPanel, 1, 0);
        footerTableLayoutPanel.Dock = DockStyle.Fill;
        footerTableLayoutPanel.Location = new Point(0, 469);
        footerTableLayoutPanel.Margin = new Padding(0);
        footerTableLayoutPanel.Name = "footerTableLayoutPanel";
        footerTableLayoutPanel.RowCount = 1;
        footerTableLayoutPanel.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
        footerTableLayoutPanel.Size = new Size(712, 47);
        footerTableLayoutPanel.TabIndex = 2;
        // 
        // stepLabel
        // 
        stepLabel.Anchor = AnchorStyles.Left;
        stepLabel.AutoSize = true;
        stepLabel.Location = new Point(0, 16);
        stepLabel.Margin = new Padding(0);
        stepLabel.Name = "stepLabel";
        stepLabel.Size = new Size(62, 15);
        stepLabel.TabIndex = 0;
        stepLabel.Text = "Step 1 of 3";
        // 
        // navigationFlowLayoutPanel
        // 
        navigationFlowLayoutPanel.AutoSize = true;
        navigationFlowLayoutPanel.Controls.Add(finishButton);
        navigationFlowLayoutPanel.Controls.Add(nextButton);
        navigationFlowLayoutPanel.Controls.Add(backButton);
        navigationFlowLayoutPanel.Controls.Add(cancelButton);
        navigationFlowLayoutPanel.Dock = DockStyle.Fill;
        navigationFlowLayoutPanel.FlowDirection = FlowDirection.RightToLeft;
        navigationFlowLayoutPanel.Location = new Point(614, 8);
        navigationFlowLayoutPanel.Margin = new Padding(0, 8, 0, 8);
        navigationFlowLayoutPanel.Name = "navigationFlowLayoutPanel";
        navigationFlowLayoutPanel.Size = new Size(98, 31);
        navigationFlowLayoutPanel.TabIndex = 1;
        // 
        // finishButton
        // 
        finishButton.Location = new Point(5, 0);
        finishButton.Margin = new Padding(0, 0, 8, 0);
        finishButton.Name = "finishButton";
        finishButton.Size = new Size(85, 31);
        finishButton.TabIndex = 0;
        finishButton.Text = "Finish";
        finishButton.UseVisualStyleBackColor = true;
        finishButton.Click += FinishButton_Click;
        // 
        // nextButton
        // 
        nextButton.Location = new Point(5, 31);
        nextButton.Margin = new Padding(0, 0, 8, 0);
        nextButton.Name = "nextButton";
        nextButton.Size = new Size(85, 31);
        nextButton.TabIndex = 1;
        nextButton.Text = "Next >";
        nextButton.UseVisualStyleBackColor = true;
        nextButton.Click += NextButton_Click;
        // 
        // backButton
        // 
        backButton.Location = new Point(5, 62);
        backButton.Margin = new Padding(0, 0, 8, 0);
        backButton.Name = "backButton";
        backButton.Size = new Size(85, 31);
        backButton.TabIndex = 2;
        backButton.Text = "< Back";
        backButton.UseVisualStyleBackColor = true;
        backButton.Click += BackButton_Click;
        // 
        // cancelButton
        // 
        cancelButton.DialogResult = DialogResult.Cancel;
        cancelButton.Location = new Point(0, 93);
        cancelButton.Margin = new Padding(0);
        cancelButton.Name = "cancelButton";
        cancelButton.Size = new Size(98, 31);
        cancelButton.TabIndex = 3;
        cancelButton.Text = "Cancel";
        cancelButton.UseVisualStyleBackColor = true;
        // 
        // StartupWizardForm
        // 
        AutoScaleDimensions = new SizeF(7F, 15F);
        AutoScaleMode = AutoScaleMode.Font;
        BackColor = Color.White;
        CancelButton = cancelButton;
        ClientSize = new Size(744, 548);
        Controls.Add(rootTableLayoutPanel);
        DoubleBuffered = true;
        Icon = (Icon)resources.GetObject("$this.Icon");
        MinimumSize = new Size(760, 587);
        Name = "StartupWizardForm";
        Padding = new Padding(16);
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterScreen;
        Text = "TheVault Setup Wizard";
        rootTableLayoutPanel.ResumeLayout(false);
        headerTableLayoutPanel.ResumeLayout(false);
        headerTableLayoutPanel.PerformLayout();
        contentPanel.ResumeLayout(false);
        welcomePanel.ResumeLayout(false);
        welcomeTableLayoutPanel.ResumeLayout(false);
        welcomeTableLayoutPanel.PerformLayout();
        modeGroupBox.ResumeLayout(false);
        modeTableLayoutPanel.ResumeLayout(false);
        modeTableLayoutPanel.PerformLayout();
        ((ISupportInitialize)pictureBox1).EndInit();
        connectionPanel.ResumeLayout(false);
        connectionTableLayoutPanel.ResumeLayout(false);
        connectionTableLayoutPanel.PerformLayout();
        connectionFormTableLayoutPanel.ResumeLayout(false);
        connectionFormTableLayoutPanel.PerformLayout();
        vaultPathTableLayoutPanel.ResumeLayout(false);
        vaultPathTableLayoutPanel.PerformLayout();
        keyPathTableLayoutPanel.ResumeLayout(false);
        keyPathTableLayoutPanel.PerformLayout();
        summaryPanel.ResumeLayout(false);
        summaryTableLayoutPanel.ResumeLayout(false);
        summaryTableLayoutPanel.PerformLayout();
        footerTableLayoutPanel.ResumeLayout(false);
        footerTableLayoutPanel.PerformLayout();
        navigationFlowLayoutPanel.ResumeLayout(false);
        ResumeLayout(false);
    }

    private PictureBox pictureBox1;
}
