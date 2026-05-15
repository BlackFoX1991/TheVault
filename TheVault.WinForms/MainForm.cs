namespace TheVault.WinForms;

public partial class MainForm : Form
{
    private readonly Dictionary<string, VaultDirectoryView> _directoryCache = new(StringComparer.Ordinal);
    private readonly Dictionary<string, TreeNode> _treeNodesByPath = new(StringComparer.Ordinal);
    private readonly List<OpenedFileSession> _openedFileSessions = new();
    private readonly HashSet<string> _dragImportPaths = new(StringComparer.OrdinalIgnoreCase);
    private readonly string _temporaryWorkspaceRoot;
    private VaultSessionContext _sessionContext;
    private VaultDirectoryView? _currentDirectoryView;
    private string _rootPath = "/";
    private string _currentPath = "/";
    private string _rootNodeText = "Vault";
    private bool _initialized;
    private bool _suppressTreeSelection;

    public MainForm(VaultSessionContext sessionContext)
    {
        _sessionContext = sessionContext ?? throw new ArgumentNullException(nameof(sessionContext));
        _temporaryWorkspaceRoot = Path.Combine(Path.GetTempPath(), "TheVault.GUI");

        InitializeComponent();
        InitializeWindowLayoutPersistence();
        CleanupTemporaryWorkspace();

        this.aboutToolStripMenuItem.Click += AboutToolStripMenuItem_Click;
    }

    private void AboutToolStripMenuItem_Click(object? sender, EventArgs e)
    {
        var abt = new AboutDiag();
        abt.ShowDialog(this);
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        if (_initialized)
        {
            return;
        }

        _initialized = true;
        if (!LoadVaultStructure(null))
        {
            Close();
        }
    }

    private void ConnectToolStripMenuItem_Click(object? sender, EventArgs e)
    {
        using StartupWizardForm wizardForm = new StartupWizardForm(_sessionContext.Toolkit, _sessionContext.Connection);
        if (wizardForm.ShowDialog(this) != DialogResult.OK || wizardForm.SessionContext is null)
        {
            return;
        }

        _sessionContext = wizardForm.SessionContext;
        LoadVaultStructure(null);
    }

    private void SessionInfoToolStripMenuItem_Click(object? sender, EventArgs e)
    {
        VaultOverview overview = _sessionContext.Overview;
        VaultSessionInfo sessionInfo = _sessionContext.SessionInfo;
        string message =
            $"Vault folder: {overview.VaultPath}{Environment.NewLine}" +
            $"Current path: {_currentPath}{Environment.NewLine}" +
            $"Actor: {overview.ActorName} ({overview.ActorId}){Environment.NewLine}" +
            $"Owner ID: {overview.OwnerId}{Environment.NewLine}" +
            $"Key path: {sessionInfo.KeyPath}{Environment.NewLine}" +
            $"Format: {overview.Format} v{overview.Version}{Environment.NewLine}" +
            $"Content compression: {overview.ContentCompression}{Environment.NewLine}" +
            $"Nodes: {overview.NodeCount} | Users: {overview.UserCount} | Journal entries: {overview.JournalCount}{Environment.NewLine}" +
            $"Created: {overview.CreatedUtc}";

        MessageBox.Show(this, message, "Session Information", MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    private void AddSessionInfoRow(string key, string value)
    {
        ListViewItem item = new ListViewItem(key);
        item.SubItems.Add(value ?? string.Empty);

        lvwSessionInfo.Items.Add(item);
    }


    private void UsersToolStripMenuItem_Click(object? sender, EventArgs e)
    {
        if (!TryRunOperationAsync("Loading Users", "Loading users known to the vault...", () => _sessionContext.Client.GetUsersAsync(), out IReadOnlyList<VaultUserView> users))
        {
            return;
        }

        using UsersDialog dialog = new UsersDialog(users);
        dialog.ShowDialog(this);
    }

    private void GenerateKeyToolStripMenuItem_Click(object? sender, EventArgs e)
    {
        using GenerateKeyDialog dialog = new GenerateKeyDialog();
        if (dialog.ShowDialog(this) != DialogResult.OK || dialog.Request is null)
        {
            return;
        }

        if (!TryRunOperationAsync("Generating Key", "Generating the encrypted key container...", () => _sessionContext.Toolkit.GenerateKeyAsync(dialog.Request), out KeyGenerationResult result))
        {
            return;
        }

        MessageBox.Show(
            this,
            $"Key container: {result.KeyPath}{Environment.NewLine}" +
            $"Public key: {result.PublicKeyPath}{Environment.NewLine}" +
            $"Key ID: {result.KeyId}",
            "Key Generated",
            MessageBoxButtons.OK,
            MessageBoxIcon.Information);
    }

    private void ProtectKeyToolStripMenuItem_Click(object? sender, EventArgs e)
    {
        using ProtectKeyDialog dialog = new ProtectKeyDialog();
        if (dialog.ShowDialog(this) != DialogResult.OK || dialog.Request is null)
        {
            return;
        }

        if (!TryRunOperationAsync("Protecting Key", "Creating the protected key container...", () => _sessionContext.Toolkit.ProtectKeyAsync(dialog.Request), out ProtectedKeyResult result))
        {
            return;
        }

        MessageBox.Show(
            this,
            $"Protected key container: {result.KeyPath}{Environment.NewLine}" +
            $"Public key: {result.PublicKeyPath}",
            "Key Protected",
            MessageBoxButtons.OK,
            MessageBoxIcon.Information);
    }

    private void ExportPublicKeyToolStripMenuItem_Click(object? sender, EventArgs e)
    {
        string? initialKeyPath = _sessionContext.Connection.KeyPath ?? _sessionContext.SessionInfo.KeyPath;
        using ExportPublicKeyDialog dialog = new ExportPublicKeyDialog(initialKeyPath);
        if (dialog.ShowDialog(this) != DialogResult.OK || dialog.Request is null)
        {
            return;
        }

        if (!TryRunOperationAsync("Exporting Public Key", "Exporting the public key from the key container...", () => _sessionContext.Toolkit.ExportPublicKeyAsync(dialog.Request), out PublicKeyExportResult result))
        {
            return;
        }

        MessageBox.Show(
            this,
            $"Public key path: {result.OutputPath}{Environment.NewLine}" +
            $"Key ID: {result.KeyId}",
            "Public Key Exported",
            MessageBoxButtons.OK,
            MessageBoxIcon.Information);
    }

    private void ExitToolStripMenuItem_Click(object? sender, EventArgs e)
    {
        Close();
    }

    private void RefreshToolStripMenuItem_Click(object? sender, EventArgs e)
    {
        LoadVaultStructure(_currentPath);
    }

    private void UpToolStripMenuItem_Click(object? sender, EventArgs e)
    {
        if (_currentPath == _rootPath)
        {
            return;
        }

        NavigateToDirectory(VaultPathUtility.GetParent(_currentPath));
    }

    private void NewFolderToolStripMenuItem_Click(object? sender, EventArgs e)
    {
        CreateFolder(_currentPath);
    }

    private void NewTextFileToolStripMenuItem_Click(object? sender, EventArgs e)
    {
        CreateTextFile(_currentPath);
    }

    private void ImportFileToolStripMenuItem_Click(object? sender, EventArgs e)
    {
        ImportFiles(_currentPath);
    }

    private void ImportFolderToolStripMenuItem_Click(object? sender, EventArgs e)
    {
        ImportFolder(_currentPath);
    }

    private void OpenToolStripMenuItem_Click(object? sender, EventArgs e)
    {
        OpenSelectedEntry();
    }

    private void ExportToolStripMenuItem_Click(object? sender, EventArgs e)
    {
        ExportSelectedFile();
    }

    private void EditTextToolStripMenuItem_Click(object? sender, EventArgs e)
    {
        EditSelectedTextFile();
    }

    private void CopyToolStripMenuItem_Click(object? sender, EventArgs e)
    {
        VaultEntryView? entry = GetSelectedEntry();
        if (entry is not null)
        {
            RunPathOperation(PathOperationMode.Copy, entry.Path);
        }
    }

    private void MoveToolStripMenuItem_Click(object? sender, EventArgs e)
    {
        VaultEntryView? entry = GetSelectedEntry();
        if (entry is not null)
        {
            RunPathOperation(PathOperationMode.Move, entry.Path);
        }
    }

    private void RenameToolStripMenuItem_Click(object? sender, EventArgs e)
    {
        VaultEntryView? entry = GetSelectedEntry();
        if (entry is not null)
        {
            RunPathOperation(PathOperationMode.Rename, entry.Path);
        }
    }

    private void DeleteToolStripMenuItem_Click(object? sender, EventArgs e)
    {
        VaultEntryView? entry = GetSelectedEntry();
        if (entry is null)
        {
            return;
        }

        DeletePath(entry.Path);
    }

    private void PropertiesToolStripMenuItem_Click(object? sender, EventArgs e)
    {
        string path = GetPropertiesPath();
        ShowProperties(path);
    }

    private void TreeNewFolderToolStripMenuItem_Click(object? sender, EventArgs e)
    {
        CreateFolder(GetSelectedTreePath() ?? _currentPath);
    }

    private void TreeImportFileToolStripMenuItem_Click(object? sender, EventArgs e)
    {
        ImportFiles(GetSelectedTreePath() ?? _currentPath);
    }

    private void TreeImportFolderToolStripMenuItem_Click(object? sender, EventArgs e)
    {
        ImportFolder(GetSelectedTreePath() ?? _currentPath);
    }

    private void TreeNewTextFileToolStripMenuItem_Click(object? sender, EventArgs e)
    {
        CreateTextFile(GetSelectedTreePath() ?? _currentPath);
    }

    private void TreeCopyToolStripMenuItem_Click(object? sender, EventArgs e)
    {
        string? path = GetSelectedTreePath();
        if (path is not null && path != _rootPath)
        {
            RunPathOperation(PathOperationMode.Copy, path);
        }
    }

    private void TreeMoveToolStripMenuItem_Click(object? sender, EventArgs e)
    {
        string? path = GetSelectedTreePath();
        if (path is not null && path != _rootPath)
        {
            RunPathOperation(PathOperationMode.Move, path);
        }
    }

    private void TreeRenameToolStripMenuItem_Click(object? sender, EventArgs e)
    {
        string? path = GetSelectedTreePath();
        if (path is not null && path != _rootPath)
        {
            RunPathOperation(PathOperationMode.Rename, path);
        }
    }

    private void TreeDeleteToolStripMenuItem_Click(object? sender, EventArgs e)
    {
        string? path = GetSelectedTreePath();
        if (path is not null)
        {
            DeletePath(path);
        }
    }

    private void TreePropertiesToolStripMenuItem_Click(object? sender, EventArgs e)
    {
        string? path = GetSelectedTreePath();
        if (path is not null)
        {
            ShowProperties(path);
        }
    }

    private void FolderTreeView_BeforeExpand(object? sender, TreeViewCancelEventArgs e)
    {
        if (e.Node is null || e.Node.Tag is not VaultDirectoryNodeTag tag)
        {
            return;
        }

        if (tag.ChildrenLoaded)
        {
            return;
        }

        VaultDirectoryView resolvedDirectory;
        if (!_directoryCache.TryGetValue(tag.Path, out VaultDirectoryView? cachedDirectory) || cachedDirectory is null)
        {
            if (!TryRunOperationAsync("Loading Folder", "Loading folder contents...", () => _sessionContext.Client.BrowseDirectoryAsync(tag.Path), out VaultDirectoryView loadedDirectory))
            {
                e.Cancel = true;
                return;
            }

            resolvedDirectory = loadedDirectory;
            _directoryCache[tag.Path] = resolvedDirectory;
        }
        else
        {
            resolvedDirectory = cachedDirectory;
        }

        PopulateDirectoryNode(e.Node, resolvedDirectory, true);
    }

    private void FolderTreeView_AfterSelect(object? sender, TreeViewEventArgs e)
    {
        if (_suppressTreeSelection || e.Node is null || e.Node.Tag is not VaultDirectoryNodeTag tag)
        {
            return;
        }

        NavigateToDirectory(tag.Path, false);
    }

    private void FolderTreeView_NodeMouseClick(object? sender, TreeNodeMouseClickEventArgs e)
    {
        if (e.Button == MouseButtons.Right)
        {
            folderTreeView.SelectedNode = e.Node;
        }
    }

    private void FolderTreeView_ItemDrag(object? sender, ItemDragEventArgs e)
    {
        if (e.Item is not TreeNode node || node.Tag is not VaultDirectoryNodeTag tag || tag.Path == _rootPath)
        {
            return;
        }

        StartInternalDrag(BuildDragPayloadForPath(tag.Path));
    }

    private void FolderTreeView_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.KeyCode == Keys.F5)
        {
            LoadVaultStructure(_currentPath);
            e.Handled = true;
            return;
        }

        if (e.KeyCode == Keys.Delete)
        {
            string? treePath = GetSelectedTreePath();
            if (treePath is not null && treePath != _rootPath)
            {
                DeletePath(treePath);
                e.Handled = true;
            }

            return;
        }

        if (e.KeyCode == Keys.F2)
        {
            string? treePath = GetSelectedTreePath();
            if (treePath is not null && treePath != _rootPath)
            {
                RunPathOperation(PathOperationMode.Rename, treePath);
                e.Handled = true;
            }

            return;
        }

        if (e.Alt && e.KeyCode == Keys.Enter)
        {
            string? treePath = GetSelectedTreePath();
            if (treePath is not null)
            {
                ShowProperties(treePath);
                e.Handled = true;
            }
        }
    }

    private void EntryListView_ItemActivate(object? sender, EventArgs e)
    {
        OpenSelectedEntry();
    }

    private void EntryListView_MouseDown(object? sender, MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Right)
        {
            return;
        }

        ListViewItem? hitItem = entryListView.GetItemAt(e.X, e.Y);
        if (hitItem is null)
        {
            entryListView.SelectedItems.Clear();
        }
        else if (!hitItem.Selected)
        {
            entryListView.SelectedItems.Clear();
            hitItem.Selected = true;
        }
    }

    private void EntryListView_ItemDrag(object? sender, ItemDragEventArgs e)
    {
        VaultEntryView? entry = GetSelectedEntry();
        if (entry is null)
        {
            return;
        }

        StartInternalDrag(BuildDragPayloadForEntry(entry));
    }

    private void EntryListView_SelectedIndexChanged(object? sender, EventArgs e)
    {
        UpdateActionStates();
    }

    private void EntryListView_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Enter)
        {
            OpenSelectedEntry();
            e.Handled = true;
            return;
        }

        if (e.KeyCode == Keys.Delete)
        {
            VaultEntryView? entry = GetSelectedEntry();
            if (entry is not null)
            {
                DeletePath(entry.Path);
                e.Handled = true;
            }

            return;
        }

        if (e.KeyCode == Keys.F2)
        {
            VaultEntryView? entry = GetSelectedEntry();
            if (entry is not null)
            {
                RunPathOperation(PathOperationMode.Rename, entry.Path);
                e.Handled = true;
            }

            return;
        }

        if (e.KeyCode == Keys.F5)
        {
            LoadVaultStructure(_currentPath);
            e.Handled = true;
            return;
        }

        if (e.Alt && e.KeyCode == Keys.Enter)
        {
            ShowProperties(GetPropertiesPath());
            e.Handled = true;
        }
    }

    private void TreeContextMenuStrip_Opening(object? sender, CancelEventArgs e)
    {
        UpdateActionStates();
    }

    private void ListContextMenuStrip_Opening(object? sender, CancelEventArgs e)
    {
        UpdateActionStates();
    }

    private void FolderTreeView_DragEnter(object? sender, DragEventArgs e)
    {
        HandleTreeDragOver(e);
    }

    private void FolderTreeView_DragOver(object? sender, DragEventArgs e)
    {
        HandleTreeDragOver(e);
    }

    private void FolderTreeView_DragDrop(object? sender, DragEventArgs e)
    {
        if (!TryResolveTreeDropTargetPath(e, out string targetDirectory))
        {
            return;
        }

        HandleDrop(targetDirectory, e);
    }

    private void EntryListView_DragEnter(object? sender, DragEventArgs e)
    {
        HandleListDragOver(e);
    }

    private void EntryListView_DragOver(object? sender, DragEventArgs e)
    {
        HandleListDragOver(e);
    }

    private void EntryListView_DragDrop(object? sender, DragEventArgs e)
    {
        if (!TryResolveListDropTargetPath(e, out string targetDirectory))
        {
            return;
        }

        HandleDrop(targetDirectory, e);
    }

    private bool LoadVaultStructure(string? targetPath)
    {
        if (!TryRunOperationAsync("Loading Vault", "Loading folders and files...", () => BuildLoadSnapshotAsync(targetPath), out VaultLoadSnapshot snapshot))
        {
            return false;
        }

        _sessionContext.UpdateMetadata(snapshot.Overview, snapshot.SessionInfo);
        _directoryCache.Clear();
        foreach (KeyValuePair<string, VaultDirectoryView> pair in snapshot.Directories)
        {
            _directoryCache[pair.Key] = pair.Value;
        }

        _rootPath = snapshot.RootPath;
        _rootNodeText = snapshot.RootNodeText;
        RebuildTree(snapshot.TargetPath);
        DisplayDirectory(snapshot.TargetPath, snapshot.Directories[snapshot.TargetPath], true);
        
        return true;
    }

    private async Task<VaultLoadSnapshot> BuildLoadSnapshotAsync(string? targetPath)
    {
        VaultOverview overview = await _sessionContext.Client.GetOverviewAsync();
        VaultSessionInfo sessionInfo = await _sessionContext.Client.GetSessionInfoAsync();

        string preferredTarget = VaultPathUtility.Normalize(targetPath ?? await _sessionContext.Client.GetPreferredStartDirectoryAsync());
        string rootPath = "/";
        VaultNodeDetails rootDetails;
        VaultDirectoryView rootDirectory;

        try
        {
            rootDetails = await _sessionContext.Client.GetNodeDetailsAsync(rootPath);
            rootDirectory = await _sessionContext.Client.BrowseDirectoryAsync(rootPath);
        }
        catch
        {
            rootPath = VaultPathUtility.Normalize(await _sessionContext.Client.GetPreferredStartDirectoryAsync());
            rootDetails = await _sessionContext.Client.GetNodeDetailsAsync(rootPath);
            rootDirectory = await _sessionContext.Client.BrowseDirectoryAsync(rootPath);
            if (!VaultPathUtility.IsDescendantOrSelf(rootPath, preferredTarget))
            {
                preferredTarget = rootPath;
            }
        }

        string resolvedTarget = preferredTarget;
        while (true)
        {
            try
            {
                Dictionary<string, VaultDirectoryView> directories = await LoadDirectoryChainAsync(rootPath, rootDirectory, resolvedTarget);
                string rootNodeText = rootPath == "/" ? "Vault" : string.IsNullOrWhiteSpace(rootDetails.Name) ? VaultPathUtility.GetName(rootPath) : rootDetails.Name;
                return new VaultLoadSnapshot(rootPath, resolvedTarget, rootNodeText, overview, sessionInfo, directories);
            }
            catch when (resolvedTarget != rootPath)
            {
                resolvedTarget = VaultPathUtility.GetParent(resolvedTarget);
            }
        }
    }

    private async Task<Dictionary<string, VaultDirectoryView>> LoadDirectoryChainAsync(string rootPath, VaultDirectoryView rootDirectory, string targetPath)
    {
        Dictionary<string, VaultDirectoryView> directories = new(StringComparer.Ordinal)
        {
            [rootPath] = rootDirectory
        };

        foreach (string path in VaultPathUtility.GetChain(rootPath, targetPath).Skip(1))
        {
            directories[path] = await _sessionContext.Client.BrowseDirectoryAsync(path);
        }

        return directories;
    }

    private void RebuildTree(string selectedPath)
    {
        folderTreeView.BeginUpdate();
        folderTreeView.Nodes.Clear();
        _treeNodesByPath.Clear();

        TreeNode rootNode = CreateDirectoryNode(_rootPath, _rootNodeText);
        folderTreeView.Nodes.Add(rootNode);
        _treeNodesByPath[_rootPath] = rootNode;

        if (_directoryCache.TryGetValue(_rootPath, out VaultDirectoryView? rootDirectory) && rootDirectory is not null)
        {
            PopulateDirectoryNode(rootNode, rootDirectory, true);
        }

        EnsureTreePathExists(selectedPath, true);
        rootNode.Expand();
        folderTreeView.EndUpdate();
    }

    private TreeNode CreateDirectoryNode(string path, string text)
    {
        TreeNode node = new TreeNode(text)
        {
            Tag = new VaultDirectoryNodeTag(path)
        };

        AddPlaceholderChild(node);
        return node;
    }

    private void AddPlaceholderChild(TreeNode node)
    {
        node.Nodes.Clear();
        node.Nodes.Add(new TreeNode("Loading..."));
    }

    private void PopulateDirectoryNode(TreeNode node, VaultDirectoryView directory, bool forceRefresh)
    {
        if (node.Tag is not VaultDirectoryNodeTag tag)
        {
            return;
        }

        if (tag.ChildrenLoaded && !forceRefresh)
        {
            return;
        }

        node.Nodes.Clear();
        List<VaultEntryView> childDirectories = directory.Entries
            .Where(IsDirectory)
            .OrderBy(entry => entry.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();

        foreach (VaultEntryView entry in childDirectories)
        {
            TreeNode childNode = CreateDirectoryNode(entry.Path, entry.Name);
            node.Nodes.Add(childNode);
            _treeNodesByPath[entry.Path] = childNode;
        }

        tag.ChildrenLoaded = true;
    }

    private void EnsureTreePathExists(string path, bool expandParents)
    {
        IReadOnlyList<string> chain = VaultPathUtility.GetChain(_rootPath, path);
        for (int index = 1; index < chain.Count; index++)
        {
            string parentPath = chain[index - 1];
            string currentPath = chain[index];
            TreeNode parentNode = _treeNodesByPath[parentPath];

            if (_directoryCache.TryGetValue(parentPath, out VaultDirectoryView? parentDirectory) && parentDirectory is not null)
            {
                PopulateDirectoryNode(parentNode, parentDirectory, false);
            }

            if (!_treeNodesByPath.TryGetValue(currentPath, out TreeNode? currentNode))
            {
                currentNode = CreateDirectoryNode(currentPath, VaultPathUtility.GetName(currentPath));
                parentNode.Nodes.Add(currentNode);
                _treeNodesByPath[currentPath] = currentNode;
            }

            if (_directoryCache.TryGetValue(currentPath, out VaultDirectoryView? currentDirectory) && currentDirectory is not null)
            {
                PopulateDirectoryNode(currentNode, currentDirectory, false);
            }

            if (expandParents)
            {
                parentNode.Expand();
            }
        }
    }

    private bool NavigateToDirectory(string path, bool selectTreeNode = true)
    {
        string normalizedPath = VaultPathUtility.Normalize(path);
        if (!VaultPathUtility.IsDescendantOrSelf(_rootPath, normalizedPath))
        {
            normalizedPath = _rootPath;
        }

        VaultDirectoryView resolvedDirectory;
        if (!_directoryCache.TryGetValue(normalizedPath, out VaultDirectoryView? cachedDirectory) || cachedDirectory is null)
        {
            if (!TryRunOperationAsync("Loading Folder", "Loading folder contents...", () => _sessionContext.Client.BrowseDirectoryAsync(normalizedPath), out VaultDirectoryView loadedDirectory))
            {
                return false;
            }

            resolvedDirectory = loadedDirectory;
            _directoryCache[normalizedPath] = resolvedDirectory;
        }
        else
        {
            resolvedDirectory = cachedDirectory;
        }

        EnsureTreePathExists(normalizedPath, true);
        DisplayDirectory(normalizedPath, resolvedDirectory, selectTreeNode);
        return true;
    }

    private void DisplayDirectory(string path, VaultDirectoryView directory, bool selectTreeNode)
    {
        _currentPath = path;
        _currentDirectoryView = directory;

        entryListView.BeginUpdate();
        entryListView.Items.Clear();

        List<VaultEntryView> orderedEntries = directory.Entries
            .OrderByDescending(IsDirectory)
            .ThenBy(entry => entry.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();

        foreach (VaultEntryView entry in orderedEntries)
        {
            ListViewItem item = new ListViewItem(entry.Name);
            item.SubItems.Add(IsDirectory(entry) ? "Folder" : entry.Type);
            item.SubItems.Add(FormatSize(entry));
            item.SubItems.Add(entry.ModifiedUtc);
            item.SubItems.Add(BuildAccessText(entry));
            item.Tag = entry;
            entryListView.Items.Add(item);
        }

        entryListView.EndUpdate();
        pathToolStripStatusLabel.Text = $"Path: {VaultPathUtility.GetDisplayPath(path)}";
        itemsToolStripStatusLabel.Text = $"Items: {directory.Entries.Count}";

        if (selectTreeNode && _treeNodesByPath.TryGetValue(path, out TreeNode? node))
        {
            _suppressTreeSelection = true;
            folderTreeView.SelectedNode = node;
            node.EnsureVisible();
            _suppressTreeSelection = false;
        }

        UpdateWindowTitle();
        UpdateActionStates();
    }

    private void UpdateWindowTitle()
    {
        Text = $"TheVault Explorer - [{_sessionContext.Client.Connection.VaultPath}] :: {VaultPathUtility.GetDisplayPath(_currentPath)}";
    }

    private void OpenSelectedEntry()
    {
        VaultEntryView? entry = GetSelectedEntry();
        if (entry is null)
        {
            return;
        }

        if (IsDirectory(entry))
        {
            NavigateToDirectory(entry.Path);
            return;
        }

        OpenFileExternally(entry);
    }

    private void OpenFileExternally(VaultEntryView entry)
    {
        try
        {
            string tempDirectory = Path.Combine(_temporaryWorkspaceRoot, Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDirectory);

            string tempFilePath = Path.Combine(tempDirectory, entry.Name);
            ProgressDialog.Execute(this, "Opening File", "Exporting the file to a temporary location...", options => _sessionContext.Client.ExportFileAsync(entry.Path, tempFilePath, options));

            string originalHash = ComputeFileHash(tempFilePath);
            ProcessStartInfo startInfo = new ProcessStartInfo(tempFilePath)
            {
                UseShellExecute = true
            };

            Process? process = Process.Start(startInfo);
            if (process is null)
            {
                MessageBox.Show(this, $"The file was exported to:{Environment.NewLine}{tempFilePath}", "File Exported", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            process.EnableRaisingEvents = true;
            process.Exited += OpenedProcess_Exited;

            lock (_openedFileSessions)
            {
                _openedFileSessions.Add(new OpenedFileSession(process.Id, entry.Path, tempDirectory, tempFilePath, originalHash));
            }
        }
        catch (Exception ex)
        {
            ShowError("Open File", ex);
        }
    }

    private void OpenedProcess_Exited(object? sender, EventArgs e)
    {
        if (sender is not Process process)
        {
            return;
        }

        OpenedFileSession? session;
        lock (_openedFileSessions)
        {
            session = _openedFileSessions.FirstOrDefault(item => item.ProcessId == process.Id);
            if (session is not null)
            {
                _openedFileSessions.Remove(session);
            }
        }

        process.Dispose();
        if (session is null || IsDisposed || !IsHandleCreated)
        {
            return;
        }

        BeginInvoke(new Action(() => HandleOpenedFileSessionExit(session)));
    }

    private void HandleOpenedFileSessionExit(OpenedFileSession session)
    {
        if (!File.Exists(session.TempFilePath))
        {
            TryDeleteDirectory(session.TempDirectory);
            return;
        }

        string updatedHash = ComputeFileHash(session.TempFilePath);
        if (string.Equals(updatedHash, session.OriginalHash, StringComparison.OrdinalIgnoreCase))
        {
            TryDeleteDirectory(session.TempDirectory);
            return;
        }

        DialogResult result = MessageBox.Show(
            this,
            $"The file \"{Path.GetFileName(session.TempFilePath)}\" was modified while it was open.{Environment.NewLine}{Environment.NewLine}Do you want to import the updated file back into the vault?",
            "Re-import Modified File",
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Question);

        if (result != DialogResult.Yes)
        {
            MessageBox.Show(this, $"The modified local copy was kept at:{Environment.NewLine}{session.TempFilePath}", "Local Copy Kept", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        if (TryRunOperationAsync("Importing File", "Writing the modified file back to the vault...", options => _sessionContext.Client.WriteFromFileAsync(session.VaultPath, session.TempFilePath, options), out VaultNodeDetails _))
        {
            TryDeleteDirectory(session.TempDirectory);
            LoadVaultStructure(_currentPath);
        }
        else
        {
            MessageBox.Show(this, $"The re-import failed. The modified local copy was kept at:{Environment.NewLine}{session.TempFilePath}", "Re-import Failed", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private void CreateFolder(string parentPath)
    {
        if (!TryGetDirectoryForPath(parentPath, out VaultDirectoryView directory) || !directory.CanCreate)
        {
            return;
        }

        string? input = TextPromptDialog.Prompt(this, "New Folder", "Enter the new folder name or a relative vault path:");
        if (string.IsNullOrWhiteSpace(input))
        {
            return;
        }

        string folderPath = VaultPathUtility.Resolve(parentPath, input);
        if (TryRunOperationAsync("Creating Folder", "Creating the folder inside the vault...", options => _sessionContext.Client.CreateDirectoryAsync(folderPath, options), out VaultNodeDetails _))
        {
            LoadVaultStructure(folderPath);
        }
    }

    private void ImportDroppedPaths(string targetDirectory, IReadOnlyList<string> paths)
    {
        List<string> importPaths = paths
            .Where(path => !string.IsNullOrWhiteSpace(path))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (importPaths.Count == 0)
        {
            return;
        }

        if (!TryGetDirectoryForPath(targetDirectory, out VaultDirectoryView directory) || !directory.CanCreate)
        {
            MessageBox.Show(this, "The selected target folder does not allow creating or importing items.", "Drop Not Allowed", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        if (TryRunOperationAsync("Importing Dropped Items", "Encrypting and importing the dropped files and folders...", options => ImportPathsAsync(importPaths, targetDirectory, options)))
        {
            LoadVaultStructure(targetDirectory);
        }
    }

    private void CreateTextFile(string parentPath)
    {
        if (!TryGetDirectoryForPath(parentPath, out VaultDirectoryView directory) || !directory.CanCreate)
        {
            return;
        }

        string suggestedPath = VaultPathUtility.Combine(parentPath, "new-file.txt");
        using TextFileEditorDialog dialog = new TextFileEditorDialog(
            "New Text File",
            "Enter the vault path and the initial text content for the new file.",
            suggestedPath,
            string.Empty,
            allowPathEdit: true,
            allowSave: true,
            isText: true);

        if (dialog.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        if (TryRunOperationAsync("Writing Text File", "Creating the text file inside the vault...", options => _sessionContext.Client.WriteTextAsync(dialog.VaultPath, dialog.ContentText, options), out VaultNodeDetails _))
        {
            LoadVaultStructure(VaultPathUtility.GetParent(dialog.VaultPath));
        }
    }

    private void ImportFiles(string targetDirectory)
    {
        if (!TryGetDirectoryForPath(targetDirectory, out VaultDirectoryView directory) || !directory.CanCreate)
        {
            return;
        }

        using OpenFileDialog dialog = new OpenFileDialog
        {
            Title = "Import Files",
            CheckFileExists = true,
            Multiselect = true
        };

        if (dialog.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        if (TryRunOperationAsync("Importing Files", "Encrypting and importing the selected files...", options => ImportPathsAsync(dialog.FileNames, targetDirectory, options)))
        {
            LoadVaultStructure(targetDirectory);
        }
    }

    private void ImportFolder(string targetDirectory)
    {
        if (!TryGetDirectoryForPath(targetDirectory, out VaultDirectoryView directory) || !directory.CanCreate)
        {
            return;
        }

        using FolderBrowserDialog dialog = new FolderBrowserDialog
        {
            Description = "Select the folder to import into the vault.",
            ShowNewFolderButton = true,
            UseDescriptionForTitle = true
        };

        if (dialog.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        if (TryRunOperationAsync("Importing Folder", "Encrypting and importing the selected folder...", options => _sessionContext.Client.ImportAsync(dialog.SelectedPath, targetDirectory, options), out ImportResult _))
        {
            LoadVaultStructure(targetDirectory);
        }
    }

    private void ExportSelectedFile()
    {
        VaultEntryView? entry = GetSelectedEntry();
        if (entry is null || IsDirectory(entry))
        {
            return;
        }

        using SaveFileDialog dialog = new SaveFileDialog
        {
            Title = "Export File",
            FileName = entry.Name,
            OverwritePrompt = true
        };

        if (dialog.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        TryRunOperationAsync("Exporting File", "Decrypting and exporting the selected file...", options => _sessionContext.Client.ExportFileAsync(entry.Path, dialog.FileName, options), out FileExportResult _);
    }

    private void EditSelectedTextFile()
    {
        VaultEntryView? entry = GetSelectedEntry();
        if (entry is null || IsDirectory(entry))
        {
            return;
        }

        if (!TryRunOperationAsync("Loading File", "Reading the file content from the vault...", () => _sessionContext.Client.ReadFileContentAsync(entry.Path), out VaultFileContent content))
        {
            return;
        }

        string title = entry.CanWrite && content.IsText ? "Edit Text File" : "View Text File";
        string description = content.IsText
            ? "Review or edit the text content below."
            : "This file is not text content. The preview is read-only.";

        using TextFileEditorDialog dialog = new TextFileEditorDialog(
            title,
            description,
            entry.Path,
            content.DisplayText,
            allowPathEdit: false,
            allowSave: entry.CanWrite,
            isText: content.IsText);

        if (dialog.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        if (!entry.CanWrite || !content.IsText)
        {
            return;
        }

        if (TryRunOperationAsync("Saving Text File", "Writing the updated text content back to the vault...", options => _sessionContext.Client.WriteTextAsync(entry.Path, dialog.ContentText, options), out VaultNodeDetails _))
        {
            LoadVaultStructure(_currentPath);
        }
    }

    private void RunPathOperation(PathOperationMode mode, string sourcePath)
    {
        string normalizedSourcePath = VaultPathUtility.Normalize(sourcePath);
        if (normalizedSourcePath == _rootPath)
        {
            return;
        }

        using PathOperationDialog dialog = new PathOperationDialog(mode, normalizedSourcePath);
        if (dialog.ShowDialog(this) != DialogResult.OK || string.IsNullOrWhiteSpace(dialog.TargetPath))
        {
            return;
        }

        string targetPath = dialog.TargetPath;
        ExecutePathOperation(mode, normalizedSourcePath, targetPath);
    }

    private void DeletePath(string path)
    {
        string normalizedPath = VaultPathUtility.Normalize(path);
        if (normalizedPath == _rootPath)
        {
            return;
        }

        DialogResult result = MessageBox.Show(
            this,
            $"Delete \"{VaultPathUtility.GetDisplayPath(normalizedPath)}\" from the vault?",
            "Delete Item",
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Warning);

        if (result != DialogResult.Yes)
        {
            return;
        }

        string reloadPath = normalizedPath == _currentPath
            ? VaultPathUtility.GetParent(normalizedPath)
            : _currentPath;

        if (!VaultPathUtility.IsDescendantOrSelf(_rootPath, reloadPath))
        {
            reloadPath = _rootPath;
        }

        if (TryRunOperationAsync("Deleting Item", "Deleting the selected vault item...", options => _sessionContext.Client.DeleteAsync(normalizedPath, options)))
        {
            LoadVaultStructure(reloadPath);
        }
    }

    private void ShowProperties(string path)
    {
        using NodePropertiesDialog dialog = new NodePropertiesDialog(_sessionContext.Client, path);
        dialog.ShowDialog(this);
        if (dialog.PermissionsChanged)
        {
            LoadVaultStructure(_currentPath);
        }
    }

    private string GetPropertiesPath()
    {
        VaultEntryView? entry = GetSelectedEntry();
        return entry?.Path ?? GetSelectedTreePath() ?? _currentPath;
    }

    private string? GetSelectedTreePath()
    {
        return folderTreeView.SelectedNode?.Tag is VaultDirectoryNodeTag tag ? tag.Path : null;
    }

    private VaultEntryView? GetSelectedEntry()
    {
        return entryListView.SelectedItems.Count == 0 ? null : entryListView.SelectedItems[0].Tag as VaultEntryView;
    }

    private void UpdateActionStates()
    {
        VaultEntryView? selectedEntry = GetSelectedEntry();
        bool hasEntry = selectedEntry is not null;
        bool entryIsDirectory = hasEntry && IsDirectory(selectedEntry!);
        bool canOpenEntry = hasEntry && (entryIsDirectory || selectedEntry!.CanRead);
        bool canEditTextEntry = hasEntry && !entryIsDirectory && selectedEntry!.CanRead;
        bool canExportEntry = hasEntry && !entryIsDirectory && selectedEntry!.CanRead;
        bool canCopyEntry = hasEntry;
        bool canMoveEntry = hasEntry && selectedEntry!.CanDelete;
        bool canRenameEntry = canMoveEntry;
        bool canDeleteEntry = hasEntry && selectedEntry!.CanDelete;
        bool canCreate = _currentDirectoryView?.CanCreate == true;
        bool hasPropertiesTarget = hasEntry || folderTreeView.SelectedNode is not null || _currentDirectoryView is not null;
        bool canGoUp = _currentPath != _rootPath;

        refreshToolStripMenuItem.Enabled = true;
        refreshToolStripButton.Enabled = true;
        treeRefreshToolStripMenuItem.Enabled = true;

        upToolStripMenuItem.Enabled = canGoUp;
        upToolStripButton.Enabled = canGoUp;

        newFolderToolStripMenuItem.Enabled = canCreate;
        newFolderToolStripButton.Enabled = canCreate;
        newTextFileToolStripMenuItem.Enabled = canCreate;
        importFileToolStripMenuItem.Enabled = canCreate;
        importFileToolStripButton.Enabled = canCreate;
        importFolderToolStripMenuItem.Enabled = canCreate;
        importFolderToolStripButton.Enabled = canCreate;
        listNewFolderToolStripMenuItem.Enabled = canCreate;
        listNewTextFileToolStripMenuItem.Enabled = canCreate;
        listImportFileToolStripMenuItem.Enabled = canCreate;
        listImportFolderToolStripMenuItem.Enabled = canCreate;

        openToolStripMenuItem.Enabled = canOpenEntry;
        openToolStripButton.Enabled = canOpenEntry;
        editTextToolStripMenuItem.Enabled = canEditTextEntry;
        exportToolStripMenuItem.Enabled = canExportEntry;
        exportToolStripButton.Enabled = canExportEntry;
        copyToolStripMenuItem.Enabled = canCopyEntry;
        moveToolStripMenuItem.Enabled = canMoveEntry;
        renameToolStripMenuItem.Enabled = canRenameEntry;
        deleteToolStripMenuItem.Enabled = canDeleteEntry;
        listOpenToolStripMenuItem.Enabled = canOpenEntry;
        listEditTextToolStripMenuItem.Enabled = canEditTextEntry;
        listExportToolStripMenuItem.Enabled = canExportEntry;
        listCopyToolStripMenuItem.Enabled = canCopyEntry;
        listMoveToolStripMenuItem.Enabled = canMoveEntry;
        listRenameToolStripMenuItem.Enabled = canRenameEntry;
        listDeleteToolStripMenuItem.Enabled = canDeleteEntry;

        string? selectedTreePath = GetSelectedTreePath();
        bool canCreateTree = selectedTreePath is not null && TryGetTreeCreatePermission(selectedTreePath);
        bool canDeleteTree = selectedTreePath is not null && selectedTreePath != _rootPath && TryGetTreeDeletePermission(selectedTreePath);
        bool hasMovableTreePath = selectedTreePath is not null && selectedTreePath != _rootPath;
        treeDeleteToolStripMenuItem.Enabled = canDeleteTree;
        treeNewFolderToolStripMenuItem.Enabled = canCreateTree;
        treeNewTextFileToolStripMenuItem.Enabled = canCreateTree;
        treeImportFileToolStripMenuItem.Enabled = canCreateTree;
        treeImportFolderToolStripMenuItem.Enabled = canCreateTree;
        treeCopyToolStripMenuItem.Enabled = hasMovableTreePath;
        treeMoveToolStripMenuItem.Enabled = hasMovableTreePath;
        treeRenameToolStripMenuItem.Enabled = hasMovableTreePath;

        propertiesToolStripMenuItem.Enabled = hasPropertiesTarget;
        propertiesToolStripButton.Enabled = hasPropertiesTarget;
        treePropertiesToolStripMenuItem.Enabled = selectedTreePath is not null;
        listPropertiesToolStripMenuItem.Enabled = hasPropertiesTarget;

        UpdateSessionLvw();
    }

    private void UpdateSessionLvw()
    {
        VaultOverview overview = _sessionContext.Overview;
        VaultSessionInfo sessionInfo = _sessionContext.SessionInfo;

        lvwSessionInfo.BeginUpdate();
        lvwSessionInfo.Items.Clear();

        AddSessionInfoRow("Vault folder", overview.VaultPath);
        AddSessionInfoRow("Current path", _currentPath);
        AddSessionInfoRow("Actor", $"{overview.ActorName} ({overview.ActorId})");
        AddSessionInfoRow("Owner ID", overview.OwnerId);
        AddSessionInfoRow("Key path", sessionInfo.KeyPath);
        AddSessionInfoRow("Format", $"{overview.Format} v{overview.Version}");
        AddSessionInfoRow("Compression", overview.ContentCompression);
        AddSessionInfoRow("Nodes", overview.NodeCount.ToString());
        AddSessionInfoRow("Users", overview.UserCount.ToString());
        AddSessionInfoRow("Journal entries", overview.JournalCount.ToString());
        AddSessionInfoRow("Created", overview.CreatedUtc.ToString());

        lvwSessionInfo.EndUpdate();
    }

    private void HandleTreeDragOver(DragEventArgs e)
    {
        e.Effect = TryResolveTreeDropTargetPath(e, out string targetDirectory)
            ? GetDragDropEffect(e, targetDirectory)
            : DragDropEffects.None;
    }

    private void HandleListDragOver(DragEventArgs e)
    {
        e.Effect = TryResolveListDropTargetPath(e, out string targetDirectory)
            ? GetDragDropEffect(e, targetDirectory)
            : DragDropEffects.None;
    }

    private void HandleDrop(string targetDirectory, DragEventArgs e)
    {
        if (TryGetInternalDragPayload(e.Data, out VaultDragPayload? payload) && payload is not null)
        {
            PathOperationMode? mode = ResolveDropOperationMode(e, payload);
            if (!mode.HasValue)
            {
                return;
            }

            string targetPath = VaultPathUtility.Combine(targetDirectory, payload.Name);
            ExecutePathOperation(mode.Value, payload.SourcePath, targetPath);
            return;
        }

        if (TryGetExternalDropPaths(e.Data, out List<string> fileSystemPaths))
        {
            ImportDroppedPaths(targetDirectory, fileSystemPaths);
            return;
        }
    }

    private DragDropEffects GetDragDropEffect(DragEventArgs e, string targetDirectory)
    {
        if (TryGetInternalDragPayload(e.Data, out VaultDragPayload? payload) && payload is not null)
        {
            PathOperationMode? mode = ResolveDropOperationMode(e, payload);
            if (!mode.HasValue)
            {
                return DragDropEffects.None;
            }

            return IsValidInternalDropTarget(payload, targetDirectory)
                ? (mode.Value == PathOperationMode.Copy ? DragDropEffects.Copy : DragDropEffects.Move)
                : DragDropEffects.None;
        }

        if (TryGetExternalDropPaths(e.Data, out List<string> fileSystemPaths))
        {
            return CanImportToDirectory(targetDirectory, fileSystemPaths) ? DragDropEffects.Copy : DragDropEffects.None;
        }

        return DragDropEffects.None;
    }

    private bool TryResolveTreeDropTargetPath(DragEventArgs e, out string targetDirectory)
    {
        Point clientPoint = folderTreeView.PointToClient(new Point(e.X, e.Y));
        TreeNode? targetNode = folderTreeView.GetNodeAt(clientPoint);
        if (targetNode?.Tag is VaultDirectoryNodeTag tag)
        {
            targetDirectory = tag.Path;
            return true;
        }

        targetDirectory = GetSelectedTreePath() ?? _currentPath;
        return targetDirectory.Length != 0;
    }

    private bool TryResolveListDropTargetPath(DragEventArgs e, out string targetDirectory)
    {
        Point clientPoint = entryListView.PointToClient(new Point(e.X, e.Y));
        ListViewItem? hitItem = entryListView.GetItemAt(clientPoint.X, clientPoint.Y);
        if (hitItem?.Tag is VaultEntryView entry && IsDirectory(entry))
        {
            targetDirectory = entry.Path;
            return true;
        }

        targetDirectory = _currentPath;
        return targetDirectory.Length != 0;
    }

    private bool TryGetInternalDragPayload(IDataObject? dataObject, out VaultDragPayload? payload)
    {
        if (dataObject?.GetDataPresent(typeof(VaultDragPayload)) == true)
        {
            payload = dataObject.GetData(typeof(VaultDragPayload)) as VaultDragPayload;
            return payload is not null;
        }

        payload = null;
        return false;
    }

    private bool TryGetExternalDropPaths(IDataObject? dataObject, out List<string> paths)
    {
        paths = new List<string>();
        if (dataObject?.GetDataPresent(DataFormats.FileDrop) != true)
        {
            return false;
        }

        if (dataObject.GetData(DataFormats.FileDrop) is not string[] droppedPaths)
        {
            return false;
        }

        foreach (string path in droppedPaths)
        {
            string fullPath = Path.GetFullPath(path);
            if ((File.Exists(fullPath) || Directory.Exists(fullPath)) && _dragImportPaths.Add(fullPath))
            {
                paths.Add(fullPath);
            }
        }

        _dragImportPaths.Clear();
        return paths.Count > 0;
    }

    private void StartInternalDrag(VaultDragPayload? payload)
    {
        if (payload is null)
        {
            return;
        }

        DragDropEffects allowedEffects = DragDropEffects.None;
        if (payload.CanCopy)
        {
            allowedEffects |= DragDropEffects.Copy;
        }

        if (payload.CanMove)
        {
            allowedEffects |= DragDropEffects.Move;
        }

        if (allowedEffects == DragDropEffects.None)
        {
            return;
        }

        DataObject dataObject = new DataObject();
        dataObject.SetData(typeof(VaultDragPayload), payload);
        if (TryPrepareExternalDragPaths(payload, out string[] fileDropPaths))
        {
            dataObject.SetData(DataFormats.FileDrop, true, fileDropPaths);
        }

        DoDragDrop(dataObject, allowedEffects);
    }

    private bool TryPrepareExternalDragPaths(VaultDragPayload payload, out string[] fileDropPaths)
    {
        string stagingRoot = Path.Combine(_temporaryWorkspaceRoot, "DragOut", Guid.NewGuid().ToString("N"));
        string exportPath = Path.Combine(stagingRoot, SanitizeFileSystemName(payload.Name));

        bool success = TryRunOperationAsync(
            "Preparing Drag Export",
            "Exporting the selected vault item to a temporary drag-and-drop location...",
            options => ExportDragPayloadAsync(payload, stagingRoot, exportPath, options));

        if (!success)
        {
            fileDropPaths = Array.Empty<string>();
            return false;
        }

        fileDropPaths = new[] { exportPath };
        return true;
    }

    private VaultDragPayload? BuildDragPayloadForEntry(VaultEntryView entry)
    {
        return new VaultDragPayload(
            VaultPathUtility.Normalize(entry.Path),
            entry.Name,
            IsDirectory(entry),
            CanCopy: true,
            CanMove: entry.CanDelete);
    }

    private VaultDragPayload? BuildDragPayloadForPath(string path)
    {
        string normalizedPath = VaultPathUtility.Normalize(path);
        if (normalizedPath == _rootPath)
        {
            return null;
        }

        string name = VaultPathUtility.GetName(normalizedPath);
        bool canMove = _directoryCache.TryGetValue(normalizedPath, out VaultDirectoryView? directory) ? directory.CanDelete : true;
        return new VaultDragPayload(
            normalizedPath,
            name,
            IsDirectory: true,
            CanCopy: true,
            CanMove: canMove);
    }

    private PathOperationMode? ResolveDropOperationMode(DragEventArgs e, VaultDragPayload payload)
    {
        bool ctrlPressed = (e.KeyState & 8) == 8;
        if (ctrlPressed && payload.CanCopy)
        {
            return PathOperationMode.Copy;
        }

        if (payload.CanMove)
        {
            return PathOperationMode.Move;
        }

        return payload.CanCopy ? PathOperationMode.Copy : null;
    }

    private bool CanImportToDirectory(string targetDirectory, IReadOnlyList<string> paths)
    {
        if (paths.Count == 0)
        {
            return false;
        }

        return CanCreateInKnownDirectory(targetDirectory);
    }

    private bool IsValidInternalDropTarget(VaultDragPayload payload, string targetDirectory)
    {
        string normalizedTargetDirectory = VaultPathUtility.Normalize(targetDirectory);
        if (!CanCreateInKnownDirectory(normalizedTargetDirectory))
        {
            return false;
        }

        if (payload.IsDirectory && VaultPathUtility.IsDescendantOrSelf(payload.SourcePath, normalizedTargetDirectory))
        {
            return false;
        }

        string targetPath = VaultPathUtility.Combine(normalizedTargetDirectory, payload.Name);
        return !string.Equals(targetPath, payload.SourcePath, StringComparison.Ordinal);
    }

    private bool CanCreateInKnownDirectory(string path)
    {
        string normalizedPath = VaultPathUtility.Normalize(path);
        if (_currentDirectoryView is not null && normalizedPath == _currentPath)
        {
            return _currentDirectoryView.CanCreate;
        }

        return !_directoryCache.TryGetValue(normalizedPath, out VaultDirectoryView? directory) || directory.CanCreate;
    }

    private async Task ImportPathsAsync(IReadOnlyList<string> sourcePaths, string targetDirectory, VaultExecutionOptions options)
    {
        List<(string SourcePath, long WorkUnits)> workItems = sourcePaths
            .Where(path => !string.IsNullOrWhiteSpace(path))
            .Select(path => (SourcePath: path, WorkUnits: EstimateImportWorkUnits(path)))
            .ToList();

        long totalUnits = Math.Max(workItems.Sum(item => item.WorkUnits), 1L);
        long completedUnits = 0L;
        ReportProgress(options, "Preparing import batch", targetDirectory, 0L, totalUnits);

        foreach ((string sourcePath, long workUnits) in workItems)
        {
            options.CancellationToken.ThrowIfCancellationRequested();

            IProgress<VaultOperationProgress> nestedProgress = CreateNestedProgress(
                options,
                sourcePath,
                totalUnits,
                completedUnits,
                workUnits);

            VaultExecutionOptions nestedOptions = new VaultExecutionOptions
            {
                Progress = nestedProgress,
                CancellationToken = options.CancellationToken
            };

            await _sessionContext.Client.ImportAsync(sourcePath, targetDirectory, nestedOptions);
            completedUnits = Math.Min(completedUnits + workUnits, totalUnits);
            ReportProgress(options, "Import completed", sourcePath, completedUnits, totalUnits);
        }
    }

    private async Task ExportDragPayloadAsync(VaultDragPayload payload, string stagingRoot, string exportPath, VaultExecutionOptions options)
    {
        Directory.CreateDirectory(stagingRoot);
        if (!payload.IsDirectory)
        {
            await _sessionContext.Client.ExportFileAsync(payload.SourcePath, exportPath, options);
            return;
        }

        ReportProgress(options, "Scanning directory structure", payload.SourcePath, 0L, 1L, isIndeterminate: true);
        DirectoryExportPlan plan = await BuildDirectoryExportPlanAsync(payload.SourcePath, exportPath);
        long totalUnits = Math.Max(plan.Directories.Count + plan.Files.Count * 2L, 1L);
        long completedUnits = 0L;

        foreach (string directoryPath in plan.Directories)
        {
            options.CancellationToken.ThrowIfCancellationRequested();
            Directory.CreateDirectory(directoryPath);
            completedUnits = Math.Min(completedUnits + 1L, totalUnits);
            ReportProgress(options, "Creating folder", directoryPath, completedUnits, totalUnits);
        }

        foreach (ExportWorkItem file in plan.Files)
        {
            options.CancellationToken.ThrowIfCancellationRequested();

            IProgress<VaultOperationProgress> nestedProgress = CreateNestedProgress(
                options,
                file.SourcePath,
                totalUnits,
                completedUnits,
                2L);

            VaultExecutionOptions nestedOptions = new VaultExecutionOptions
            {
                Progress = nestedProgress,
                CancellationToken = options.CancellationToken
            };

            await _sessionContext.Client.ExportFileAsync(file.SourcePath, file.OutputPath, nestedOptions);
            completedUnits = Math.Min(completedUnits + 2L, totalUnits);
            ReportProgress(options, "Export completed", file.SourcePath, completedUnits, totalUnits);
        }
    }

    private async Task<DirectoryExportPlan> BuildDirectoryExportPlanAsync(string sourcePath, string outputDirectory)
    {
        List<string> directories = new() { outputDirectory };
        List<ExportWorkItem> files = new();
        await BuildDirectoryExportPlanRecursiveAsync(sourcePath, outputDirectory, directories, files);
        return new DirectoryExportPlan(directories, files);
    }

    private async Task BuildDirectoryExportPlanRecursiveAsync(string sourcePath, string outputDirectory, List<string> directories, List<ExportWorkItem> files)
    {
        VaultDirectoryView directory = await _sessionContext.Client.BrowseDirectoryAsync(sourcePath);
        foreach (VaultEntryView entry in directory.Entries.OrderByDescending(IsDirectory).ThenBy(entry => entry.Name, StringComparer.OrdinalIgnoreCase))
        {
            string childOutputPath = Path.Combine(outputDirectory, SanitizeFileSystemName(entry.Name));
            if (IsDirectory(entry))
            {
                directories.Add(childOutputPath);
                await BuildDirectoryExportPlanRecursiveAsync(entry.Path, childOutputPath, directories, files);
                continue;
            }

            files.Add(new ExportWorkItem(entry.Path, childOutputPath));
        }
    }

    private static IProgress<VaultOperationProgress> CreateNestedProgress(
        VaultExecutionOptions parentOptions,
        string fallbackItem,
        long overallTotalUnits,
        long completedBeforeCurrent,
        long currentOperationUnits)
    {
        return new Progress<VaultOperationProgress>(progress =>
        {
            parentOptions.CancellationToken.ThrowIfCancellationRequested();
            long scaledCompletedUnits = ScaleProgressUnits(progress, currentOperationUnits);
            string? currentItem = string.IsNullOrWhiteSpace(progress.CurrentItem) ? fallbackItem : progress.CurrentItem;
            ReportProgress(
                parentOptions,
                progress.Status,
                currentItem,
                Math.Min(completedBeforeCurrent + scaledCompletedUnits, overallTotalUnits),
                overallTotalUnits,
                isIndeterminate: progress.IsIndeterminate);
        });
    }

    private static long ScaleProgressUnits(VaultOperationProgress progress, long targetUnits)
    {
        if (targetUnits <= 0L)
        {
            return 0L;
        }

        if (progress.TotalUnits <= 0L)
        {
            return 0L;
        }

        double scaledUnits = targetUnits * progress.CompletedUnits / (double)progress.TotalUnits;
        return Math.Clamp((long)Math.Round(scaledUnits, MidpointRounding.AwayFromZero), 0L, targetUnits);
    }

    private static long EstimateImportWorkUnits(string sourcePath)
    {
        if (File.Exists(sourcePath))
        {
            return 3L;
        }

        if (!Directory.Exists(sourcePath))
        {
            return 1L;
        }

        long directories = Directory.EnumerateDirectories(sourcePath, "*", SearchOption.AllDirectories).LongCount() + 1L;
        long files = Directory.EnumerateFiles(sourcePath, "*", SearchOption.AllDirectories).LongCount();
        return directories + files + 2L;
    }

    private static void ReportProgress(
        VaultExecutionOptions options,
        string status,
        string? currentItem,
        long completedUnits,
        long totalUnits,
        bool isIndeterminate = false)
    {
        options.CancellationToken.ThrowIfCancellationRequested();
        options.Progress?.Report(new VaultOperationProgress(status, currentItem, completedUnits, totalUnits, "steps", isIndeterminate));
    }

    private static string SanitizeFileSystemName(string name)
    {
        string value = string.IsNullOrWhiteSpace(name) ? "VaultItem" : name.Trim();
        foreach (char invalidChar in Path.GetInvalidFileNameChars())
        {
            value = value.Replace(invalidChar, '_');
        }

        return value.Length == 0 ? "VaultItem" : value;
    }

    private bool ExecutePathOperation(PathOperationMode mode, string sourcePath, string targetPath)
    {
        bool success = mode switch
        {
            PathOperationMode.Copy => TryRunOperationAsync("Copying Item", "Copying the selected item inside the vault...", options => _sessionContext.Client.CopyAsync(sourcePath, targetPath, options), out VaultNodeDetails _),
            _ => TryRunOperationAsync("Moving Item", "Moving the selected item inside the vault...", options => _sessionContext.Client.MoveAsync(sourcePath, targetPath, options), out VaultNodeDetails _)
        };

        if (!success)
        {
            return false;
        }

        string reloadPath = mode == PathOperationMode.Copy
            ? _currentPath
            : ComputePathAfterMove(_currentPath, sourcePath, targetPath);

        LoadVaultStructure(reloadPath);
        return true;
    }

    private bool TryGetTreeCreatePermission(string path)
    {
        return _directoryCache.TryGetValue(path, out VaultDirectoryView? directory) ? directory.CanCreate : true;
    }

    private bool TryGetTreeDeletePermission(string path)
    {
        return _directoryCache.TryGetValue(path, out VaultDirectoryView? directory) ? directory.CanDelete : true;
    }

    private string ComputePathAfterMove(string currentPath, string sourcePath, string targetPath)
    {
        string normalizedCurrentPath = VaultPathUtility.Normalize(currentPath);
        string normalizedSourcePath = VaultPathUtility.Normalize(sourcePath);
        string normalizedTargetPath = VaultPathUtility.Normalize(targetPath);

        if (!VaultPathUtility.IsDescendantOrSelf(normalizedSourcePath, normalizedCurrentPath))
        {
            return normalizedCurrentPath;
        }

        if (normalizedCurrentPath == normalizedSourcePath)
        {
            return normalizedTargetPath;
        }

        string relativePath = normalizedCurrentPath[normalizedSourcePath.Length..].TrimStart('/');
        return relativePath.Length == 0
            ? normalizedTargetPath
            : VaultPathUtility.Combine(normalizedTargetPath, relativePath);
    }

    private bool TryRunOperation(string title, string message, Action operation)
    {
        try
        {
            ProgressDialog.Execute(this, title, message, operation);
            return true;
        }
        catch (Exception ex)
        {
            ShowError(title, ex);
            return false;
        }
    }

    private bool TryRunOperationAsync(string title, string message, Func<Task> operation)
    {
        try
        {
            ProgressDialog.Execute(this, title, message, _ => operation());
            return true;
        }
        catch (Exception ex)
        {
            ShowError(title, ex);
            return false;
        }
    }

    private bool TryRunOperationAsync(string title, string message, Func<VaultExecutionOptions, Task> operation)
    {
        try
        {
            ProgressDialog.Execute(this, title, message, operation);
            return true;
        }
        catch (Exception ex)
        {
            ShowError(title, ex);
            return false;
        }
    }

    private bool TryRunOperation<T>(string title, string message, Func<T> operation, out T result)
    {
        try
        {
            result = ProgressDialog.Execute(this, title, message, operation);
            return true;
        }
        catch (Exception ex)
        {
            result = default!;
            ShowError(title, ex);
            return false;
        }
    }

    private bool TryRunOperationAsync<T>(string title, string message, Func<Task<T>> operation, out T result)
    {
        try
        {
            result = ProgressDialog.Execute(this, title, message, _ => operation());
            return true;
        }
        catch (Exception ex)
        {
            result = default!;
            ShowError(title, ex);
            return false;
        }
    }

    private bool TryRunOperationAsync<T>(string title, string message, Func<VaultExecutionOptions, Task<T>> operation, out T result)
    {
        try
        {
            result = ProgressDialog.Execute(this, title, message, operation);
            return true;
        }
        catch (Exception ex)
        {
            result = default!;
            ShowError(title, ex);
            return false;
        }
    }

    private void ShowError(string title, Exception ex)
    {
        MessageBox.Show(this, ex.Message, title, MessageBoxButtons.OK, MessageBoxIcon.Error);
    }

    private static bool IsDirectory(VaultEntryView entry)
    {
        return string.Equals(entry.Type, "dir", StringComparison.OrdinalIgnoreCase);
    }

    private bool TryGetDirectoryForPath(string path, out VaultDirectoryView directory)
    {
        string normalizedPath = VaultPathUtility.Normalize(path);
        if (_currentDirectoryView is not null && normalizedPath == _currentPath)
        {
            directory = _currentDirectoryView;
            return true;
        }

        if (_directoryCache.TryGetValue(normalizedPath, out directory!))
        {
            return true;
        }

        if (!TryRunOperationAsync("Loading Folder", "Loading folder contents...", () => _sessionContext.Client.BrowseDirectoryAsync(normalizedPath), out directory))
        {
            return false;
        }

        _directoryCache[normalizedPath] = directory;
        return true;
    }

    private static string FormatSize(VaultEntryView entry)
    {
        if (IsDirectory(entry))
        {
            return string.Empty;
        }

        string[] units = { "B", "KB", "MB", "GB", "TB" };
        double value = entry.Size;
        int unitIndex = 0;
        while (value >= 1024 && unitIndex < units.Length - 1)
        {
            value /= 1024;
            unitIndex++;
        }

        return $"{value:0.##} {units[unitIndex]}";
    }

    private static string BuildAccessText(VaultEntryView entry)
    {
        List<string> access = new();
        if (entry.CanRead)
        {
            access.Add("Read");
        }

        if (entry.CanWrite)
        {
            access.Add("Write");
        }

        if (entry.CanList)
        {
            access.Add("List");
        }

        if (entry.CanGrant)
        {
            access.Add("Grant");
        }

        if (entry.CanDelete)
        {
            access.Add("Delete");
        }

        return access.Count == 0 ? "None" : string.Join(", ", access);
    }

    private static string ComputeFileHash(string filePath)
    {
        using FileStream stream = File.OpenRead(filePath);
        return Convert.ToHexString(SHA256.HashData(stream));
    }

    private void CleanupTemporaryWorkspace()
    {
        try
        {
            Directory.CreateDirectory(_temporaryWorkspaceRoot);
            foreach (string directory in Directory.GetDirectories(_temporaryWorkspaceRoot))
            {
                DateTime lastWriteUtc = Directory.GetLastWriteTimeUtc(directory);
                if (lastWriteUtc < DateTime.UtcNow.AddDays(-1))
                {
                    Directory.Delete(directory, true);
                }
            }
        }
        catch
        {
            // Best-effort cleanup only.
        }
    }

    private static void TryDeleteDirectory(string directoryPath)
    {
        try
        {
            if (Directory.Exists(directoryPath))
            {
                Directory.Delete(directoryPath, true);
            }
        }
        catch
        {
            // Keep the exported file if cleanup is not possible.
        }
    }

    private sealed class VaultDirectoryNodeTag
    {
        public VaultDirectoryNodeTag(string path)
        {
            Path = path;
        }

        public string Path { get; }

        public bool ChildrenLoaded { get; set; }
    }

    private sealed record VaultLoadSnapshot(
        string RootPath,
        string TargetPath,
        string RootNodeText,
        VaultOverview Overview,
        VaultSessionInfo SessionInfo,
        Dictionary<string, VaultDirectoryView> Directories);

    private sealed record DirectoryExportPlan(
        IReadOnlyList<string> Directories,
        IReadOnlyList<ExportWorkItem> Files);

    private sealed record ExportWorkItem(
        string SourcePath,
        string OutputPath);

    private sealed record OpenedFileSession(
        int ProcessId,
        string VaultPath,
        string TempDirectory,
        string TempFilePath,
        string OriginalHash);

    private sealed record VaultDragPayload(
        string SourcePath,
        string Name,
        bool IsDirectory,
        bool CanCopy,
        bool CanMove);
}
