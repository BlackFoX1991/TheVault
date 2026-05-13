namespace TheVault.WinForms;

public partial class MainForm : Form
{
    private readonly Dictionary<string, VaultDirectoryView> _directoryCache = new(StringComparer.Ordinal);
    private readonly Dictionary<string, TreeNode> _treeNodesByPath = new(StringComparer.Ordinal);
    private readonly List<OpenedFileSession> _openedFileSessions = new();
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
        _temporaryWorkspaceRoot = Path.Combine(Path.GetTempPath(), "TheVault.WinForms");

        InitializeComponent();
        CleanupTemporaryWorkspace();
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        if (_initialized)
        {
            return;
        }

        _initialized = true;
        if (!LoadVaultStructure(_sessionContext.Client.GetPreferredStartDirectory()))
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
        LoadVaultStructure(_sessionContext.Client.GetPreferredStartDirectory());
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
            $"Nodes: {overview.NodeCount} | Users: {overview.UserCount} | Journal entries: {overview.JournalCount}{Environment.NewLine}" +
            $"Created: {overview.CreatedUtc}";

        MessageBox.Show(this, message, "Session Information", MessageBoxButtons.OK, MessageBoxIcon.Information);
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
            if (!TryRunOperation("Loading Folder", "Loading folder contents...", () => _sessionContext.Client.BrowseDirectory(tag.Path), out VaultDirectoryView loadedDirectory))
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

    private bool LoadVaultStructure(string? targetPath)
    {
        if (!TryRunOperation("Loading Vault", "Loading folders and files...", () => BuildLoadSnapshot(targetPath), out VaultLoadSnapshot snapshot))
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

    private VaultLoadSnapshot BuildLoadSnapshot(string? targetPath)
    {
        VaultOverview overview = _sessionContext.Client.GetOverview();
        VaultSessionInfo sessionInfo = _sessionContext.Client.GetSessionInfo();

        string preferredTarget = VaultPathUtility.Normalize(targetPath ?? _sessionContext.Client.GetPreferredStartDirectory());
        string rootPath = "/";
        VaultNodeDetails rootDetails;
        VaultDirectoryView rootDirectory;

        try
        {
            rootDetails = _sessionContext.Client.GetNodeDetails(rootPath);
            rootDirectory = _sessionContext.Client.BrowseDirectory(rootPath);
        }
        catch
        {
            rootPath = VaultPathUtility.Normalize(_sessionContext.Client.GetPreferredStartDirectory());
            rootDetails = _sessionContext.Client.GetNodeDetails(rootPath);
            rootDirectory = _sessionContext.Client.BrowseDirectory(rootPath);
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
                Dictionary<string, VaultDirectoryView> directories = LoadDirectoryChain(rootPath, rootDirectory, resolvedTarget);
                string rootNodeText = rootPath == "/" ? "Vault" : string.IsNullOrWhiteSpace(rootDetails.Name) ? VaultPathUtility.GetName(rootPath) : rootDetails.Name;
                return new VaultLoadSnapshot(rootPath, resolvedTarget, rootNodeText, overview, sessionInfo, directories);
            }
            catch when (resolvedTarget != rootPath)
            {
                resolvedTarget = VaultPathUtility.GetParent(resolvedTarget);
            }
        }
    }

    private Dictionary<string, VaultDirectoryView> LoadDirectoryChain(string rootPath, VaultDirectoryView rootDirectory, string targetPath)
    {
        Dictionary<string, VaultDirectoryView> directories = new(StringComparer.Ordinal)
        {
            [rootPath] = rootDirectory
        };

        foreach (string path in VaultPathUtility.GetChain(rootPath, targetPath).Skip(1))
        {
            directories[path] = _sessionContext.Client.BrowseDirectory(path);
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
                PopulateDirectoryNode(currentNode, currentDirectory, true);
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
            if (!TryRunOperation("Loading Folder", "Loading folder contents...", () => _sessionContext.Client.BrowseDirectory(normalizedPath), out VaultDirectoryView loadedDirectory))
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
        Text = $"TheVault Explorer - {VaultPathUtility.GetDisplayPath(_currentPath)}";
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
            ProgressDialog.Execute(this, "Opening File", "Exporting the file to a temporary location...", () => _sessionContext.Client.ExportFile(entry.Path, tempFilePath));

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

        if (TryRunOperation("Importing File", "Writing the modified file back to the vault...", () => _sessionContext.Client.WriteFromFile(session.VaultPath, session.TempFilePath), out VaultNodeDetails _))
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
        if (TryRunOperation("Creating Folder", "Creating the folder inside the vault...", () => _sessionContext.Client.CreateDirectory(folderPath), out VaultNodeDetails _))
        {
            LoadVaultStructure(folderPath);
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

        if (TryRunOperation("Importing Files", "Encrypting and importing the selected files...", () =>
            {
                foreach (string fileName in dialog.FileNames)
                {
                    _sessionContext.Client.Import(fileName, targetDirectory);
                }
            }))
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

        if (TryRunOperation("Importing Folder", "Encrypting and importing the selected folder...", () => _sessionContext.Client.Import(dialog.SelectedPath, targetDirectory), out ImportResult _))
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

        TryRunOperation("Exporting File", "Decrypting and exporting the selected file...", () => _sessionContext.Client.ExportFile(entry.Path, dialog.FileName), out FileExportResult _);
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

        if (TryRunOperation("Deleting Item", "Deleting the selected vault item...", () => _sessionContext.Client.Delete(normalizedPath)))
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
        bool canExportEntry = hasEntry && !entryIsDirectory && selectedEntry!.CanRead;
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
        importFileToolStripMenuItem.Enabled = canCreate;
        importFileToolStripButton.Enabled = canCreate;
        importFolderToolStripMenuItem.Enabled = canCreate;
        importFolderToolStripButton.Enabled = canCreate;
        treeNewFolderToolStripMenuItem.Enabled = canCreate;
        treeImportFileToolStripMenuItem.Enabled = canCreate;
        treeImportFolderToolStripMenuItem.Enabled = canCreate;
        listNewFolderToolStripMenuItem.Enabled = canCreate;
        listImportFileToolStripMenuItem.Enabled = canCreate;
        listImportFolderToolStripMenuItem.Enabled = canCreate;

        openToolStripMenuItem.Enabled = canOpenEntry;
        openToolStripButton.Enabled = canOpenEntry;
        exportToolStripMenuItem.Enabled = canExportEntry;
        exportToolStripButton.Enabled = canExportEntry;
        deleteToolStripMenuItem.Enabled = canDeleteEntry;
        listOpenToolStripMenuItem.Enabled = canOpenEntry;
        listExportToolStripMenuItem.Enabled = canExportEntry;
        listDeleteToolStripMenuItem.Enabled = canDeleteEntry;

        string? selectedTreePath = GetSelectedTreePath();
        bool canCreateTree = selectedTreePath is not null && TryGetTreeCreatePermission(selectedTreePath);
        bool canDeleteTree = selectedTreePath is not null && selectedTreePath != _rootPath && TryGetTreeDeletePermission(selectedTreePath);
        treeDeleteToolStripMenuItem.Enabled = canDeleteTree;
        treeNewFolderToolStripMenuItem.Enabled = canCreateTree;
        treeImportFileToolStripMenuItem.Enabled = canCreateTree;
        treeImportFolderToolStripMenuItem.Enabled = canCreateTree;

        propertiesToolStripMenuItem.Enabled = hasPropertiesTarget;
        propertiesToolStripButton.Enabled = hasPropertiesTarget;
        treePropertiesToolStripMenuItem.Enabled = selectedTreePath is not null;
        listPropertiesToolStripMenuItem.Enabled = hasPropertiesTarget;
    }

    private bool TryGetTreeCreatePermission(string path)
    {
        return _directoryCache.TryGetValue(path, out VaultDirectoryView? directory) ? directory.CanCreate : true;
    }

    private bool TryGetTreeDeletePermission(string path)
    {
        return _directoryCache.TryGetValue(path, out VaultDirectoryView? directory) ? directory.CanDelete : true;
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

        if (!TryRunOperation("Loading Folder", "Loading folder contents...", () => _sessionContext.Client.BrowseDirectory(normalizedPath), out directory))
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

    private sealed record OpenedFileSession(
        int ProcessId,
        string VaultPath,
        string TempDirectory,
        string TempFilePath,
        string OriginalHash);
}
