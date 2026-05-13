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
        mainMenuStrip.Items.AddRange(new ToolStripItem[] { sessionToolStripMenuItem, vaultToolStripMenuItem });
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
        connectToolStripMenuItem.Name = "connectToolStripMenuItem";
        connectToolStripMenuItem.ShortcutKeys = Keys.Control | Keys.L;
        connectToolStripMenuItem.Size = new Size(196, 22);
        connectToolStripMenuItem.Text = "Connect...";
        connectToolStripMenuItem.Click += ConnectToolStripMenuItem_Click;
        // 
        // sessionInfoToolStripMenuItem
        // 
        sessionInfoToolStripMenuItem.Name = "sessionInfoToolStripMenuItem";
        sessionInfoToolStripMenuItem.ShortcutKeys = Keys.Control | Keys.I;
        sessionInfoToolStripMenuItem.Size = new Size(196, 22);
        sessionInfoToolStripMenuItem.Text = "Session Info...";
        sessionInfoToolStripMenuItem.Click += SessionInfoToolStripMenuItem_Click;
        // 
        // usersToolStripMenuItem
        // 
        usersToolStripMenuItem.Name = "usersToolStripMenuItem";
        usersToolStripMenuItem.Size = new Size(196, 22);
        usersToolStripMenuItem.Text = "Known Users...";
        usersToolStripMenuItem.Click += UsersToolStripMenuItem_Click;
        // 
        // keyToolsToolStripMenuItem
        // 
        keyToolsToolStripMenuItem.DropDownItems.AddRange(new ToolStripItem[] { generateKeyToolStripMenuItem, protectKeyToolStripMenuItem, exportPublicKeyToolStripMenuItem });
        keyToolsToolStripMenuItem.Name = "keyToolsToolStripMenuItem";
        keyToolsToolStripMenuItem.Size = new Size(196, 22);
        keyToolsToolStripMenuItem.Text = "Key Tools";
        // 
        // generateKeyToolStripMenuItem
        // 
        generateKeyToolStripMenuItem.Name = "generateKeyToolStripMenuItem";
        generateKeyToolStripMenuItem.Size = new Size(182, 22);
        generateKeyToolStripMenuItem.Text = "Generate Key...";
        generateKeyToolStripMenuItem.Click += GenerateKeyToolStripMenuItem_Click;
        // 
        // protectKeyToolStripMenuItem
        // 
        protectKeyToolStripMenuItem.Name = "protectKeyToolStripMenuItem";
        protectKeyToolStripMenuItem.Size = new Size(182, 22);
        protectKeyToolStripMenuItem.Text = "Protect Private Key...";
        protectKeyToolStripMenuItem.Click += ProtectKeyToolStripMenuItem_Click;
        // 
        // exportPublicKeyToolStripMenuItem
        // 
        exportPublicKeyToolStripMenuItem.Name = "exportPublicKeyToolStripMenuItem";
        exportPublicKeyToolStripMenuItem.Size = new Size(182, 22);
        exportPublicKeyToolStripMenuItem.Text = "Export Public Key...";
        exportPublicKeyToolStripMenuItem.Click += ExportPublicKeyToolStripMenuItem_Click;
        // 
        // exitToolStripMenuItem
        // 
        exitToolStripMenuItem.Name = "exitToolStripMenuItem";
        exitToolStripMenuItem.Size = new Size(196, 22);
        exitToolStripMenuItem.Text = "Exit";
        exitToolStripMenuItem.Click += ExitToolStripMenuItem_Click;
        // 
        // vaultToolStripMenuItem
        // 
        vaultToolStripMenuItem.DropDownItems.AddRange(new ToolStripItem[] { refreshToolStripMenuItem, upToolStripMenuItem, vaultMenuToolStripSeparator1, newFolderToolStripMenuItem, newTextFileToolStripMenuItem, importFileToolStripMenuItem, importFolderToolStripMenuItem, vaultMenuToolStripSeparator2, openToolStripMenuItem, editTextToolStripMenuItem, exportToolStripMenuItem, copyToolStripMenuItem, moveToolStripMenuItem, renameToolStripMenuItem, deleteToolStripMenuItem, vaultMenuToolStripSeparator3, propertiesToolStripMenuItem });
        vaultToolStripMenuItem.Name = "vaultToolStripMenuItem";
        vaultToolStripMenuItem.Size = new Size(46, 20);
        vaultToolStripMenuItem.Text = "Vault";
        // 
        // refreshToolStripMenuItem
        // 
        refreshToolStripMenuItem.Name = "refreshToolStripMenuItem";
        refreshToolStripMenuItem.ShortcutKeys = Keys.F5;
        refreshToolStripMenuItem.Size = new Size(191, 22);
        refreshToolStripMenuItem.Text = "Refresh";
        refreshToolStripMenuItem.Click += RefreshToolStripMenuItem_Click;
        // 
        // upToolStripMenuItem
        // 
        upToolStripMenuItem.Name = "upToolStripMenuItem";
        upToolStripMenuItem.ShortcutKeys = Keys.Alt | Keys.Up;
        upToolStripMenuItem.Size = new Size(191, 22);
        upToolStripMenuItem.Text = "Up";
        upToolStripMenuItem.Click += UpToolStripMenuItem_Click;
        // 
        // newFolderToolStripMenuItem
        // 
        newFolderToolStripMenuItem.Name = "newFolderToolStripMenuItem";
        newFolderToolStripMenuItem.Size = new Size(191, 22);
        newFolderToolStripMenuItem.Text = "New Folder...";
        newFolderToolStripMenuItem.Click += NewFolderToolStripMenuItem_Click;
        // 
        // newTextFileToolStripMenuItem
        // 
        newTextFileToolStripMenuItem.Name = "newTextFileToolStripMenuItem";
        newTextFileToolStripMenuItem.Size = new Size(191, 22);
        newTextFileToolStripMenuItem.Text = "New Text File...";
        newTextFileToolStripMenuItem.Click += NewTextFileToolStripMenuItem_Click;
        // 
        // importFileToolStripMenuItem
        // 
        importFileToolStripMenuItem.Name = "importFileToolStripMenuItem";
        importFileToolStripMenuItem.Size = new Size(191, 22);
        importFileToolStripMenuItem.Text = "Import File...";
        importFileToolStripMenuItem.Click += ImportFileToolStripMenuItem_Click;
        // 
        // importFolderToolStripMenuItem
        // 
        importFolderToolStripMenuItem.Name = "importFolderToolStripMenuItem";
        importFolderToolStripMenuItem.Size = new Size(191, 22);
        importFolderToolStripMenuItem.Text = "Import Folder...";
        importFolderToolStripMenuItem.Click += ImportFolderToolStripMenuItem_Click;
        // 
        // openToolStripMenuItem
        // 
        openToolStripMenuItem.Name = "openToolStripMenuItem";
        openToolStripMenuItem.ShortcutKeys = Keys.Control | Keys.O;
        openToolStripMenuItem.Size = new Size(191, 22);
        openToolStripMenuItem.Text = "Open";
        openToolStripMenuItem.Click += OpenToolStripMenuItem_Click;
        // 
        // editTextToolStripMenuItem
        // 
        editTextToolStripMenuItem.Name = "editTextToolStripMenuItem";
        editTextToolStripMenuItem.Size = new Size(191, 22);
        editTextToolStripMenuItem.Text = "Edit Text...";
        editTextToolStripMenuItem.Click += EditTextToolStripMenuItem_Click;
        // 
        // exportToolStripMenuItem
        // 
        exportToolStripMenuItem.Name = "exportToolStripMenuItem";
        exportToolStripMenuItem.Size = new Size(191, 22);
        exportToolStripMenuItem.Text = "Export...";
        exportToolStripMenuItem.Click += ExportToolStripMenuItem_Click;
        // 
        // copyToolStripMenuItem
        // 
        copyToolStripMenuItem.Name = "copyToolStripMenuItem";
        copyToolStripMenuItem.Size = new Size(191, 22);
        copyToolStripMenuItem.Text = "Copy To...";
        copyToolStripMenuItem.Click += CopyToolStripMenuItem_Click;
        // 
        // moveToolStripMenuItem
        // 
        moveToolStripMenuItem.Name = "moveToolStripMenuItem";
        moveToolStripMenuItem.Size = new Size(191, 22);
        moveToolStripMenuItem.Text = "Move To...";
        moveToolStripMenuItem.Click += MoveToolStripMenuItem_Click;
        // 
        // renameToolStripMenuItem
        // 
        renameToolStripMenuItem.Name = "renameToolStripMenuItem";
        renameToolStripMenuItem.ShortcutKeys = Keys.F2;
        renameToolStripMenuItem.Size = new Size(191, 22);
        renameToolStripMenuItem.Text = "Rename...";
        renameToolStripMenuItem.Click += RenameToolStripMenuItem_Click;
        // 
        // deleteToolStripMenuItem
        // 
        deleteToolStripMenuItem.Name = "deleteToolStripMenuItem";
        deleteToolStripMenuItem.ShortcutKeys = Keys.Delete;
        deleteToolStripMenuItem.Size = new Size(191, 22);
        deleteToolStripMenuItem.Text = "Delete";
        deleteToolStripMenuItem.Click += DeleteToolStripMenuItem_Click;
        // 
        // propertiesToolStripMenuItem
        // 
        propertiesToolStripMenuItem.Name = "propertiesToolStripMenuItem";
        propertiesToolStripMenuItem.ShortcutKeys = Keys.Alt | Keys.Enter;
        propertiesToolStripMenuItem.Size = new Size(191, 22);
        propertiesToolStripMenuItem.Text = "Properties...";
        propertiesToolStripMenuItem.Click += PropertiesToolStripMenuItem_Click;
        // 
        // mainToolStrip
        // 
        mainToolStrip.GripStyle = ToolStripGripStyle.Hidden;
        mainToolStrip.Items.AddRange(new ToolStripItem[] { connectToolStripButton, refreshToolStripButton, upToolStripButton, mainToolStripSeparator1, newFolderToolStripButton, importFileToolStripButton, importFolderToolStripButton, mainToolStripSeparator2, openToolStripButton, exportToolStripButton, propertiesToolStripButton });
        mainToolStrip.Location = new Point(0, 24);
        mainToolStrip.Name = "mainToolStrip";
        mainToolStrip.Padding = new Padding(8, 4, 8, 4);
        mainToolStrip.Size = new Size(1184, 31);
        mainToolStrip.TabIndex = 1;
        // 
        // connectToolStripButton
        // 
        connectToolStripButton.DisplayStyle = ToolStripItemDisplayStyle.Text;
        connectToolStripButton.Name = "connectToolStripButton";
        connectToolStripButton.Size = new Size(56, 20);
        connectToolStripButton.Text = "Connect";
        connectToolStripButton.Click += ConnectToolStripMenuItem_Click;
        // 
        // refreshToolStripButton
        // 
        refreshToolStripButton.DisplayStyle = ToolStripItemDisplayStyle.Text;
        refreshToolStripButton.Name = "refreshToolStripButton";
        refreshToolStripButton.Size = new Size(50, 20);
        refreshToolStripButton.Text = "Refresh";
        refreshToolStripButton.Click += RefreshToolStripMenuItem_Click;
        // 
        // upToolStripButton
        // 
        upToolStripButton.DisplayStyle = ToolStripItemDisplayStyle.Text;
        upToolStripButton.Name = "upToolStripButton";
        upToolStripButton.Size = new Size(24, 20);
        upToolStripButton.Text = "Up";
        upToolStripButton.Click += UpToolStripMenuItem_Click;
        // 
        // newFolderToolStripButton
        // 
        newFolderToolStripButton.DisplayStyle = ToolStripItemDisplayStyle.Text;
        newFolderToolStripButton.Name = "newFolderToolStripButton";
        newFolderToolStripButton.Size = new Size(72, 20);
        newFolderToolStripButton.Text = "New Folder";
        newFolderToolStripButton.Click += NewFolderToolStripMenuItem_Click;
        // 
        // importFileToolStripButton
        // 
        importFileToolStripButton.DisplayStyle = ToolStripItemDisplayStyle.Text;
        importFileToolStripButton.Name = "importFileToolStripButton";
        importFileToolStripButton.Size = new Size(65, 20);
        importFileToolStripButton.Text = "Import File";
        importFileToolStripButton.Click += ImportFileToolStripMenuItem_Click;
        // 
        // importFolderToolStripButton
        // 
        importFolderToolStripButton.DisplayStyle = ToolStripItemDisplayStyle.Text;
        importFolderToolStripButton.Name = "importFolderToolStripButton";
        importFolderToolStripButton.Size = new Size(80, 20);
        importFolderToolStripButton.Text = "Import Folder";
        importFolderToolStripButton.Click += ImportFolderToolStripMenuItem_Click;
        // 
        // openToolStripButton
        // 
        openToolStripButton.DisplayStyle = ToolStripItemDisplayStyle.Text;
        openToolStripButton.Name = "openToolStripButton";
        openToolStripButton.Size = new Size(37, 20);
        openToolStripButton.Text = "Open";
        openToolStripButton.Click += OpenToolStripMenuItem_Click;
        // 
        // exportToolStripButton
        // 
        exportToolStripButton.DisplayStyle = ToolStripItemDisplayStyle.Text;
        exportToolStripButton.Name = "exportToolStripButton";
        exportToolStripButton.Size = new Size(44, 20);
        exportToolStripButton.Text = "Export";
        exportToolStripButton.Click += ExportToolStripMenuItem_Click;
        // 
        // propertiesToolStripButton
        // 
        propertiesToolStripButton.DisplayStyle = ToolStripItemDisplayStyle.Text;
        propertiesToolStripButton.Name = "propertiesToolStripButton";
        propertiesToolStripButton.Size = new Size(66, 20);
        propertiesToolStripButton.Text = "Properties";
        propertiesToolStripButton.Click += PropertiesToolStripMenuItem_Click;
        // 
        // browserSplitContainer
        // 
        browserSplitContainer.Dock = DockStyle.Fill;
        browserSplitContainer.Location = new Point(0, 55);
        browserSplitContainer.Name = "browserSplitContainer";
        browserSplitContainer.Panel1.Controls.Add(folderTreeView);
        browserSplitContainer.Panel1.Padding = new Padding(12, 12, 6, 12);
        browserSplitContainer.Panel2.Controls.Add(entryListView);
        browserSplitContainer.Panel2.Padding = new Padding(6, 12, 12, 12);
        browserSplitContainer.Size = new Size(1184, 584);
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
        folderTreeView.Size = new Size(292, 560);
        folderTreeView.TabIndex = 0;
        folderTreeView.BeforeExpand += FolderTreeView_BeforeExpand;
        folderTreeView.AfterSelect += FolderTreeView_AfterSelect;
        folderTreeView.ItemDrag += FolderTreeView_ItemDrag;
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
        treeContextMenuStrip.Size = new Size(160, 236);
        treeContextMenuStrip.Opening += TreeContextMenuStrip_Opening;
        // 
        // treeRefreshToolStripMenuItem
        // 
        treeRefreshToolStripMenuItem.Name = "treeRefreshToolStripMenuItem";
        treeRefreshToolStripMenuItem.Size = new Size(147, 22);
        treeRefreshToolStripMenuItem.Text = "Refresh";
        treeRefreshToolStripMenuItem.Click += RefreshToolStripMenuItem_Click;
        // 
        // treeNewFolderToolStripMenuItem
        // 
        treeNewFolderToolStripMenuItem.Name = "treeNewFolderToolStripMenuItem";
        treeNewFolderToolStripMenuItem.Size = new Size(147, 22);
        treeNewFolderToolStripMenuItem.Text = "New Folder...";
        treeNewFolderToolStripMenuItem.Click += TreeNewFolderToolStripMenuItem_Click;
        // 
        // treeNewTextFileToolStripMenuItem
        // 
        treeNewTextFileToolStripMenuItem.Name = "treeNewTextFileToolStripMenuItem";
        treeNewTextFileToolStripMenuItem.Size = new Size(159, 22);
        treeNewTextFileToolStripMenuItem.Text = "New Text File...";
        treeNewTextFileToolStripMenuItem.Click += TreeNewTextFileToolStripMenuItem_Click;
        // 
        // treeImportFileToolStripMenuItem
        // 
        treeImportFileToolStripMenuItem.Name = "treeImportFileToolStripMenuItem";
        treeImportFileToolStripMenuItem.Size = new Size(159, 22);
        treeImportFileToolStripMenuItem.Text = "Import File...";
        treeImportFileToolStripMenuItem.Click += TreeImportFileToolStripMenuItem_Click;
        // 
        // treeImportFolderToolStripMenuItem
        // 
        treeImportFolderToolStripMenuItem.Name = "treeImportFolderToolStripMenuItem";
        treeImportFolderToolStripMenuItem.Size = new Size(159, 22);
        treeImportFolderToolStripMenuItem.Text = "Import Folder...";
        treeImportFolderToolStripMenuItem.Click += TreeImportFolderToolStripMenuItem_Click;
        // 
        // treeCopyToolStripMenuItem
        // 
        treeCopyToolStripMenuItem.Name = "treeCopyToolStripMenuItem";
        treeCopyToolStripMenuItem.Size = new Size(159, 22);
        treeCopyToolStripMenuItem.Text = "Copy To...";
        treeCopyToolStripMenuItem.Click += TreeCopyToolStripMenuItem_Click;
        // 
        // treeMoveToolStripMenuItem
        // 
        treeMoveToolStripMenuItem.Name = "treeMoveToolStripMenuItem";
        treeMoveToolStripMenuItem.Size = new Size(159, 22);
        treeMoveToolStripMenuItem.Text = "Move To...";
        treeMoveToolStripMenuItem.Click += TreeMoveToolStripMenuItem_Click;
        // 
        // treeRenameToolStripMenuItem
        // 
        treeRenameToolStripMenuItem.Name = "treeRenameToolStripMenuItem";
        treeRenameToolStripMenuItem.Size = new Size(159, 22);
        treeRenameToolStripMenuItem.Text = "Rename...";
        treeRenameToolStripMenuItem.Click += TreeRenameToolStripMenuItem_Click;
        // 
        // treeDeleteToolStripMenuItem
        // 
        treeDeleteToolStripMenuItem.Name = "treeDeleteToolStripMenuItem";
        treeDeleteToolStripMenuItem.Size = new Size(159, 22);
        treeDeleteToolStripMenuItem.Text = "Delete";
        treeDeleteToolStripMenuItem.Click += TreeDeleteToolStripMenuItem_Click;
        // 
        // treePropertiesToolStripMenuItem
        // 
        treePropertiesToolStripMenuItem.Name = "treePropertiesToolStripMenuItem";
        treePropertiesToolStripMenuItem.Size = new Size(159, 22);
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
        entryListView.HideSelection = false;
        entryListView.Location = new Point(6, 12);
        entryListView.MultiSelect = false;
        entryListView.Name = "entryListView";
        entryListView.Size = new Size(860, 560);
        entryListView.TabIndex = 0;
        entryListView.UseCompatibleStateImageBehavior = false;
        entryListView.View = View.Details;
        entryListView.ItemDrag += EntryListView_ItemDrag;
        entryListView.ItemActivate += EntryListView_ItemActivate;
        entryListView.SelectedIndexChanged += EntryListView_SelectedIndexChanged;
        entryListView.MouseDown += EntryListView_MouseDown;
        entryListView.DragDrop += EntryListView_DragDrop;
        entryListView.DragEnter += EntryListView_DragEnter;
        entryListView.DragOver += EntryListView_DragOver;
        entryListView.KeyDown += EntryListView_KeyDown;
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
        listContextMenuStrip.Size = new Size(160, 302);
        listContextMenuStrip.Opening += ListContextMenuStrip_Opening;
        // 
        // listOpenToolStripMenuItem
        // 
        listOpenToolStripMenuItem.Name = "listOpenToolStripMenuItem";
        listOpenToolStripMenuItem.Size = new Size(147, 22);
        listOpenToolStripMenuItem.Text = "Open";
        listOpenToolStripMenuItem.Click += OpenToolStripMenuItem_Click;
        // 
        // listEditTextToolStripMenuItem
        // 
        listEditTextToolStripMenuItem.Name = "listEditTextToolStripMenuItem";
        listEditTextToolStripMenuItem.Size = new Size(159, 22);
        listEditTextToolStripMenuItem.Text = "Edit Text...";
        listEditTextToolStripMenuItem.Click += EditTextToolStripMenuItem_Click;
        // 
        // listExportToolStripMenuItem
        // 
        listExportToolStripMenuItem.Name = "listExportToolStripMenuItem";
        listExportToolStripMenuItem.Size = new Size(159, 22);
        listExportToolStripMenuItem.Text = "Export...";
        listExportToolStripMenuItem.Click += ExportToolStripMenuItem_Click;
        // 
        // listCopyToolStripMenuItem
        // 
        listCopyToolStripMenuItem.Name = "listCopyToolStripMenuItem";
        listCopyToolStripMenuItem.Size = new Size(159, 22);
        listCopyToolStripMenuItem.Text = "Copy To...";
        listCopyToolStripMenuItem.Click += CopyToolStripMenuItem_Click;
        // 
        // listMoveToolStripMenuItem
        // 
        listMoveToolStripMenuItem.Name = "listMoveToolStripMenuItem";
        listMoveToolStripMenuItem.Size = new Size(159, 22);
        listMoveToolStripMenuItem.Text = "Move To...";
        listMoveToolStripMenuItem.Click += MoveToolStripMenuItem_Click;
        // 
        // listRenameToolStripMenuItem
        // 
        listRenameToolStripMenuItem.Name = "listRenameToolStripMenuItem";
        listRenameToolStripMenuItem.Size = new Size(159, 22);
        listRenameToolStripMenuItem.Text = "Rename...";
        listRenameToolStripMenuItem.Click += RenameToolStripMenuItem_Click;
        // 
        // listNewFolderToolStripMenuItem
        // 
        listNewFolderToolStripMenuItem.Name = "listNewFolderToolStripMenuItem";
        listNewFolderToolStripMenuItem.Size = new Size(159, 22);
        listNewFolderToolStripMenuItem.Text = "New Folder...";
        listNewFolderToolStripMenuItem.Click += NewFolderToolStripMenuItem_Click;
        // 
        // listNewTextFileToolStripMenuItem
        // 
        listNewTextFileToolStripMenuItem.Name = "listNewTextFileToolStripMenuItem";
        listNewTextFileToolStripMenuItem.Size = new Size(159, 22);
        listNewTextFileToolStripMenuItem.Text = "New Text File...";
        listNewTextFileToolStripMenuItem.Click += NewTextFileToolStripMenuItem_Click;
        // 
        // listImportFileToolStripMenuItem
        // 
        listImportFileToolStripMenuItem.Name = "listImportFileToolStripMenuItem";
        listImportFileToolStripMenuItem.Size = new Size(159, 22);
        listImportFileToolStripMenuItem.Text = "Import File...";
        listImportFileToolStripMenuItem.Click += ImportFileToolStripMenuItem_Click;
        // 
        // listImportFolderToolStripMenuItem
        // 
        listImportFolderToolStripMenuItem.Name = "listImportFolderToolStripMenuItem";
        listImportFolderToolStripMenuItem.Size = new Size(159, 22);
        listImportFolderToolStripMenuItem.Text = "Import Folder...";
        listImportFolderToolStripMenuItem.Click += ImportFolderToolStripMenuItem_Click;
        // 
        // listDeleteToolStripMenuItem
        // 
        listDeleteToolStripMenuItem.Name = "listDeleteToolStripMenuItem";
        listDeleteToolStripMenuItem.Size = new Size(159, 22);
        listDeleteToolStripMenuItem.Text = "Delete";
        listDeleteToolStripMenuItem.Click += DeleteToolStripMenuItem_Click;
        // 
        // listPropertiesToolStripMenuItem
        // 
        listPropertiesToolStripMenuItem.Name = "listPropertiesToolStripMenuItem";
        listPropertiesToolStripMenuItem.Size = new Size(159, 22);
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
        pathToolStripStatusLabel.Size = new Size(39, 17);
        pathToolStripStatusLabel.Text = "Path: /";
        // 
        // itemsToolStripStatusLabel
        // 
        itemsToolStripStatusLabel.Name = "itemsToolStripStatusLabel";
        itemsToolStripStatusLabel.Padding = new Padding(24, 0, 0, 0);
        itemsToolStripStatusLabel.Size = new Size(72, 17);
        itemsToolStripStatusLabel.Text = "Items: 0";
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
}
