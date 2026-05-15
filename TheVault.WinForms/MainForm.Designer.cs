namespace TheVault.WinForms;

partial class MainForm
{
    private IContainer components = null!;
    private MenuStrip mainMenuStrip = null!;
    private ToolStripMenuItem sessionToolStripMenuItem = null!;
    private ToolStripMenuItem connectToolStripMenuItem = null!;
    private ToolStripMenuItem sessionInfoToolStripMenuItem = null!;
    private ToolStripMenuItem usersToolStripMenuItem = null!;
    private ToolStripSeparator sessionMenuToolStripSeparator = null!;
    private ToolStripMenuItem keyToolsToolStripMenuItem = null!;
    private ToolStripMenuItem generateKeyToolStripMenuItem = null!;
    private ToolStripMenuItem protectKeyToolStripMenuItem = null!;
    private ToolStripMenuItem exportPublicKeyToolStripMenuItem = null!;
    private ToolStripMenuItem exitToolStripMenuItem = null!;
    private ToolStripMenuItem vaultToolStripMenuItem = null!;
    private ToolStripMenuItem refreshToolStripMenuItem = null!;
    private ToolStripMenuItem upToolStripMenuItem = null!;
    private ToolStripSeparator vaultMenuToolStripSeparator1 = null!;
    private ToolStripMenuItem newFolderToolStripMenuItem = null!;
    private ToolStripMenuItem newTextFileToolStripMenuItem = null!;
    private ToolStripMenuItem importFileToolStripMenuItem = null!;
    private ToolStripMenuItem importFolderToolStripMenuItem = null!;
    private ToolStripSeparator vaultMenuToolStripSeparator2 = null!;
    private ToolStripMenuItem openToolStripMenuItem = null!;
    private ToolStripMenuItem editTextToolStripMenuItem = null!;
    private ToolStripMenuItem exportToolStripMenuItem = null!;
    private ToolStripMenuItem copyToolStripMenuItem = null!;
    private ToolStripMenuItem moveToolStripMenuItem = null!;
    private ToolStripMenuItem renameToolStripMenuItem = null!;
    private ToolStripMenuItem deleteToolStripMenuItem = null!;
    private ToolStripSeparator vaultMenuToolStripSeparator3 = null!;
    private ToolStripMenuItem propertiesToolStripMenuItem = null!;
    private ToolStrip mainToolStrip = null!;
    private ToolStripButton connectToolStripButton = null!;
    private ToolStripButton refreshToolStripButton = null!;
    private ToolStripButton upToolStripButton = null!;
    private ToolStripSeparator mainToolStripSeparator1 = null!;
    private ToolStripButton newFolderToolStripButton = null!;
    private ToolStripButton importFileToolStripButton = null!;
    private ToolStripButton importFolderToolStripButton = null!;
    private ToolStripSeparator mainToolStripSeparator2 = null!;
    private ToolStripButton openToolStripButton = null!;
    private ToolStripButton exportToolStripButton = null!;
    private ToolStripButton propertiesToolStripButton = null!;
    private SplitContainer browserSplitContainer = null!;
    private TreeView folderTreeView = null!;
    private ListView entryListView = null!;
    private ColumnHeader nameColumnHeader = null!;
    private ColumnHeader typeColumnHeader = null!;
    private ColumnHeader sizeColumnHeader = null!;
    private ColumnHeader modifiedColumnHeader = null!;
    private ColumnHeader accessColumnHeader = null!;
    private StatusStrip statusStrip = null!;
    private ToolStripStatusLabel pathToolStripStatusLabel = null!;
    private ToolStripStatusLabel itemsToolStripStatusLabel = null!;
    private ContextMenuStrip treeContextMenuStrip = null!;
    private ToolStripMenuItem treeRefreshToolStripMenuItem = null!;
    private ToolStripMenuItem treeNewFolderToolStripMenuItem = null!;
    private ToolStripMenuItem treeNewTextFileToolStripMenuItem = null!;
    private ToolStripMenuItem treeImportFileToolStripMenuItem = null!;
    private ToolStripMenuItem treeImportFolderToolStripMenuItem = null!;
    private ToolStripSeparator treeToolStripSeparator1 = null!;
    private ToolStripMenuItem treeCopyToolStripMenuItem = null!;
    private ToolStripMenuItem treeMoveToolStripMenuItem = null!;
    private ToolStripMenuItem treeRenameToolStripMenuItem = null!;
    private ToolStripMenuItem treeDeleteToolStripMenuItem = null!;
    private ToolStripSeparator treeToolStripSeparator2 = null!;
    private ToolStripMenuItem treePropertiesToolStripMenuItem = null!;
    private ContextMenuStrip listContextMenuStrip = null!;
    private ToolStripMenuItem listOpenToolStripMenuItem = null!;
    private ToolStripMenuItem listEditTextToolStripMenuItem = null!;
    private ToolStripMenuItem listExportToolStripMenuItem = null!;
    private ToolStripSeparator listToolStripSeparator1 = null!;
    private ToolStripMenuItem listCopyToolStripMenuItem = null!;
    private ToolStripMenuItem listMoveToolStripMenuItem = null!;
    private ToolStripMenuItem listRenameToolStripMenuItem = null!;
    private ToolStripSeparator listToolStripSeparator2 = null!;
    private ToolStripMenuItem listNewFolderToolStripMenuItem = null!;
    private ToolStripMenuItem listNewTextFileToolStripMenuItem = null!;
    private ToolStripMenuItem listImportFileToolStripMenuItem = null!;
    private ToolStripMenuItem listImportFolderToolStripMenuItem = null!;
    private ToolStripSeparator listToolStripSeparator3 = null!;
    private ToolStripMenuItem listDeleteToolStripMenuItem = null!;
    private ToolStripMenuItem listPropertiesToolStripMenuItem = null!;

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
        components = new Container();
        ComponentResourceManager resources = new ComponentResourceManager(typeof(MainForm));
        mainMenuStrip = new MenuStrip();
        sessionToolStripMenuItem = new ToolStripMenuItem();
        connectToolStripMenuItem = new ToolStripMenuItem();
        sessionInfoToolStripMenuItem = new ToolStripMenuItem();
        usersToolStripMenuItem = new ToolStripMenuItem();
        sessionMenuToolStripSeparator = new ToolStripSeparator();
        keyToolsToolStripMenuItem = new ToolStripMenuItem();
        generateKeyToolStripMenuItem = new ToolStripMenuItem();
        protectKeyToolStripMenuItem = new ToolStripMenuItem();
        exportPublicKeyToolStripMenuItem = new ToolStripMenuItem();
        exitToolStripMenuItem = new ToolStripMenuItem();
        vaultToolStripMenuItem = new ToolStripMenuItem();
        refreshToolStripMenuItem = new ToolStripMenuItem();
        upToolStripMenuItem = new ToolStripMenuItem();
        vaultMenuToolStripSeparator1 = new ToolStripSeparator();
        newFolderToolStripMenuItem = new ToolStripMenuItem();
        newTextFileToolStripMenuItem = new ToolStripMenuItem();
        importFileToolStripMenuItem = new ToolStripMenuItem();
        importFolderToolStripMenuItem = new ToolStripMenuItem();
        vaultMenuToolStripSeparator2 = new ToolStripSeparator();
        openToolStripMenuItem = new ToolStripMenuItem();
        editTextToolStripMenuItem = new ToolStripMenuItem();
        exportToolStripMenuItem = new ToolStripMenuItem();
        copyToolStripMenuItem = new ToolStripMenuItem();
        moveToolStripMenuItem = new ToolStripMenuItem();
        renameToolStripMenuItem = new ToolStripMenuItem();
        deleteToolStripMenuItem = new ToolStripMenuItem();
        vaultMenuToolStripSeparator3 = new ToolStripSeparator();
        propertiesToolStripMenuItem = new ToolStripMenuItem();
        mainToolStrip = new ToolStrip();
        connectToolStripButton = new ToolStripButton();
        refreshToolStripButton = new ToolStripButton();
        upToolStripButton = new ToolStripButton();
        mainToolStripSeparator1 = new ToolStripSeparator();
        newFolderToolStripButton = new ToolStripButton();
        importFileToolStripButton = new ToolStripButton();
        importFolderToolStripButton = new ToolStripButton();
        mainToolStripSeparator2 = new ToolStripSeparator();
        openToolStripButton = new ToolStripButton();
        exportToolStripButton = new ToolStripButton();
        propertiesToolStripButton = new ToolStripButton();
        browserSplitContainer = new SplitContainer();
        folderTreeView = new TreeView();
        treeContextMenuStrip = new ContextMenuStrip(components);
        treeRefreshToolStripMenuItem = new ToolStripMenuItem();
        treeNewFolderToolStripMenuItem = new ToolStripMenuItem();
        treeNewTextFileToolStripMenuItem = new ToolStripMenuItem();
        treeImportFileToolStripMenuItem = new ToolStripMenuItem();
        treeImportFolderToolStripMenuItem = new ToolStripMenuItem();
        treeToolStripSeparator1 = new ToolStripSeparator();
        treeCopyToolStripMenuItem = new ToolStripMenuItem();
        treeMoveToolStripMenuItem = new ToolStripMenuItem();
        treeRenameToolStripMenuItem = new ToolStripMenuItem();
        treeDeleteToolStripMenuItem = new ToolStripMenuItem();
        treeToolStripSeparator2 = new ToolStripSeparator();
        treePropertiesToolStripMenuItem = new ToolStripMenuItem();
        entryListView = new ListView();
        nameColumnHeader = new ColumnHeader();
        typeColumnHeader = new ColumnHeader();
        sizeColumnHeader = new ColumnHeader();
        modifiedColumnHeader = new ColumnHeader();
        accessColumnHeader = new ColumnHeader();
        listContextMenuStrip = new ContextMenuStrip(components);
        listOpenToolStripMenuItem = new ToolStripMenuItem();
        listEditTextToolStripMenuItem = new ToolStripMenuItem();
        listExportToolStripMenuItem = new ToolStripMenuItem();
        listToolStripSeparator1 = new ToolStripSeparator();
        listCopyToolStripMenuItem = new ToolStripMenuItem();
        listMoveToolStripMenuItem = new ToolStripMenuItem();
        listRenameToolStripMenuItem = new ToolStripMenuItem();
        listToolStripSeparator2 = new ToolStripSeparator();
        listNewFolderToolStripMenuItem = new ToolStripMenuItem();
        listNewTextFileToolStripMenuItem = new ToolStripMenuItem();
        listImportFileToolStripMenuItem = new ToolStripMenuItem();
        listImportFolderToolStripMenuItem = new ToolStripMenuItem();
        listToolStripSeparator3 = new ToolStripSeparator();
        listDeleteToolStripMenuItem = new ToolStripMenuItem();
        listPropertiesToolStripMenuItem = new ToolStripMenuItem();
        statusStrip = new StatusStrip();
        pathToolStripStatusLabel = new ToolStripStatusLabel();
        itemsToolStripStatusLabel = new ToolStripStatusLabel();
        aboutToolStripMenuItem = new ToolStripMenuItem();
        mainMenuStrip.SuspendLayout();
        mainToolStrip.SuspendLayout();
        ((ISupportInitialize)browserSplitContainer).BeginInit();
        browserSplitContainer.Panel1.SuspendLayout();
        browserSplitContainer.Panel2.SuspendLayout();
        browserSplitContainer.SuspendLayout();
        treeContextMenuStrip.SuspendLayout();
        listContextMenuStrip.SuspendLayout();
        statusStrip.SuspendLayout();
        SuspendLayout();
        // 
        // mainMenuStrip
        // 
        mainMenuStrip.Items.AddRange(new ToolStripItem[] { sessionToolStripMenuItem, vaultToolStripMenuItem, aboutToolStripMenuItem });
        mainMenuStrip.Location = new Point(0, 0);
        mainMenuStrip.Name = "mainMenuStrip";
        mainMenuStrip.Size = new Size(1184, 24);
        mainMenuStrip.TabIndex = 0;
        mainMenuStrip.Text = "menuStrip1";
        // 
        // sessionToolStripMenuItem
        // 
        sessionToolStripMenuItem.DropDownItems.AddRange(new ToolStripItem[] { connectToolStripMenuItem, sessionInfoToolStripMenuItem, usersToolStripMenuItem, sessionMenuToolStripSeparator, keyToolsToolStripMenuItem, exitToolStripMenuItem });
        sessionToolStripMenuItem.Name = "sessionToolStripMenuItem";
        sessionToolStripMenuItem.Size = new Size(58, 20);
        sessionToolStripMenuItem.Text = "Session";
        // 
        // connectToolStripMenuItem
        // 
        connectToolStripMenuItem.Image = (Image)resources.GetObject("connectToolStripMenuItem.Image");
        connectToolStripMenuItem.Name = "connectToolStripMenuItem";
        connectToolStripMenuItem.ShortcutKeys = Keys.Control | Keys.L;
        connectToolStripMenuItem.Size = new Size(185, 22);
        connectToolStripMenuItem.Text = "Connect...";
        connectToolStripMenuItem.Click += ConnectToolStripMenuItem_Click;
        // 
        // sessionInfoToolStripMenuItem
        // 
        sessionInfoToolStripMenuItem.Image = (Image)resources.GetObject("sessionInfoToolStripMenuItem.Image");
        sessionInfoToolStripMenuItem.Name = "sessionInfoToolStripMenuItem";
        sessionInfoToolStripMenuItem.ShortcutKeys = Keys.Control | Keys.I;
        sessionInfoToolStripMenuItem.Size = new Size(185, 22);
        sessionInfoToolStripMenuItem.Text = "Session Info...";
        sessionInfoToolStripMenuItem.Click += SessionInfoToolStripMenuItem_Click;
        // 
        // usersToolStripMenuItem
        // 
        usersToolStripMenuItem.Image = (Image)resources.GetObject("usersToolStripMenuItem.Image");
        usersToolStripMenuItem.Name = "usersToolStripMenuItem";
        usersToolStripMenuItem.Size = new Size(185, 22);
        usersToolStripMenuItem.Text = "Known Users...";
        usersToolStripMenuItem.Click += UsersToolStripMenuItem_Click;
        // 
        // sessionMenuToolStripSeparator
        // 
        sessionMenuToolStripSeparator.Name = "sessionMenuToolStripSeparator";
        sessionMenuToolStripSeparator.Size = new Size(182, 6);
        // 
        // keyToolsToolStripMenuItem
        // 
        keyToolsToolStripMenuItem.DropDownItems.AddRange(new ToolStripItem[] { generateKeyToolStripMenuItem, protectKeyToolStripMenuItem, exportPublicKeyToolStripMenuItem });
        keyToolsToolStripMenuItem.Image = (Image)resources.GetObject("keyToolsToolStripMenuItem.Image");
        keyToolsToolStripMenuItem.Name = "keyToolsToolStripMenuItem";
        keyToolsToolStripMenuItem.Size = new Size(185, 22);
        keyToolsToolStripMenuItem.Text = "Key Tools";
        // 
        // generateKeyToolStripMenuItem
        // 
        generateKeyToolStripMenuItem.Image = (Image)resources.GetObject("generateKeyToolStripMenuItem.Image");
        generateKeyToolStripMenuItem.Name = "generateKeyToolStripMenuItem";
        generateKeyToolStripMenuItem.Size = new Size(182, 22);
        generateKeyToolStripMenuItem.Text = "Generate Key...";
        generateKeyToolStripMenuItem.Click += GenerateKeyToolStripMenuItem_Click;
        // 
        // protectKeyToolStripMenuItem
        // 
        protectKeyToolStripMenuItem.Image = (Image)resources.GetObject("protectKeyToolStripMenuItem.Image");
        protectKeyToolStripMenuItem.Name = "protectKeyToolStripMenuItem";
        protectKeyToolStripMenuItem.Size = new Size(182, 22);
        protectKeyToolStripMenuItem.Text = "Protect Private Key...";
        protectKeyToolStripMenuItem.Click += ProtectKeyToolStripMenuItem_Click;
        // 
        // exportPublicKeyToolStripMenuItem
        // 
        exportPublicKeyToolStripMenuItem.Image = (Image)resources.GetObject("exportPublicKeyToolStripMenuItem.Image");
        exportPublicKeyToolStripMenuItem.Name = "exportPublicKeyToolStripMenuItem";
        exportPublicKeyToolStripMenuItem.Size = new Size(182, 22);
        exportPublicKeyToolStripMenuItem.Text = "Export Public Key...";
        exportPublicKeyToolStripMenuItem.Click += ExportPublicKeyToolStripMenuItem_Click;
        // 
        // exitToolStripMenuItem
        // 
        exitToolStripMenuItem.Name = "exitToolStripMenuItem";
        exitToolStripMenuItem.Size = new Size(185, 22);
        exitToolStripMenuItem.Text = "Exit";
        exitToolStripMenuItem.Click += ExitToolStripMenuItem_Click;
        // 
        // vaultToolStripMenuItem
        // 
        vaultToolStripMenuItem.DropDownItems.AddRange(new ToolStripItem[] { refreshToolStripMenuItem, upToolStripMenuItem, vaultMenuToolStripSeparator1, newFolderToolStripMenuItem, newTextFileToolStripMenuItem, importFileToolStripMenuItem, importFolderToolStripMenuItem, vaultMenuToolStripSeparator2, openToolStripMenuItem, editTextToolStripMenuItem, exportToolStripMenuItem, copyToolStripMenuItem, moveToolStripMenuItem, renameToolStripMenuItem, deleteToolStripMenuItem, vaultMenuToolStripSeparator3, propertiesToolStripMenuItem });
        vaultToolStripMenuItem.Name = "vaultToolStripMenuItem";
        vaultToolStripMenuItem.Size = new Size(45, 20);
        vaultToolStripMenuItem.Text = "Vault";
        // 
        // refreshToolStripMenuItem
        // 
        refreshToolStripMenuItem.Image = (Image)resources.GetObject("refreshToolStripMenuItem.Image");
        refreshToolStripMenuItem.Name = "refreshToolStripMenuItem";
        refreshToolStripMenuItem.ShortcutKeys = Keys.F5;
        refreshToolStripMenuItem.Size = new Size(213, 22);
        refreshToolStripMenuItem.Text = "Refresh";
        refreshToolStripMenuItem.Click += RefreshToolStripMenuItem_Click;
        // 
        // upToolStripMenuItem
        // 
        upToolStripMenuItem.Image = (Image)resources.GetObject("upToolStripMenuItem.Image");
        upToolStripMenuItem.Name = "upToolStripMenuItem";
        upToolStripMenuItem.ShortcutKeys = Keys.Alt | Keys.Up;
        upToolStripMenuItem.Size = new Size(213, 22);
        upToolStripMenuItem.Text = "Up";
        upToolStripMenuItem.Click += UpToolStripMenuItem_Click;
        // 
        // vaultMenuToolStripSeparator1
        // 
        vaultMenuToolStripSeparator1.Name = "vaultMenuToolStripSeparator1";
        vaultMenuToolStripSeparator1.Size = new Size(210, 6);
        // 
        // newFolderToolStripMenuItem
        // 
        newFolderToolStripMenuItem.Image = (Image)resources.GetObject("newFolderToolStripMenuItem.Image");
        newFolderToolStripMenuItem.Name = "newFolderToolStripMenuItem";
        newFolderToolStripMenuItem.Size = new Size(213, 22);
        newFolderToolStripMenuItem.Text = "New Folder...";
        newFolderToolStripMenuItem.Click += NewFolderToolStripMenuItem_Click;
        // 
        // newTextFileToolStripMenuItem
        // 
        newTextFileToolStripMenuItem.Name = "newTextFileToolStripMenuItem";
        newTextFileToolStripMenuItem.Size = new Size(213, 22);
        newTextFileToolStripMenuItem.Text = "New Text File...";
        newTextFileToolStripMenuItem.Click += NewTextFileToolStripMenuItem_Click;
        // 
        // importFileToolStripMenuItem
        // 
        importFileToolStripMenuItem.Image = (Image)resources.GetObject("importFileToolStripMenuItem.Image");
        importFileToolStripMenuItem.Name = "importFileToolStripMenuItem";
        importFileToolStripMenuItem.Size = new Size(213, 22);
        importFileToolStripMenuItem.Text = "Import File...";
        importFileToolStripMenuItem.Click += ImportFileToolStripMenuItem_Click;
        // 
        // importFolderToolStripMenuItem
        // 
        importFolderToolStripMenuItem.Image = (Image)resources.GetObject("importFolderToolStripMenuItem.Image");
        importFolderToolStripMenuItem.Name = "importFolderToolStripMenuItem";
        importFolderToolStripMenuItem.Size = new Size(213, 22);
        importFolderToolStripMenuItem.Text = "Import Folder...";
        importFolderToolStripMenuItem.Click += ImportFolderToolStripMenuItem_Click;
        // 
        // vaultMenuToolStripSeparator2
        // 
        vaultMenuToolStripSeparator2.Name = "vaultMenuToolStripSeparator2";
        vaultMenuToolStripSeparator2.Size = new Size(210, 6);
        // 
        // openToolStripMenuItem
        // 
        openToolStripMenuItem.Image = (Image)resources.GetObject("openToolStripMenuItem.Image");
        openToolStripMenuItem.Name = "openToolStripMenuItem";
        openToolStripMenuItem.ShortcutKeys = Keys.Control | Keys.O;
        openToolStripMenuItem.Size = new Size(213, 22);
        openToolStripMenuItem.Text = "Open";
        openToolStripMenuItem.Click += OpenToolStripMenuItem_Click;
        // 
        // editTextToolStripMenuItem
        // 
        editTextToolStripMenuItem.Image = (Image)resources.GetObject("editTextToolStripMenuItem.Image");
        editTextToolStripMenuItem.Name = "editTextToolStripMenuItem";
        editTextToolStripMenuItem.Size = new Size(213, 22);
        editTextToolStripMenuItem.Text = "Edit Text...";
        editTextToolStripMenuItem.Click += EditTextToolStripMenuItem_Click;
        // 
        // exportToolStripMenuItem
        // 
        exportToolStripMenuItem.Image = (Image)resources.GetObject("exportToolStripMenuItem.Image");
        exportToolStripMenuItem.Name = "exportToolStripMenuItem";
        exportToolStripMenuItem.Size = new Size(213, 22);
        exportToolStripMenuItem.Text = "Export...";
        exportToolStripMenuItem.Click += ExportToolStripMenuItem_Click;
        // 
        // copyToolStripMenuItem
        // 
        copyToolStripMenuItem.Image = (Image)resources.GetObject("copyToolStripMenuItem.Image");
        copyToolStripMenuItem.Name = "copyToolStripMenuItem";
        copyToolStripMenuItem.Size = new Size(213, 22);
        copyToolStripMenuItem.Text = "Copy To...";
        copyToolStripMenuItem.Click += CopyToolStripMenuItem_Click;
        // 
        // moveToolStripMenuItem
        // 
        moveToolStripMenuItem.Image = (Image)resources.GetObject("moveToolStripMenuItem.Image");
        moveToolStripMenuItem.Name = "moveToolStripMenuItem";
        moveToolStripMenuItem.Size = new Size(213, 22);
        moveToolStripMenuItem.Text = "Move To...";
        moveToolStripMenuItem.Click += MoveToolStripMenuItem_Click;
        // 
        // renameToolStripMenuItem
        // 
        renameToolStripMenuItem.Image = (Image)resources.GetObject("renameToolStripMenuItem.Image");
        renameToolStripMenuItem.Name = "renameToolStripMenuItem";
        renameToolStripMenuItem.ShortcutKeys = Keys.F2;
        renameToolStripMenuItem.Size = new Size(213, 22);
        renameToolStripMenuItem.Text = "Rename...";
        renameToolStripMenuItem.Click += RenameToolStripMenuItem_Click;
        // 
        // deleteToolStripMenuItem
        // 
        deleteToolStripMenuItem.Image = (Image)resources.GetObject("deleteToolStripMenuItem.Image");
        deleteToolStripMenuItem.Name = "deleteToolStripMenuItem";
        deleteToolStripMenuItem.ShortcutKeys = Keys.Delete;
        deleteToolStripMenuItem.Size = new Size(213, 22);
        deleteToolStripMenuItem.Text = "Delete";
        deleteToolStripMenuItem.Click += DeleteToolStripMenuItem_Click;
        // 
        // vaultMenuToolStripSeparator3
        // 
        vaultMenuToolStripSeparator3.Name = "vaultMenuToolStripSeparator3";
        vaultMenuToolStripSeparator3.Size = new Size(210, 6);
        // 
        // propertiesToolStripMenuItem
        // 
        propertiesToolStripMenuItem.Image = (Image)resources.GetObject("propertiesToolStripMenuItem.Image");
        propertiesToolStripMenuItem.Name = "propertiesToolStripMenuItem";
        propertiesToolStripMenuItem.ShortcutKeys = Keys.Alt | Keys.Enter;
        propertiesToolStripMenuItem.Size = new Size(213, 22);
        propertiesToolStripMenuItem.Text = "Properties...";
        propertiesToolStripMenuItem.Click += PropertiesToolStripMenuItem_Click;
        // 
        // mainToolStrip
        // 
        mainToolStrip.AutoSize = false;
        mainToolStrip.GripStyle = ToolStripGripStyle.Hidden;
        mainToolStrip.Items.AddRange(new ToolStripItem[] { connectToolStripButton, refreshToolStripButton, upToolStripButton, mainToolStripSeparator1, newFolderToolStripButton, importFileToolStripButton, importFolderToolStripButton, mainToolStripSeparator2, openToolStripButton, exportToolStripButton, propertiesToolStripButton });
        mainToolStrip.Location = new Point(0, 24);
        mainToolStrip.Name = "mainToolStrip";
        mainToolStrip.Padding = new Padding(8, 4, 8, 4);
        mainToolStrip.Size = new Size(1184, 77);
        mainToolStrip.TabIndex = 1;
        // 
        // connectToolStripButton
        // 
        connectToolStripButton.DisplayStyle = ToolStripItemDisplayStyle.Image;
        connectToolStripButton.Image = (Image)resources.GetObject("connectToolStripButton.Image");
        connectToolStripButton.ImageScaling = ToolStripItemImageScaling.None;
        connectToolStripButton.Name = "connectToolStripButton";
        connectToolStripButton.Size = new Size(44, 66);
        connectToolStripButton.Text = "Connect";
        connectToolStripButton.Click += ConnectToolStripMenuItem_Click;
        // 
        // refreshToolStripButton
        // 
        refreshToolStripButton.DisplayStyle = ToolStripItemDisplayStyle.Image;
        refreshToolStripButton.Image = (Image)resources.GetObject("refreshToolStripButton.Image");
        refreshToolStripButton.ImageScaling = ToolStripItemImageScaling.None;
        refreshToolStripButton.Name = "refreshToolStripButton";
        refreshToolStripButton.Size = new Size(44, 66);
        refreshToolStripButton.Text = "Refresh";
        refreshToolStripButton.Click += RefreshToolStripMenuItem_Click;
        // 
        // upToolStripButton
        // 
        upToolStripButton.DisplayStyle = ToolStripItemDisplayStyle.Image;
        upToolStripButton.Image = (Image)resources.GetObject("upToolStripButton.Image");
        upToolStripButton.ImageScaling = ToolStripItemImageScaling.None;
        upToolStripButton.Name = "upToolStripButton";
        upToolStripButton.Size = new Size(36, 66);
        upToolStripButton.Text = "Up";
        upToolStripButton.Click += UpToolStripMenuItem_Click;
        // 
        // mainToolStripSeparator1
        // 
        mainToolStripSeparator1.Name = "mainToolStripSeparator1";
        mainToolStripSeparator1.Size = new Size(6, 69);
        // 
        // newFolderToolStripButton
        // 
        newFolderToolStripButton.DisplayStyle = ToolStripItemDisplayStyle.Image;
        newFolderToolStripButton.Image = (Image)resources.GetObject("newFolderToolStripButton.Image");
        newFolderToolStripButton.ImageScaling = ToolStripItemImageScaling.None;
        newFolderToolStripButton.Name = "newFolderToolStripButton";
        newFolderToolStripButton.Size = new Size(52, 66);
        newFolderToolStripButton.Text = "New Folder";
        newFolderToolStripButton.Click += NewFolderToolStripMenuItem_Click;
        // 
        // importFileToolStripButton
        // 
        importFileToolStripButton.DisplayStyle = ToolStripItemDisplayStyle.Image;
        importFileToolStripButton.Image = (Image)resources.GetObject("importFileToolStripButton.Image");
        importFileToolStripButton.ImageScaling = ToolStripItemImageScaling.None;
        importFileToolStripButton.Name = "importFileToolStripButton";
        importFileToolStripButton.Size = new Size(36, 66);
        importFileToolStripButton.Text = "Import File";
        importFileToolStripButton.Click += ImportFileToolStripMenuItem_Click;
        // 
        // importFolderToolStripButton
        // 
        importFolderToolStripButton.DisplayStyle = ToolStripItemDisplayStyle.Image;
        importFolderToolStripButton.Image = (Image)resources.GetObject("importFolderToolStripButton.Image");
        importFolderToolStripButton.ImageScaling = ToolStripItemImageScaling.None;
        importFolderToolStripButton.Name = "importFolderToolStripButton";
        importFolderToolStripButton.Size = new Size(52, 66);
        importFolderToolStripButton.Text = "Import Folder";
        importFolderToolStripButton.Click += ImportFolderToolStripMenuItem_Click;
        // 
        // mainToolStripSeparator2
        // 
        mainToolStripSeparator2.Name = "mainToolStripSeparator2";
        mainToolStripSeparator2.Size = new Size(6, 69);
        // 
        // openToolStripButton
        // 
        openToolStripButton.DisplayStyle = ToolStripItemDisplayStyle.Image;
        openToolStripButton.Image = (Image)resources.GetObject("openToolStripButton.Image");
        openToolStripButton.ImageScaling = ToolStripItemImageScaling.None;
        openToolStripButton.Name = "openToolStripButton";
        openToolStripButton.Size = new Size(52, 66);
        openToolStripButton.Text = "Open";
        openToolStripButton.Click += OpenToolStripMenuItem_Click;
        // 
        // exportToolStripButton
        // 
        exportToolStripButton.DisplayStyle = ToolStripItemDisplayStyle.Image;
        exportToolStripButton.Image = (Image)resources.GetObject("exportToolStripButton.Image");
        exportToolStripButton.ImageScaling = ToolStripItemImageScaling.None;
        exportToolStripButton.Name = "exportToolStripButton";
        exportToolStripButton.Size = new Size(36, 66);
        exportToolStripButton.Text = "Export";
        exportToolStripButton.Click += ExportToolStripMenuItem_Click;
        // 
        // propertiesToolStripButton
        // 
        propertiesToolStripButton.DisplayStyle = ToolStripItemDisplayStyle.Image;
        propertiesToolStripButton.Image = (Image)resources.GetObject("propertiesToolStripButton.Image");
        propertiesToolStripButton.ImageScaling = ToolStripItemImageScaling.None;
        propertiesToolStripButton.Name = "propertiesToolStripButton";
        propertiesToolStripButton.Size = new Size(44, 66);
        propertiesToolStripButton.Text = "Properties";
        propertiesToolStripButton.Click += PropertiesToolStripMenuItem_Click;
        // 
        // browserSplitContainer
        // 
        browserSplitContainer.Dock = DockStyle.Fill;
        browserSplitContainer.Location = new Point(0, 101);
        browserSplitContainer.Name = "browserSplitContainer";
        // 
        // browserSplitContainer.Panel1
        // 
        browserSplitContainer.Panel1.Controls.Add(folderTreeView);
        browserSplitContainer.Panel1.Padding = new Padding(12, 12, 6, 12);
        // 
        // browserSplitContainer.Panel2
        // 
        browserSplitContainer.Panel2.Controls.Add(entryListView);
        browserSplitContainer.Panel2.Padding = new Padding(6, 12, 12, 12);
        browserSplitContainer.Size = new Size(1184, 538);
        browserSplitContainer.SplitterDistance = 310;
        browserSplitContainer.TabIndex = 2;
        // 
        // folderTreeView
        // 
        folderTreeView.AllowDrop = true;
        folderTreeView.ContextMenuStrip = treeContextMenuStrip;
        folderTreeView.Dock = DockStyle.Fill;
        folderTreeView.HideSelection = false;
        folderTreeView.Location = new Point(12, 12);
        folderTreeView.Name = "folderTreeView";
        folderTreeView.Size = new Size(292, 514);
        folderTreeView.TabIndex = 0;
        folderTreeView.BeforeExpand += FolderTreeView_BeforeExpand;
        folderTreeView.ItemDrag += FolderTreeView_ItemDrag;
        folderTreeView.AfterSelect += FolderTreeView_AfterSelect;
        folderTreeView.NodeMouseClick += FolderTreeView_NodeMouseClick;
        folderTreeView.DragDrop += FolderTreeView_DragDrop;
        folderTreeView.DragEnter += FolderTreeView_DragEnter;
        folderTreeView.DragOver += FolderTreeView_DragOver;
        folderTreeView.KeyDown += FolderTreeView_KeyDown;
        // 
        // treeContextMenuStrip
        // 
        treeContextMenuStrip.Items.AddRange(new ToolStripItem[] { treeRefreshToolStripMenuItem, treeNewFolderToolStripMenuItem, treeNewTextFileToolStripMenuItem, treeImportFileToolStripMenuItem, treeImportFolderToolStripMenuItem, treeToolStripSeparator1, treeCopyToolStripMenuItem, treeMoveToolStripMenuItem, treeRenameToolStripMenuItem, treeDeleteToolStripMenuItem, treeToolStripSeparator2, treePropertiesToolStripMenuItem });
        treeContextMenuStrip.Name = "treeContextMenuStrip";
        treeContextMenuStrip.Size = new Size(156, 236);
        treeContextMenuStrip.Opening += TreeContextMenuStrip_Opening;
        // 
        // treeRefreshToolStripMenuItem
        // 
        treeRefreshToolStripMenuItem.Name = "treeRefreshToolStripMenuItem";
        treeRefreshToolStripMenuItem.Size = new Size(155, 22);
        treeRefreshToolStripMenuItem.Text = "Refresh";
        treeRefreshToolStripMenuItem.Click += RefreshToolStripMenuItem_Click;
        // 
        // treeNewFolderToolStripMenuItem
        // 
        treeNewFolderToolStripMenuItem.Name = "treeNewFolderToolStripMenuItem";
        treeNewFolderToolStripMenuItem.Size = new Size(155, 22);
        treeNewFolderToolStripMenuItem.Text = "New Folder...";
        treeNewFolderToolStripMenuItem.Click += TreeNewFolderToolStripMenuItem_Click;
        // 
        // treeNewTextFileToolStripMenuItem
        // 
        treeNewTextFileToolStripMenuItem.Name = "treeNewTextFileToolStripMenuItem";
        treeNewTextFileToolStripMenuItem.Size = new Size(155, 22);
        treeNewTextFileToolStripMenuItem.Text = "New Text File...";
        treeNewTextFileToolStripMenuItem.Click += TreeNewTextFileToolStripMenuItem_Click;
        // 
        // treeImportFileToolStripMenuItem
        // 
        treeImportFileToolStripMenuItem.Name = "treeImportFileToolStripMenuItem";
        treeImportFileToolStripMenuItem.Size = new Size(155, 22);
        treeImportFileToolStripMenuItem.Text = "Import File...";
        treeImportFileToolStripMenuItem.Click += TreeImportFileToolStripMenuItem_Click;
        // 
        // treeImportFolderToolStripMenuItem
        // 
        treeImportFolderToolStripMenuItem.Name = "treeImportFolderToolStripMenuItem";
        treeImportFolderToolStripMenuItem.Size = new Size(155, 22);
        treeImportFolderToolStripMenuItem.Text = "Import Folder...";
        treeImportFolderToolStripMenuItem.Click += TreeImportFolderToolStripMenuItem_Click;
        // 
        // treeToolStripSeparator1
        // 
        treeToolStripSeparator1.Name = "treeToolStripSeparator1";
        treeToolStripSeparator1.Size = new Size(152, 6);
        // 
        // treeCopyToolStripMenuItem
        // 
        treeCopyToolStripMenuItem.Name = "treeCopyToolStripMenuItem";
        treeCopyToolStripMenuItem.Size = new Size(155, 22);
        treeCopyToolStripMenuItem.Text = "Copy To...";
        treeCopyToolStripMenuItem.Click += TreeCopyToolStripMenuItem_Click;
        // 
        // treeMoveToolStripMenuItem
        // 
        treeMoveToolStripMenuItem.Name = "treeMoveToolStripMenuItem";
        treeMoveToolStripMenuItem.Size = new Size(155, 22);
        treeMoveToolStripMenuItem.Text = "Move To...";
        treeMoveToolStripMenuItem.Click += TreeMoveToolStripMenuItem_Click;
        // 
        // treeRenameToolStripMenuItem
        // 
        treeRenameToolStripMenuItem.Name = "treeRenameToolStripMenuItem";
        treeRenameToolStripMenuItem.Size = new Size(155, 22);
        treeRenameToolStripMenuItem.Text = "Rename...";
        treeRenameToolStripMenuItem.Click += TreeRenameToolStripMenuItem_Click;
        // 
        // treeDeleteToolStripMenuItem
        // 
        treeDeleteToolStripMenuItem.Name = "treeDeleteToolStripMenuItem";
        treeDeleteToolStripMenuItem.Size = new Size(155, 22);
        treeDeleteToolStripMenuItem.Text = "Delete";
        treeDeleteToolStripMenuItem.Click += TreeDeleteToolStripMenuItem_Click;
        // 
        // treeToolStripSeparator2
        // 
        treeToolStripSeparator2.Name = "treeToolStripSeparator2";
        treeToolStripSeparator2.Size = new Size(152, 6);
        // 
        // treePropertiesToolStripMenuItem
        // 
        treePropertiesToolStripMenuItem.Name = "treePropertiesToolStripMenuItem";
        treePropertiesToolStripMenuItem.Size = new Size(155, 22);
        treePropertiesToolStripMenuItem.Text = "Properties...";
        treePropertiesToolStripMenuItem.Click += TreePropertiesToolStripMenuItem_Click;
        // 
        // entryListView
        // 
        entryListView.AllowDrop = true;
        entryListView.Columns.AddRange(new ColumnHeader[] { nameColumnHeader, typeColumnHeader, sizeColumnHeader, modifiedColumnHeader, accessColumnHeader });
        entryListView.ContextMenuStrip = listContextMenuStrip;
        entryListView.Dock = DockStyle.Fill;
        entryListView.FullRowSelect = true;
        entryListView.GridLines = true;
        entryListView.Location = new Point(6, 12);
        entryListView.MultiSelect = false;
        entryListView.Name = "entryListView";
        entryListView.Size = new Size(852, 514);
        entryListView.TabIndex = 0;
        entryListView.UseCompatibleStateImageBehavior = false;
        entryListView.View = View.Details;
        entryListView.ItemActivate += EntryListView_ItemActivate;
        entryListView.ItemDrag += EntryListView_ItemDrag;
        entryListView.SelectedIndexChanged += EntryListView_SelectedIndexChanged;
        entryListView.DragDrop += EntryListView_DragDrop;
        entryListView.DragEnter += EntryListView_DragEnter;
        entryListView.DragOver += EntryListView_DragOver;
        entryListView.KeyDown += EntryListView_KeyDown;
        entryListView.MouseDown += EntryListView_MouseDown;
        // 
        // nameColumnHeader
        // 
        nameColumnHeader.Text = "Name";
        nameColumnHeader.Width = 280;
        // 
        // typeColumnHeader
        // 
        typeColumnHeader.Text = "Type";
        typeColumnHeader.Width = 100;
        // 
        // sizeColumnHeader
        // 
        sizeColumnHeader.Text = "Size";
        sizeColumnHeader.Width = 110;
        // 
        // modifiedColumnHeader
        // 
        modifiedColumnHeader.Text = "Modified";
        modifiedColumnHeader.Width = 180;
        // 
        // accessColumnHeader
        // 
        accessColumnHeader.Text = "Access";
        accessColumnHeader.Width = 190;
        // 
        // listContextMenuStrip
        // 
        listContextMenuStrip.Items.AddRange(new ToolStripItem[] { listOpenToolStripMenuItem, listEditTextToolStripMenuItem, listExportToolStripMenuItem, listToolStripSeparator1, listCopyToolStripMenuItem, listMoveToolStripMenuItem, listRenameToolStripMenuItem, listToolStripSeparator2, listNewFolderToolStripMenuItem, listNewTextFileToolStripMenuItem, listImportFileToolStripMenuItem, listImportFolderToolStripMenuItem, listToolStripSeparator3, listDeleteToolStripMenuItem, listPropertiesToolStripMenuItem });
        listContextMenuStrip.Name = "listContextMenuStrip";
        listContextMenuStrip.Size = new Size(156, 286);
        listContextMenuStrip.Opening += ListContextMenuStrip_Opening;
        // 
        // listOpenToolStripMenuItem
        // 
        listOpenToolStripMenuItem.Name = "listOpenToolStripMenuItem";
        listOpenToolStripMenuItem.Size = new Size(155, 22);
        listOpenToolStripMenuItem.Text = "Open";
        listOpenToolStripMenuItem.Click += OpenToolStripMenuItem_Click;
        // 
        // listEditTextToolStripMenuItem
        // 
        listEditTextToolStripMenuItem.Name = "listEditTextToolStripMenuItem";
        listEditTextToolStripMenuItem.Size = new Size(155, 22);
        listEditTextToolStripMenuItem.Text = "Edit Text...";
        listEditTextToolStripMenuItem.Click += EditTextToolStripMenuItem_Click;
        // 
        // listExportToolStripMenuItem
        // 
        listExportToolStripMenuItem.Name = "listExportToolStripMenuItem";
        listExportToolStripMenuItem.Size = new Size(155, 22);
        listExportToolStripMenuItem.Text = "Export...";
        listExportToolStripMenuItem.Click += ExportToolStripMenuItem_Click;
        // 
        // listToolStripSeparator1
        // 
        listToolStripSeparator1.Name = "listToolStripSeparator1";
        listToolStripSeparator1.Size = new Size(152, 6);
        // 
        // listCopyToolStripMenuItem
        // 
        listCopyToolStripMenuItem.Name = "listCopyToolStripMenuItem";
        listCopyToolStripMenuItem.Size = new Size(155, 22);
        listCopyToolStripMenuItem.Text = "Copy To...";
        listCopyToolStripMenuItem.Click += CopyToolStripMenuItem_Click;
        // 
        // listMoveToolStripMenuItem
        // 
        listMoveToolStripMenuItem.Name = "listMoveToolStripMenuItem";
        listMoveToolStripMenuItem.Size = new Size(155, 22);
        listMoveToolStripMenuItem.Text = "Move To...";
        listMoveToolStripMenuItem.Click += MoveToolStripMenuItem_Click;
        // 
        // listRenameToolStripMenuItem
        // 
        listRenameToolStripMenuItem.Name = "listRenameToolStripMenuItem";
        listRenameToolStripMenuItem.Size = new Size(155, 22);
        listRenameToolStripMenuItem.Text = "Rename...";
        listRenameToolStripMenuItem.Click += RenameToolStripMenuItem_Click;
        // 
        // listToolStripSeparator2
        // 
        listToolStripSeparator2.Name = "listToolStripSeparator2";
        listToolStripSeparator2.Size = new Size(152, 6);
        // 
        // listNewFolderToolStripMenuItem
        // 
        listNewFolderToolStripMenuItem.Name = "listNewFolderToolStripMenuItem";
        listNewFolderToolStripMenuItem.Size = new Size(155, 22);
        listNewFolderToolStripMenuItem.Text = "New Folder...";
        listNewFolderToolStripMenuItem.Click += NewFolderToolStripMenuItem_Click;
        // 
        // listNewTextFileToolStripMenuItem
        // 
        listNewTextFileToolStripMenuItem.Name = "listNewTextFileToolStripMenuItem";
        listNewTextFileToolStripMenuItem.Size = new Size(155, 22);
        listNewTextFileToolStripMenuItem.Text = "New Text File...";
        listNewTextFileToolStripMenuItem.Click += NewTextFileToolStripMenuItem_Click;
        // 
        // listImportFileToolStripMenuItem
        // 
        listImportFileToolStripMenuItem.Name = "listImportFileToolStripMenuItem";
        listImportFileToolStripMenuItem.Size = new Size(155, 22);
        listImportFileToolStripMenuItem.Text = "Import File...";
        listImportFileToolStripMenuItem.Click += ImportFileToolStripMenuItem_Click;
        // 
        // listImportFolderToolStripMenuItem
        // 
        listImportFolderToolStripMenuItem.Name = "listImportFolderToolStripMenuItem";
        listImportFolderToolStripMenuItem.Size = new Size(155, 22);
        listImportFolderToolStripMenuItem.Text = "Import Folder...";
        listImportFolderToolStripMenuItem.Click += ImportFolderToolStripMenuItem_Click;
        // 
        // listToolStripSeparator3
        // 
        listToolStripSeparator3.Name = "listToolStripSeparator3";
        listToolStripSeparator3.Size = new Size(152, 6);
        // 
        // listDeleteToolStripMenuItem
        // 
        listDeleteToolStripMenuItem.Name = "listDeleteToolStripMenuItem";
        listDeleteToolStripMenuItem.Size = new Size(155, 22);
        listDeleteToolStripMenuItem.Text = "Delete";
        listDeleteToolStripMenuItem.Click += DeleteToolStripMenuItem_Click;
        // 
        // listPropertiesToolStripMenuItem
        // 
        listPropertiesToolStripMenuItem.Name = "listPropertiesToolStripMenuItem";
        listPropertiesToolStripMenuItem.Size = new Size(155, 22);
        listPropertiesToolStripMenuItem.Text = "Properties...";
        listPropertiesToolStripMenuItem.Click += PropertiesToolStripMenuItem_Click;
        // 
        // statusStrip
        // 
        statusStrip.Items.AddRange(new ToolStripItem[] { pathToolStripStatusLabel, itemsToolStripStatusLabel });
        statusStrip.Location = new Point(0, 639);
        statusStrip.Name = "statusStrip";
        statusStrip.Size = new Size(1184, 22);
        statusStrip.SizingGrip = false;
        statusStrip.TabIndex = 3;
        // 
        // pathToolStripStatusLabel
        // 
        pathToolStripStatusLabel.Name = "pathToolStripStatusLabel";
        pathToolStripStatusLabel.Size = new Size(42, 17);
        pathToolStripStatusLabel.Text = "Path: /";
        // 
        // itemsToolStripStatusLabel
        // 
        itemsToolStripStatusLabel.Name = "itemsToolStripStatusLabel";
        itemsToolStripStatusLabel.Padding = new Padding(24, 0, 0, 0);
        itemsToolStripStatusLabel.Size = new Size(72, 17);
        itemsToolStripStatusLabel.Text = "Items: 0";
        // 
        // aboutToolStripMenuItem
        // 
        aboutToolStripMenuItem.Name = "aboutToolStripMenuItem";
        aboutToolStripMenuItem.Size = new Size(52, 20);
        aboutToolStripMenuItem.Text = "About";
        // 
        // MainForm
        // 
        AutoScaleDimensions = new SizeF(7F, 15F);
        AutoScaleMode = AutoScaleMode.Font;
        ClientSize = new Size(1184, 661);
        Controls.Add(browserSplitContainer);
        Controls.Add(statusStrip);
        Controls.Add(mainToolStrip);
        Controls.Add(mainMenuStrip);
        Icon = (Icon)resources.GetObject("$this.Icon");
        MainMenuStrip = mainMenuStrip;
        MinimumSize = new Size(1100, 700);
        Name = "MainForm";
        StartPosition = FormStartPosition.CenterScreen;
        Text = "TheVault Explorer";
        mainMenuStrip.ResumeLayout(false);
        mainMenuStrip.PerformLayout();
        mainToolStrip.ResumeLayout(false);
        mainToolStrip.PerformLayout();
        browserSplitContainer.Panel1.ResumeLayout(false);
        browserSplitContainer.Panel2.ResumeLayout(false);
        ((ISupportInitialize)browserSplitContainer).EndInit();
        browserSplitContainer.ResumeLayout(false);
        treeContextMenuStrip.ResumeLayout(false);
        listContextMenuStrip.ResumeLayout(false);
        statusStrip.ResumeLayout(false);
        statusStrip.PerformLayout();
        ResumeLayout(false);
        PerformLayout();
    }

    private ToolStripMenuItem aboutToolStripMenuItem;
}
