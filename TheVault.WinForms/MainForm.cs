using System.Security.AccessControl;
using System.Security.Principal;

namespace TheVault.WinForms;

public partial class MainForm : Form, IMessageFilter
{
    private readonly Dictionary<string, VaultDirectoryView> _directoryCache = new(StringComparer.Ordinal);
    private readonly Dictionary<string, TreeNode> _treeNodesByPath = new(StringComparer.Ordinal);
    private readonly List<OpenedFileSession> _openedFileSessions = new();
    private readonly HashSet<string> _dragImportPaths = new(StringComparer.OrdinalIgnoreCase);
    private readonly string _temporaryWorkspaceRoot;
    private readonly IVaultToolkit _toolkit;
    private VaultSessionContext? _sessionContext;
    private VaultDirectoryView? _currentDirectoryView;
    private string _rootPath = "/";
    private string _currentPath = "/";
    private string _rootNodeText = "Vault";
    private bool _initialized;
    private bool _suppressTreeSelection;
    private bool _suppressFilter;
    private System.Windows.Forms.Timer? _autoLockTimer;
    private DateTime _lastActivityUtc = DateTime.UtcNow;
    private bool _isLocked;
    private bool _layoutRestored;
    private bool _messageFilterAdded;
    private ImageList _entrySmallImageList = null!;
    private ImageList _entryLargeImageList = null!;
    private CancellationTokenSource? _selectionInfoCts;
    private CancellationTokenSource? _folderSizeCts;
    private readonly Dictionary<string, VaultDirectoryStats> _folderSizes = new(StringComparer.Ordinal);
    private readonly Dictionary<View, ToolStripMenuItem> _viewModeMenuItems = new();
    private readonly Dictionary<View, ToolStripMenuItem> _viewModeToolbarItems = new();

    /// <summary>The explorer list view modes offered in the View menu and toolbar dropdown.</summary>
    private static readonly (View Mode, string Label)[] ViewModeChoices =
    {
        (View.Details, "Details"),
        (View.List, "List"),
        (View.LargeIcon, "Large icons"),
        (View.SmallIcon, "Small icons"),
        (View.Tile, "Tiles"),
    };

    public MainForm(IVaultToolkit toolkit)
    {
        _toolkit = toolkit ?? throw new ArgumentNullException(nameof(toolkit));
        _temporaryWorkspaceRoot = Path.Combine(Path.GetTempPath(), "TheVault.GUI");

        InitializeComponent();

        CleanupTemporaryWorkspace();

        this.aboutToolStripMenuItem.Click += AboutToolStripMenuItem_Click;

        InitializeEntryIconsAndViewModes();
    }

    /// <summary>Wires the explorer list to the configurable file-type icons and builds the view-mode
    /// switcher (View menu + toolbar dropdown). Both are kept in sync via <see cref="ApplyEntryListViewMode"/>.</summary>
    private void InitializeEntryIconsAndViewModes()
    {
        _entrySmallImageList = new ImageList();
        _entryLargeImageList = new ImageList();
        components.Add(_entrySmallImageList);
        components.Add(_entryLargeImageList);
        entryListView.SmallImageList = _entrySmallImageList;
        entryListView.LargeImageList = _entryLargeImageList;
        RebuildEntryImageLists();

        ToolStripMenuItem viewMenu = new ToolStripMenuItem("&View");
        ToolStripDropDownButton viewToolbarButton = new ToolStripDropDownButton("View")
        {
            DisplayStyle = ToolStripItemDisplayStyle.Text,
        };

        foreach ((View mode, string label) in ViewModeChoices)
        {
            ToolStripMenuItem menuItem = new ToolStripMenuItem(label) { Tag = mode };
            menuItem.Click += ViewModeItem_Click;
            viewMenu.DropDownItems.Add(menuItem);
            _viewModeMenuItems[mode] = menuItem;

            ToolStripMenuItem toolbarItem = new ToolStripMenuItem(label) { Tag = mode };
            toolbarItem.Click += ViewModeItem_Click;
            viewToolbarButton.DropDownItems.Add(toolbarItem);
            _viewModeToolbarItems[mode] = toolbarItem;
        }

        int aboutIndex = mainMenuStrip.Items.IndexOf(aboutToolStripMenuItem);
        mainMenuStrip.Items.Insert(aboutIndex < 0 ? mainMenuStrip.Items.Count : aboutIndex, viewMenu);

        mainToolStrip.Items.Add(new ToolStripSeparator());
        mainToolStrip.Items.Add(viewToolbarButton);

        ApplyEntryListViewMode(UiStateStore.Instance.EntryListViewMode);
    }

    /// <summary>Rebuilds the explorer image lists from the persisted icon settings. Call after the icon
    /// configuration changes so the new icons take effect.</summary>
    private void RebuildEntryImageLists()
    {
        FileIconCatalog.BuildImageLists(_entrySmallImageList, _entryLargeImageList);
    }

    private void ViewModeItem_Click(object? sender, EventArgs e)
    {
        if (sender is ToolStripMenuItem item && item.Tag is View mode)
        {
            ApplyEntryListViewMode(mode);
            UiStateStore.Instance.EntryListViewMode = mode;
        }
    }

    /// <summary>Applies the list view mode and refreshes the checkmarks in both the View menu and the
    /// toolbar dropdown so the two switchers stay in sync.</summary>
    private void ApplyEntryListViewMode(View mode)
    {
        entryListView.View = mode;
        foreach ((View candidate, ToolStripMenuItem menuItem) in _viewModeMenuItems)
        {
            menuItem.Checked = candidate == mode;
        }

        foreach ((View candidate, ToolStripMenuItem toolbarItem) in _viewModeToolbarItems)
        {
            toolbarItem.Checked = candidate == mode;
        }
    }

    /// <summary>The open vault for the current session. Throws when no vault is open; callers reachable
    /// only while a vault is open (the vault commands are disabled otherwise) use this freely.</summary>
    private VaultSessionContext Session => _sessionContext ?? throw new InvalidOperationException("No vault is open.");

    private void NewVaultToolStripMenuItem_Click(object? sender, EventArgs e)
    {
        using NewVaultDialog dialog = new NewVaultDialog(_toolkit);
        if (dialog.ShowDialog(this) == DialogResult.OK && dialog.SessionContext is not null)
        {
            SetSession(dialog.SessionContext);
        }
    }

    /// <summary>Switches the main window to a freshly opened/created session: loads its structure and, on
    /// success, arms auto-lock and the optional verify-on-open. A failed load reverts to the empty state
    /// (the app stays open so the user can try another vault).</summary>
    private void SetSession(VaultSessionContext context)
    {
        _sessionContext = context;
        SetVaultUiEnabled(true);
        if (!LoadVaultStructure(null, reuseSessionMetadata: true))
        {
            _sessionContext = null;
            UpdateEmptyState();
            return;
        }

        ConfigureAutoLock();
        MaybeVerifyOnOpen();
    }

    /// <summary>Resets the window to the "no vault open" state: clears the browser and disables every
    /// vault command, leaving only New/Open (and Recent) available.</summary>
    private void UpdateEmptyState()
    {
        _currentDirectoryView = null;
        _directoryCache.Clear();
        _treeNodesByPath.Clear();
        folderTreeView.Nodes.Clear();
        entryListView.Items.Clear();
        lvwSessionInfo.Items.Clear();
        SetVaultUiEnabled(false);
        Text = $"TheVault {TheVault.VaultVersion.Display} Explorer - no vault open (use New or Open)";
    }

    /// <summary>Enables or disables the commands that require an open vault. New, Open and Recent stay
    /// available at all times.</summary>
    private void SetVaultUiEnabled(bool enabled)
    {
        vaultToolStripMenuItem.Enabled = enabled;
        sessionInfoToolStripMenuItem.Enabled = enabled;
        usersToolStripMenuItem.Enabled = enabled;
        verifyIntegrityToolStripMenuItem.Enabled = enabled;
        vaultSettingsToolStripMenuItem.Enabled = enabled;
        keyToolsToolStripMenuItem.Enabled = enabled;

        refreshToolStripButton.Enabled = enabled;
        upToolStripButton.Enabled = enabled;
        newFolderToolStripButton.Enabled = enabled;
        importFileToolStripButton.Enabled = enabled;
        importFolderToolStripButton.Enabled = enabled;
        openToolStripButton.Enabled = enabled;
        exportToolStripButton.Enabled = enabled;
        propertiesToolStripButton.Enabled = enabled;
        searchVaultToolStripButton.Enabled = enabled;
        filterToolStripTextBox.Enabled = enabled;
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
        UpdateEmptyState();
    }

    private void ConnectToolStripMenuItem_Click(object? sender, EventArgs e)
    {
        using OpenVaultDialog dialog = new OpenVaultDialog(_toolkit, _sessionContext?.Connection);
        if (dialog.ShowDialog(this) == DialogResult.OK && dialog.SessionContext is not null)
        {
            SetSession(dialog.SessionContext);
        }
    }

    private void SessionInfoToolStripMenuItem_Click(object? sender, EventArgs e)
    {
        VaultOverview overview = Session.Overview;
        VaultSessionInfo sessionInfo = Session.SessionInfo;
        string message =
            $"Vault folder: {overview.VaultPath}{Environment.NewLine}" +
            $"Current path: {_currentPath}{Environment.NewLine}" +
            $"Actor: {overview.ActorName} ({overview.ActorId}){Environment.NewLine}" +
            $"Owner ID: {overview.OwnerId}{Environment.NewLine}" +
            $"Key path: {sessionInfo.KeyPath}{Environment.NewLine}" +
            $"Format: {overview.Format} v{overview.Version}{Environment.NewLine}" +
            $"Crypto profile: {overview.CryptoProfile}{Environment.NewLine}" +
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
        if (!TryRunOperationAsync("Loading Users", "Loading users known to the vault...", () => Session.Client.GetUsersAsync(), out IReadOnlyList<VaultUserView> users))
        {
            return;
        }

        using UsersDialog dialog = new UsersDialog(users);
        dialog.ShowDialog(this);
    }

    private void VerifyIntegrityToolStripMenuItem_Click(object? sender, EventArgs e)
    {
        try
        {
            IReadOnlyList<string> messages = ProgressDialog.Execute(
                this,
                "Verify Integrity",
                "Checking the journal, vault state, and file contents...",
                options => Session.Client.VerifyAsync(options.CancellationToken, options.MaxDegreeOfParallelism));
            MessageBox.Show(this, string.Join(Environment.NewLine, messages), "Integrity Verified", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            OfferRepairAfterIntegrityFailure(ex.Message);
        }
    }

    private void OfferRepairAfterIntegrityFailure(string error)
    {
        // A confirmed rollback (anti-rollback anchor) is re-trustable if the user restored an old copy
        // on purpose; offer that path instead of a (here useless) manifest repair.
        if (error.Contains("Rollback", StringComparison.OrdinalIgnoreCase))
        {
            OfferAnchorResetAfterRollback(error);
            return;
        }

        // Only the freshness manifest can be rebuilt; journal-chain failures are genuine tamper/loss
        // and are not repairable, so do not offer repair for those.
        if (!error.Contains("freshness manifest", StringComparison.Ordinal))
        {
            MessageBox.Show(this, error, "Integrity Check Failed", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }

        DialogResult choice = MessageBox.Show(
            this,
            $"Integrity check failed:{Environment.NewLine}{error}{Environment.NewLine}{Environment.NewLine}" +
            "If this followed a crash (not tampering), the freshness manifest can be rebuilt from the current on-disk state. Repair now?",
            "Integrity Check Failed",
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Warning);
        if (choice != DialogResult.Yes)
        {
            return;
        }

        try
        {
            IReadOnlyList<string> messages = ProgressDialog.Execute(
                this,
                "Repair Vault",
                "Rebuilding the freshness manifest from the current vault state...",
                options => _toolkit.RepairVaultAsync(Session.Connection, options.CancellationToken));
            MessageBox.Show(this, string.Join(Environment.NewLine, messages), "Repair Complete", MessageBoxButtons.OK, MessageBoxIcon.Information);
            LoadVaultStructure(_currentPath);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Repair Failed", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void OfferAnchorResetAfterRollback(string error)
    {
        DialogResult choice = MessageBox.Show(
            this,
            $"Possible rollback detected:{Environment.NewLine}{error}{Environment.NewLine}{Environment.NewLine}" +
            "The vault looks older than what the key last recorded. If you restored an older copy ON PURPOSE, you can re-trust the current state. " +
            "Do NOT do this if tampering is possible. Re-trust now?",
            "Possible Rollback Detected",
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Warning);
        if (choice != DialogResult.Yes)
        {
            return;
        }

        try
        {
            ProgressDialog.Execute(
                this,
                "Reset Anchor",
                "Re-trusting the current vault state...",
                options => _toolkit.ResetRollbackAnchorAsync(Session.Connection, options.CancellationToken));
            LoadVaultStructure(_currentPath);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Reset Failed", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void GenerateKeyToolStripMenuItem_Click(object? sender, EventArgs e)
    {
        using GenerateKeyDialog dialog = new GenerateKeyDialog(_sessionContext?.Overview.CryptoProfile ?? VaultCryptoProfile.Rsa);
        if (dialog.ShowDialog(this) != DialogResult.OK || dialog.Request is null)
        {
            return;
        }

        if (!TryRunOperationAsync("Generating Key", "Generating the encrypted key container...", () => _toolkit.GenerateKeyAsync(dialog.Request), out KeyGenerationResult result))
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

        if (!TryRunOperationAsync("Protecting Key", "Creating the protected key container...", () => _toolkit.ProtectKeyAsync(dialog.Request), out ProtectedKeyResult result))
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
        string? initialKeyPath = Session.Connection.KeyPath ?? Session.SessionInfo.KeyPath;
        using ExportPublicKeyDialog dialog = new ExportPublicKeyDialog(initialKeyPath);
        if (dialog.ShowDialog(this) != DialogResult.OK || dialog.Request is null)
        {
            return;
        }

        if (!TryRunOperationAsync("Exporting Public Key", "Exporting the public key from the key container...", () => _toolkit.ExportPublicKeyAsync(dialog.Request), out PublicKeyExportResult result))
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

    private void ListOpenWithToolStripMenuItem_Click(object? sender, EventArgs e)
    {
        OpenSelectedEntryWithPicker();
    }

    private void ExportToolStripMenuItem_Click(object? sender, EventArgs e)
    {
        ExportSelectedEntries();
    }

    private void EditTextToolStripMenuItem_Click(object? sender, EventArgs e)
    {
        EditSelectedTextFile();
    }

    private void CopyToolStripMenuItem_Click(object? sender, EventArgs e)
    {
        BulkPathOperation(PathOperationMode.Copy);
    }

    private void MoveToolStripMenuItem_Click(object? sender, EventArgs e)
    {
        BulkPathOperation(PathOperationMode.Move);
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
        DeleteSelectedEntries();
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
            if (!TryRunOperationAsync("Loading Folder", "Loading folder contents...", () => Session.Client.BrowseDirectoryAsync(tag.Path), out VaultDirectoryView loadedDirectory))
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
        UpdateSelectionInfo();
    }

    /// <summary>Shows the selected item's size in the status bar: files immediately, folders after an
    /// asynchronous recursive walk that totals every nested file and counts every entry. A
    /// <see cref="CancellationTokenSource"/> cancels the previous walk whenever the selection changes, so
    /// quickly clicking through large folders neither blocks the UI nor leaves a stale result.</summary>
    private void UpdateSelectionInfo()
    {
        _selectionInfoCts?.Cancel();
        _selectionInfoCts?.Dispose();
        _selectionInfoCts = null;

        int count = entryListView.SelectedItems.Count;
        if (count == 0)
        {
            selectionToolStripStatusLabel.Text = string.Empty;
            return;
        }

        if (count > 1)
        {
            selectionToolStripStatusLabel.Text = $"{count} items selected";
            return;
        }

        if (entryListView.SelectedItems[0].Tag is not VaultEntryView entry)
        {
            selectionToolStripStatusLabel.Text = string.Empty;
            return;
        }

        if (!IsDirectory(entry))
        {
            selectionToolStripStatusLabel.Text = $"{entry.Name} — {FormatBytes(entry.Size)} ({entry.Size:n0} bytes)";
            return;
        }

        selectionToolStripStatusLabel.Text = $"{entry.Name} — calculating…";
        CancellationTokenSource cts = new CancellationTokenSource();
        _selectionInfoCts = cts;
        _ = ComputeFolderSelectionInfoAsync(entry.Path, entry.Name, cts.Token);
    }

    /// <summary>Fills the Size column for the folders in the current listing with their recursive total
    /// size. Cached values are applied instantly; missing ones are fetched once for the whole directory
    /// (a single context load via <see cref="IVaultClient.GetChildDirectoryStatsAsync"/>) in the
    /// background, with the previous fetch cancelled on every re-render/navigation.</summary>
    private void RefreshFolderSizes()
    {
        _folderSizeCts?.Cancel();
        _folderSizeCts?.Dispose();
        _folderSizeCts = null;

        if (_currentDirectoryView is null)
        {
            return;
        }

        if (ApplyFolderSizes())
        {
            CancellationTokenSource cts = new CancellationTokenSource();
            _folderSizeCts = cts;
            _ = FetchFolderSizesAsync(_currentPath, cts.Token);
        }
    }

    /// <summary>Writes cached folder sizes into the Size column and a "calculating" placeholder for the
    /// rest. Returns whether any folder still lacks a cached size.</summary>
    private bool ApplyFolderSizes()
    {
        bool anyMissing = false;
        foreach (ListViewItem item in entryListView.Items)
        {
            if (item.Tag is not VaultEntryView entry || !IsDirectory(entry))
            {
                continue;
            }

            if (_folderSizes.TryGetValue(entry.Path, out VaultDirectoryStats? stats))
            {
                item.SubItems[2].Text = FormatBytes(stats.TotalSize);
            }
            else
            {
                item.SubItems[2].Text = "…";
                anyMissing = true;
            }
        }

        return anyMissing;
    }

    private async Task FetchFolderSizesAsync(string directoryPath, CancellationToken cancellationToken)
    {
        try
        {
            IReadOnlyDictionary<string, VaultDirectoryStats> stats =
                await Session.Client.GetChildDirectoryStatsAsync(directoryPath, cancellationToken);
            if (cancellationToken.IsCancellationRequested)
            {
                return;
            }

            foreach (KeyValuePair<string, VaultDirectoryStats> pair in stats)
            {
                _folderSizes[pair.Key] = pair.Value;
            }

            if (string.Equals(_currentPath, directoryPath, StringComparison.Ordinal))
            {
                ApplyFolderSizes();
            }
        }
        catch (OperationCanceledException)
        {
            // Superseded by a newer listing.
        }
        catch
        {
            // Folder sizes are a non-critical convenience; leave the placeholders on failure.
        }
    }

    private async Task ComputeFolderSelectionInfoAsync(string folderPath, string folderName, CancellationToken cancellationToken)
    {
        try
        {
            // Single in-memory pass over the node index (one context load) instead of a per-subfolder
            // browse; honors the same list-permission model server-side.
            VaultDirectoryStats stats = await Session.Client.GetDirectoryStatsAsync(folderPath, cancellationToken);
            if (cancellationToken.IsCancellationRequested)
            {
                return;
            }

            string itemWord = stats.ItemCount == 1 ? "item" : "items";
            selectionToolStripStatusLabel.Text = $"{folderName} — {stats.ItemCount} {itemWord}, {FormatBytes(stats.TotalSize)}";
        }
        catch (OperationCanceledException)
        {
            // Superseded by a newer selection; nothing to show.
        }
        catch
        {
            if (!cancellationToken.IsCancellationRequested)
            {
                selectionToolStripStatusLabel.Text = $"{folderName} — (size unavailable)";
            }
        }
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
            DeleteSelectedEntries();
            e.Handled = true;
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

    private bool LoadVaultStructure(string? targetPath, bool reuseSessionMetadata = false)
    {
        if (!TryRunOperationAsync("Loading Vault", "Loading folders and files...", () => BuildLoadSnapshotAsync(targetPath, reuseSessionMetadata), out VaultLoadSnapshot snapshot))
        {
            return false;
        }

        Session.UpdateMetadata(snapshot.Overview, snapshot.SessionInfo);
        _directoryCache.Clear();
        _folderSizes.Clear();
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

    private async Task<VaultLoadSnapshot> BuildLoadSnapshotAsync(string? targetPath, bool reuseSessionMetadata)
    {
        // Every vault API call re-derives the memory-hard vault key. Right after the session was created
        // its overview/session-info are already current, so reuse them instead of paying for two more
        // derivations. Refreshes after a mutation pass false to re-read them.
        VaultOverview overview = reuseSessionMetadata ? Session.Overview : await Session.Client.GetOverviewAsync();
        VaultSessionInfo sessionInfo = reuseSessionMetadata ? Session.SessionInfo : await Session.Client.GetSessionInfoAsync();

        string preferredTarget = VaultPathUtility.Normalize(targetPath ?? await Session.Client.GetPreferredStartDirectoryAsync());
        string rootPath = "/";
        VaultNodeDetails rootDetails;
        VaultDirectoryView rootDirectory;

        try
        {
            // Independent reads: load the root's details and its listing concurrently (the vault allows
            // multiple simultaneous in-process readers).
            Task<VaultNodeDetails> rootDetailsTask = Session.Client.GetNodeDetailsAsync(rootPath);
            Task<VaultDirectoryView> rootDirectoryTask = Session.Client.BrowseDirectoryAsync(rootPath);
            rootDetails = await rootDetailsTask;
            rootDirectory = await rootDirectoryTask;
        }
        catch
        {
            rootPath = VaultPathUtility.Normalize(await Session.Client.GetPreferredStartDirectoryAsync());
            rootDetails = await Session.Client.GetNodeDetailsAsync(rootPath);
            rootDirectory = await Session.Client.BrowseDirectoryAsync(rootPath);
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
            directories[path] = await Session.Client.BrowseDirectoryAsync(path);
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
            if (!TryRunOperationAsync("Loading Folder", "Loading folder contents...", () => Session.Client.BrowseDirectoryAsync(normalizedPath), out VaultDirectoryView loadedDirectory))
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

        ClearFilterText();
        RebuildBreadcrumb(path);
        RenderCurrentEntries();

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

    private void AddEntryRow(VaultEntryView entry, string displayName)
    {
        ListViewItem item = new ListViewItem(displayName);
        item.ImageKey = FileIconCatalog.ResolveImageKey(entry, _entrySmallImageList);
        item.SubItems.Add(IsDirectory(entry) ? "Folder" : entry.Type);
        item.SubItems.Add(FormatSize(entry));
        item.SubItems.Add(entry.ModifiedUtc);
        item.SubItems.Add(BuildAccessText(entry));
        item.Tag = entry;
        entryListView.Items.Add(item);
    }

    private void UpdateWindowTitle()
    {
        Text = $"TheVault {TheVault.VaultVersion.Display} Explorer - [{Session.Client.Connection.VaultPath}] :: {VaultPathUtility.GetDisplayPath(_currentPath)}";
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
            VaultSessionContext origin = Session;
            (string tempDirectory, string tempFilePath, string originalHash) = ExportEntryToTemp(origin, entry);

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

            process.Exited += OpenedProcess_Exited;

            lock (_openedFileSessions)
            {
                _openedFileSessions.Add(new OpenedFileSession(origin, process.Id, entry.Path, tempDirectory, tempFilePath, originalHash));
            }

            process.EnableRaisingEvents = true;
        }
        catch (Exception ex)
        {
            ShowError("Open File", ex);
        }
    }

    /// <summary>Opens the selected single file through the Windows "Open with…" picker. Because the picker
    /// launches the chosen program detached (no trackable process), edits are detected via a
    /// <see cref="FileSystemWatcher"/> on the exported temp file rather than on process exit.</summary>
    private void OpenSelectedEntryWithPicker()
    {
        VaultEntryView? entry = GetSelectedEntry();
        if (entry is null || IsDirectory(entry))
        {
            return;
        }

        try
        {
            VaultSessionContext origin = Session;
            (string tempDirectory, string tempFilePath, string originalHash) = ExportEntryToTemp(origin, entry);
            OpenedFileSession session = new OpenedFileSession(origin, null, entry.Path, tempDirectory, tempFilePath, originalHash);
            lock (_openedFileSessions)
            {
                _openedFileSessions.Add(session);
            }

            StartReimportWatcher(session);

            if (!NativeOpenWith.Show(this, tempFilePath))
            {
                // User cancelled the picker before choosing a program: nothing will edit the file, so
                // drop the watcher and clean up immediately.
                RemoveAndCleanupSession(session, deleteTempDirectory: true);
            }
        }
        catch (Exception ex)
        {
            ShowError("Open With", ex);
        }
    }

    private (string TempDirectory, string TempFilePath, string OriginalHash) ExportEntryToTemp(VaultSessionContext origin, VaultEntryView entry)
    {
        string tempDirectory = Path.Combine(_temporaryWorkspaceRoot, Guid.NewGuid().ToString("N"));
        EnsureHardenedDirectory(tempDirectory);

        string tempFilePath = Path.Combine(tempDirectory, entry.Name);
        ProgressDialog.Execute(this, "Opening File", "Exporting the file to a temporary location...", options => origin.Client.ExportFileAsync(entry.Path, tempFilePath, options));

        string originalHash = ComputeFileHash(tempFilePath);
        return (tempDirectory, tempFilePath, originalHash);
    }

    /// <summary>Watches the exported temp file; once external writes settle and the file is unlocked, the
    /// modified copy is offered back into the vault (one-shot, mirroring the default-open behaviour).</summary>
    private void StartReimportWatcher(OpenedFileSession session)
    {
        System.Windows.Forms.Timer debounceTimer = new System.Windows.Forms.Timer { Interval = 1500 };
        debounceTimer.Tick += (_, _) =>
        {
            debounceTimer.Stop();
            OfferReimportIfModified(session);
        };

        FileSystemWatcher watcher = new FileSystemWatcher(session.TempDirectory)
        {
            Filter = Path.GetFileName(session.TempFilePath),
            NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.Size,
            IncludeSubdirectories = false,
        };
        void ScheduleCheck(object sender, FileSystemEventArgs args)
        {
            if (IsDisposed || !IsHandleCreated)
            {
                return;
            }

            // Restart the debounce on the UI thread; we react only once writes have settled.
            try
            {
                BeginInvoke(new Action(() =>
                {
                    if (ReferenceEquals(session.DebounceTimer, debounceTimer))
                    {
                        debounceTimer.Stop();
                        debounceTimer.Start();
                    }
                }));
            }
            catch (InvalidOperationException)
            {
            }
        }

        watcher.Changed += ScheduleCheck;
        watcher.Created += ScheduleCheck;
        watcher.Renamed += ScheduleCheck;

        session.Watcher = watcher;
        session.DebounceTimer = debounceTimer;
        watcher.EnableRaisingEvents = true;
    }

    private static void DisposeWatcher(OpenedFileSession session)
    {
        if (session.Watcher is not null)
        {
            session.Watcher.EnableRaisingEvents = false;
            session.Watcher.Dispose();
            session.Watcher = null;
        }

        session.DebounceTimer?.Stop();
        session.DebounceTimer?.Dispose();
        session.DebounceTimer = null;
    }

    private void RemoveAndCleanupSession(OpenedFileSession session, bool deleteTempDirectory)
    {
        DisposeWatcher(session);
        lock (_openedFileSessions)
        {
            _openedFileSessions.Remove(session);
        }

        if (deleteTempDirectory)
        {
            TryDeleteDirectory(session.TempDirectory);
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
        }

        process.Dispose();
        if (session is null || IsDisposed || !IsHandleCreated)
        {
            return;
        }

        try
        {
            BeginInvoke(new Action(() => OfferReimportIfModified(session)));
        }
        catch (InvalidOperationException)
        {
            // The window closed before the process-exit callback could be posted.
        }
    }

    /// <summary>Compares the exported temp file against its original hash and, if it changed, offers to
    /// write it back into the vault. Shared by the default-open (process-exit) and the "Open with…"
    /// (file-watcher) flows. The session is removed from tracking here so it is not cleaned up twice.</summary>
    private void OfferReimportIfModified(OpenedFileSession session)
    {
        lock (_openedFileSessions)
        {
            if (IsDisposed || Disposing || !_openedFileSessions.Contains(session))
            {
                return;
            }
        }

        if (_isLocked)
        {
            session.ReimportPending = true;
            return;
        }

        session.ReimportPending = false;
        bool watching = session.Watcher is not null;
        string updatedHash;
        try
        {
            updatedHash = ComputeFileHash(session.TempFilePath, watching ? FileShare.None : FileShare.Read);
        }
        catch (IOException ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            if (!watching)
            {
                RemoveAndCleanupSession(session, deleteTempDirectory: true);
            }

            return;
        }
        catch (IOException) when (watching)
        {
            session.DebounceTimer?.Start();
            return;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            RemoveAndCleanupSession(session, deleteTempDirectory: false);
            ShowError("Check External File", ex);
            ShowKeptExternalCopy(session, "The local copy could not be checked.");
            return;
        }

        if (string.Equals(updatedHash, session.OriginalHash, StringComparison.OrdinalIgnoreCase))
        {
            if (!watching)
            {
                RemoveAndCleanupSession(session, deleteTempDirectory: true);
            }

            return;
        }

        RemoveAndCleanupSession(session, deleteTempDirectory: false);
        if (!ReferenceEquals(_sessionContext, session.Origin))
        {
            ShowKeptExternalCopy(session, "The original vault session is no longer active.");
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
            ShowKeptExternalCopy(session);
            return;
        }

        if (!ReferenceEquals(_sessionContext, session.Origin))
        {
            ShowKeptExternalCopy(session, "The original vault session is no longer active.");
            return;
        }

        if (TryRunOperationAsync("Importing File", "Writing the modified file back to the vault...", options => session.Origin.Client.WriteFromFileAsync(session.VaultPath, session.TempFilePath, options), out VaultNodeDetails _))
        {
            TryDeleteDirectory(session.TempDirectory);
            LoadVaultStructure(_currentPath);
        }
        else
        {
            ShowKeptExternalCopy(session, "The re-import failed.");
        }
    }

    private void ShowKeptExternalCopy(OpenedFileSession session, string? reason = null)
    {
        string message = $"The local copy was kept at:{Environment.NewLine}{session.TempFilePath}";
        if (reason is not null)
        {
            message = $"{reason}{Environment.NewLine}{Environment.NewLine}{message}";
        }

        MessageBox.Show(this, message, "Local Copy Kept", MessageBoxButtons.OK, MessageBoxIcon.Information);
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

        if (!WindowsNameValidator.TryValidateRelativePath(input, out string nameError))
        {
            MessageBox.Show(this, nameError, "Invalid Name", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        string folderPath = VaultPathUtility.Resolve(parentPath, input);
        if (TryRunOperationAsync("Creating Folder", "Creating the folder inside the vault...", options => Session.Client.CreateDirectoryAsync(folderPath, options), out VaultNodeDetails _))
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
            Array.Empty<byte>(),
            allowPathEdit: true,
            allowSave: true);

        if (dialog.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        if (!WindowsNameValidator.TryValidateRelativePath(dialog.VaultPath, out string nameError))
        {
            MessageBox.Show(this, nameError, "Invalid Name", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        if (TryRunOperationAsync("Writing Text File", "Creating the text file inside the vault...", options => Session.Client.WriteBytesAsync(dialog.VaultPath, dialog.ContentBytes, options), out VaultNodeDetails _))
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

        if (TryRunOperationAsync("Importing Folder", "Encrypting and importing the selected folder...", options => Session.Client.ImportAsync(dialog.SelectedPath, targetDirectory, options), out ImportResult _))
        {
            LoadVaultStructure(targetDirectory);
        }
    }

    private void EditSelectedTextFile()
    {
        VaultEntryView? entry = GetSelectedEntry();
        if (entry is null || IsDirectory(entry))
        {
            return;
        }

        if (!TryRunOperationAsync("Loading File", "Reading the file content from the vault...",
            options => Session.Client.ReadFileBytesAsync(entry.Path, options.CancellationToken, options.MaxDegreeOfParallelism), out byte[] fileBytes))
        {
            return;
        }

        string title = entry.CanWrite ? "Edit Text File" : "View Text File";
        string description = "Review or edit the file content below. The original text encoding is detected and preserved.";

        using TextFileEditorDialog dialog = new TextFileEditorDialog(
            title,
            description,
            entry.Path,
            fileBytes,
            allowPathEdit: false,
            allowSave: entry.CanWrite);

        if (dialog.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        if (!entry.CanWrite)
        {
            return;
        }

        if (TryRunOperationAsync("Saving Text File", "Writing the updated content back to the vault...", options => Session.Client.WriteBytesAsync(entry.Path, dialog.ContentBytes, options), out VaultNodeDetails _))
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

        if (TryRunOperationAsync("Deleting Item", "Deleting the selected vault item...", options => Session.Client.DeleteAsync(normalizedPath, options)))
        {
            LoadVaultStructure(reloadPath);
        }
    }

    private void ShowProperties(string path)
    {
        using NodePropertiesDialog dialog = new NodePropertiesDialog(Session.Client, path);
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
        if (_sessionContext is null)
        {
            return;
        }

        List<VaultEntryView> selectedEntries = GetSelectedEntries();
        int selectionCount = selectedEntries.Count;
        VaultEntryView? selectedEntry = selectionCount > 0 ? selectedEntries[0] : null;
        bool single = selectionCount == 1;
        bool hasEntry = selectionCount >= 1;
        bool entryIsDirectory = single && IsDirectory(selectedEntry!);
        bool canOpenEntry = single && (entryIsDirectory || selectedEntry!.CanRead);
        bool canEditTextEntry = single && !entryIsDirectory && selectedEntry!.CanRead;
        bool canOpenWithEntry = single && !entryIsDirectory && selectedEntry!.CanRead;
        bool canExportEntry = selectedEntries.Any(entry => !IsDirectory(entry) && entry.CanRead);
        bool canCopyEntry = hasEntry;
        bool canMoveEntry = hasEntry && selectedEntries.All(entry => entry.CanDelete);
        bool canRenameEntry = single && selectedEntry!.CanDelete;
        bool canDeleteEntry = canMoveEntry;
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
        listOpenWithToolStripMenuItem.Enabled = canOpenWithEntry;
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
        VaultOverview overview = Session.Overview;
        VaultSessionInfo sessionInfo = Session.SessionInfo;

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
        await Session.Client.ImportManyAsync(sourcePaths, targetDirectory, options);
    }

    private async Task ExportDragPayloadAsync(VaultDragPayload payload, string stagingRoot, string exportPath, VaultExecutionOptions options)
    {
        EnsureHardenedDirectory(stagingRoot);
        if (!payload.IsDirectory)
        {
            await Session.Client.ExportFileAsync(payload.SourcePath, exportPath, options);
            return;
        }

        ReportProgress(options, "Scanning directory structure", payload.SourcePath, 0L, 1L, isIndeterminate: true);
        DirectoryExportPlan plan = await BuildDirectoryExportPlanAsync(payload.SourcePath, exportPath);

        foreach (string directoryPath in plan.Directories)
        {
            options.CancellationToken.ThrowIfCancellationRequested();
            Directory.CreateDirectory(directoryPath);
            ReportProgress(options, "Creating folder structure", directoryPath, 0L, 1L, isIndeterminate: true);
        }

        if (plan.Files.Count == 0)
        {
            ReportProgress(options, "Export completed", payload.SourcePath, 1L, 1L);
            return;
        }

        await Session.Client.ExportManyAsync(plan.Files.Select(file => new VaultExportRequest(file.SourcePath, file.OutputPath)).ToArray(), options);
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
        VaultDirectoryView directory = await Session.Client.BrowseDirectoryAsync(sourcePath);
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
            PathOperationMode.Copy => TryRunOperationAsync("Copying Item", "Copying the selected item inside the vault...", options => Session.Client.CopyAsync(sourcePath, targetPath, options), out VaultNodeDetails _),
            _ => TryRunOperationAsync("Moving Item", "Moving the selected item inside the vault...", options => Session.Client.MoveAsync(sourcePath, targetPath, options), out VaultNodeDetails _)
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

        if (!TryRunOperationAsync("Loading Folder", "Loading folder contents...", () => Session.Client.BrowseDirectoryAsync(normalizedPath), out directory))
        {
            return false;
        }

        _directoryCache[normalizedPath] = directory;
        return true;
    }

    private static string FormatSize(VaultEntryView entry)
    {
        return IsDirectory(entry) ? string.Empty : FormatBytes(entry.Size);
    }

    private static string FormatBytes(long bytes)
    {
        string[] units = { "B", "KB", "MB", "GB", "TB" };
        double value = bytes;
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

    private static string ComputeFileHash(string filePath, FileShare fileShare = FileShare.Read)
    {
        using FileStream stream = File.Open(filePath, FileMode.Open, FileAccess.Read, fileShare);
        return Convert.ToHexString(SHA256.HashData(stream));
    }

    private void CleanupTemporaryWorkspace()
    {
        try
        {
            EnsureHardenedDirectory(_temporaryWorkspaceRoot);
            foreach (string directory in Directory.GetDirectories(_temporaryWorkspaceRoot))
            {
                DateTime lastWriteUtc = Directory.GetLastWriteTimeUtc(directory);
                if (lastWriteUtc < DateTime.UtcNow.AddDays(-1))
                {
                    SecureDeleteDirectory(directory);
                }
            }
        }
        catch
        {
            // Best-effort cleanup only.
        }
    }

    private List<VaultEntryView> GetSelectedEntries()
    {
        List<VaultEntryView> entries = new List<VaultEntryView>();
        foreach (ListViewItem item in entryListView.SelectedItems)
        {
            if (item.Tag is VaultEntryView entry)
            {
                entries.Add(entry);
            }
        }

        return entries;
    }

    private void DeleteSelectedEntries()
    {
        List<VaultEntryView> entries = GetSelectedEntries();
        if (entries.Count == 0)
        {
            return;
        }

        if (entries.Count == 1)
        {
            DeletePath(entries[0].Path);
            return;
        }

        DialogResult choice = MessageBox.Show(
            this,
            $"Delete {entries.Count} selected items from the vault?",
            "Delete Items",
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Warning);
        if (choice != DialogResult.Yes)
        {
            return;
        }

        List<string> paths = entries
            .Select(entry => VaultPathUtility.Normalize(entry.Path))
            .Where(path => path != _rootPath)
            .ToList();

        if (TryRunOperationAsync("Deleting Items", "Deleting the selected items...", options => DeleteManyAsync(paths, options)))
        {
            LoadVaultStructure(_currentPath);
        }
    }

    private async Task DeleteManyAsync(IReadOnlyList<string> paths, VaultExecutionOptions options)
    {
        foreach (string path in paths)
        {
            options.CancellationToken.ThrowIfCancellationRequested();
            await Session.Client.DeleteAsync(path, options);
        }
    }

    private void ExportSelectedEntries()
    {
        List<VaultEntryView> files = GetSelectedEntries().Where(entry => !IsDirectory(entry)).ToList();
        if (files.Count == 0)
        {
            MessageBox.Show(this, "Select one or more files to export.", "Export", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        if (files.Count == 1)
        {
            ExportSingleFile(files[0]);
            return;
        }

        using FolderBrowserDialog dialog = new FolderBrowserDialog
        {
            Description = "Choose the folder to export the selected files into.",
            UseDescriptionForTitle = true,
            ShowNewFolderButton = true
        };

        if (dialog.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        string targetDirectory = dialog.SelectedPath;
        List<VaultExportRequest> requests = files
            .Select(file => new VaultExportRequest(file.Path, Path.Combine(targetDirectory, SanitizeFileSystemName(file.Name))))
            .ToList();

        TryRunOperationAsync(
            "Exporting Files",
            "Decrypting and exporting the selected files...",
            options => Session.Client.ExportManyAsync(requests, options));
    }

    private void ExportSingleFile(VaultEntryView entry)
    {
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

        TryRunOperationAsync("Exporting File", "Decrypting and exporting the selected file...", options => Session.Client.ExportFileAsync(entry.Path, dialog.FileName, options), out FileExportResult _);
    }

    private void BulkPathOperation(PathOperationMode mode)
    {
        List<VaultEntryView> entries = GetSelectedEntries()
            .Where(entry => VaultPathUtility.Normalize(entry.Path) != _rootPath)
            .ToList();
        if (entries.Count == 0)
        {
            return;
        }

        if (entries.Count == 1)
        {
            RunPathOperation(mode, entries[0].Path);
            return;
        }

        string verb = mode == PathOperationMode.Copy ? "Copy" : "Move";
        string? input = TextPromptDialog.Prompt(this, $"{verb} {entries.Count} Items", "Target vault folder for the selected items:");
        if (string.IsNullOrWhiteSpace(input))
        {
            return;
        }

        string targetDirectory = VaultPathUtility.Resolve(_currentPath, input);
        if (TryRunOperationAsync($"{verb}ing Items", $"{verb}ing the selected items...", options => BulkCopyMoveAsync(mode, entries, targetDirectory, options)))
        {
            LoadVaultStructure(mode == PathOperationMode.Move ? targetDirectory : _currentPath);
        }
    }

    private async Task BulkCopyMoveAsync(PathOperationMode mode, IReadOnlyList<VaultEntryView> entries, string targetDirectory, VaultExecutionOptions options)
    {
        if (mode == PathOperationMode.Copy)
        {
            await Session.Client.CopyManyAsync(entries.Select(entry =>
                new VaultCopyRequest(entry.Path, VaultPathUtility.Combine(targetDirectory, entry.Name))).ToArray(), options);
            return;
        }

        foreach (VaultEntryView entry in entries)
        {
            options.CancellationToken.ThrowIfCancellationRequested();
            string target = VaultPathUtility.Combine(targetDirectory, entry.Name);
            await Session.Client.MoveAsync(entry.Path, target, options);
        }
    }

    private string FilterText => filterToolStripTextBox.Text?.Trim() ?? string.Empty;

    private void ClearFilterText()
    {
        if (filterToolStripTextBox.Text.Length == 0)
        {
            return;
        }

        _suppressFilter = true;
        filterToolStripTextBox.Text = string.Empty;
        _suppressFilter = false;
    }

    private void FilterToolStripTextBox_TextChanged(object? sender, EventArgs e)
    {
        if (_suppressFilter)
        {
            return;
        }

        RenderCurrentEntries();
    }

    private void RenderCurrentEntries()
    {
        if (_currentDirectoryView is null)
        {
            return;
        }

        string filter = FilterText;
        List<VaultEntryView> entries = _currentDirectoryView.Entries
            .Where(entry => filter.Length == 0 || entry.Name.Contains(filter, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(IsDirectory)
            .ThenBy(entry => entry.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();

        entryListView.BeginUpdate();
        entryListView.Items.Clear();
        foreach (VaultEntryView entry in entries)
        {
            AddEntryRow(entry, entry.Name);
        }

        entryListView.EndUpdate();

        RefreshFolderSizes();

        pathToolStripStatusLabel.Text = $"Path: {VaultPathUtility.GetDisplayPath(_currentPath)}";
        itemsToolStripStatusLabel.Text = filter.Length == 0
            ? $"Items: {_currentDirectoryView.Entries.Count}"
            : $"Items: {entries.Count} / {_currentDirectoryView.Entries.Count} (filtered)";
        UpdateActionStates();
    }

    private void RebuildBreadcrumb(string path)
    {
        breadcrumbToolStrip.SuspendLayout();
        breadcrumbToolStrip.Items.Clear();

        ToolStripButton rootButton = new ToolStripButton(_rootNodeText)
        {
            Tag = _rootPath,
            DisplayStyle = ToolStripItemDisplayStyle.Text
        };
        rootButton.Click += BreadcrumbSegment_Click;
        breadcrumbToolStrip.Items.Add(rootButton);

        if (!string.Equals(path, _rootPath, StringComparison.Ordinal) && VaultPathUtility.IsDescendantOrSelf(_rootPath, path))
        {
            foreach (string segmentPath in VaultPathUtility.GetChain(_rootPath, path).Skip(1))
            {
                breadcrumbToolStrip.Items.Add(new ToolStripLabel(">"));
                ToolStripButton segmentButton = new ToolStripButton(VaultPathUtility.GetName(segmentPath))
                {
                    Tag = segmentPath,
                    DisplayStyle = ToolStripItemDisplayStyle.Text
                };
                segmentButton.Click += BreadcrumbSegment_Click;
                breadcrumbToolStrip.Items.Add(segmentButton);
            }
        }

        breadcrumbToolStrip.ResumeLayout();
    }

    private void BreadcrumbSegment_Click(object? sender, EventArgs e)
    {
        if (sender is ToolStripButton button && button.Tag is string path)
        {
            NavigateToDirectory(path);
        }
    }

    private void SearchVaultToolStripButton_Click(object? sender, EventArgs e)
    {
        string term = FilterText;
        if (term.Length == 0)
        {
            MessageBox.Show(this, "Enter text in the filter box first, then click \"Search vault\".", "Search", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        if (!TryRunOperationAsync("Searching", $"Searching the vault for \"{term}\"...", options => SearchVaultAsync(_currentPath, term, options), out List<VaultEntryView> results))
        {
            return;
        }

        ShowSearchResults(term, results);
    }

    private async Task<List<VaultEntryView>> SearchVaultAsync(string startPath, string term, VaultExecutionOptions options)
    {
        List<VaultEntryView> matches = new List<VaultEntryView>();
        Queue<string> pending = new Queue<string>();
        pending.Enqueue(startPath);

        while (pending.Count > 0)
        {
            options.CancellationToken.ThrowIfCancellationRequested();
            string directory = pending.Dequeue();

            VaultDirectoryView view;
            try
            {
                view = await Session.Client.BrowseDirectoryAsync(directory, options.CancellationToken);
            }
            catch
            {
                continue;
            }

            foreach (VaultEntryView entry in view.Entries)
            {
                if (entry.Name.Contains(term, StringComparison.OrdinalIgnoreCase))
                {
                    matches.Add(entry);
                }

                if (IsDirectory(entry))
                {
                    pending.Enqueue(entry.Path);
                }
            }
        }

        return matches;
    }

    private void ShowSearchResults(string term, List<VaultEntryView> results)
    {
        entryListView.BeginUpdate();
        entryListView.Items.Clear();
        foreach (VaultEntryView entry in results
            .OrderByDescending(IsDirectory)
            .ThenBy(entry => entry.Path, StringComparer.OrdinalIgnoreCase))
        {
            AddEntryRow(entry, VaultPathUtility.GetDisplayPath(entry.Path));
        }

        entryListView.EndUpdate();
        pathToolStripStatusLabel.Text = $"Search results for \"{term}\" (Enter/double-click to open; clear the filter box to return)";
        itemsToolStripStatusLabel.Text = $"Matches: {results.Count}";
        UpdateActionStates();
    }

    private void VaultSettingsToolStripMenuItem_Click(object? sender, EventArgs e)
    {
        using VaultSettingsDialog dialog = new VaultSettingsDialog(Session);
        dialog.ShowDialog(this);

        if (dialog.UpdatedConnection is not null)
        {
            ReopenSession(dialog.UpdatedConnection);
        }
        else if (dialog.NeedsReload)
        {
            LoadVaultStructure(_currentPath);
        }
    }

    private void AppSettingsToolStripMenuItem_Click(object? sender, EventArgs e)
    {
        using AppSettingsDialog dialog = new AppSettingsDialog();
        if (dialog.ShowDialog(this) == DialogResult.OK)
        {
            ConfigureAutoLock();
            RebuildEntryImageLists();
            if (_currentDirectoryView is not null)
            {
                RenderCurrentEntries();
            }
        }
    }

    private void ReopenSession(VaultConnectionOptions connection)
    {
        if (!TryRunOperationAsync("Reopening Vault", "Reconnecting with the updated credentials...",
            () => OpenSessionAsync(connection), out VaultSessionContext newSession))
        {
            return;
        }

        _sessionContext = newSession;
        LoadVaultStructure(null);
    }

    private async Task<VaultSessionContext> OpenSessionAsync(VaultConnectionOptions connection)
    {
        IVaultClient client = _toolkit.CreateClient(connection);
        VaultOverview overview = await client.GetOverviewAsync();
        VaultSessionInfo sessionInfo = await client.GetSessionInfoAsync();
        return new VaultSessionContext(_toolkit, client, connection, overview, sessionInfo);
    }

    private void RecentVaultsToolStripMenuItem_DropDownOpening(object? sender, EventArgs e)
    {
        recentVaultsToolStripMenuItem.DropDownItems.Clear();
        IReadOnlyList<RecentVaultEntry> recents = UiStateStore.Instance.GetRecentVaults();
        if (recents.Count == 0)
        {
            recentVaultsToolStripMenuItem.DropDownItems.Add(new ToolStripMenuItem("(none)") { Enabled = false });
            return;
        }

        foreach (RecentVaultEntry entry in recents)
        {
            string label = string.IsNullOrWhiteSpace(entry.Name) ? entry.VaultPath : $"{entry.Name} - {entry.VaultPath}";
            ToolStripMenuItem item = new ToolStripMenuItem(label) { Tag = entry.VaultPath };
            item.Click += RecentVaultItem_Click;
            recentVaultsToolStripMenuItem.DropDownItems.Add(item);
        }
    }

    private void RecentVaultItem_Click(object? sender, EventArgs e)
    {
        if (sender is not ToolStripMenuItem item || item.Tag is not string vaultPath)
        {
            return;
        }

        RecentVaultEntry? known = UiStateStore.Instance.FindVault(vaultPath);
        VaultConnectionOptions seed = new VaultConnectionOptions(vaultPath, string.Empty, known?.KeyPath);
        using OpenVaultDialog dialog = new OpenVaultDialog(_toolkit, seed, known?.Name, known?.PreferExternalKey ?? false);
        if (dialog.ShowDialog(this) == DialogResult.OK && dialog.SessionContext is not null)
        {
            SetSession(dialog.SessionContext);
        }
    }

    private void MaybeVerifyOnOpen()
    {
        if (!UiStateStore.Instance.VerifyOnOpen)
        {
            return;
        }

        try
        {
            ProgressDialog.Execute(this, "Verify Integrity", "Checking the journal, vault state, and file contents...",
                options => Session.Client.VerifyAsync(options.CancellationToken, options.MaxDegreeOfParallelism));
        }
        catch (Exception ex)
        {
            OfferRepairAfterIntegrityFailure(ex.Message);
        }
    }

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        RestoreWindowLayout();
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        SaveWindowLayout();
        base.OnFormClosing(e);
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        if (_messageFilterAdded)
        {
            Application.RemoveMessageFilter(this);
            _messageFilterAdded = false;
        }

        _autoLockTimer?.Stop();
        _selectionInfoCts?.Cancel();
        _folderSizeCts?.Cancel();

        lock (_openedFileSessions)
        {
            foreach (OpenedFileSession session in _openedFileSessions)
            {
                DisposeWatcher(session);
            }
        }

        SecureCleanupAllTemporaryWorkspace();
        base.OnFormClosed(e);
    }

    private void RestoreWindowLayout()
    {
        if (_layoutRestored || !UiStateStore.Instance.RememberWindowLayout)
        {
            return;
        }

        _layoutRestored = true;
        WindowLayoutSettings? layout = UiStateStore.Instance.GetMainWindowLayout();
        if (layout is null || layout.Width <= 0 || layout.Height <= 0)
        {
            return;
        }

        try
        {
            Rectangle bounds = new Rectangle(layout.Left, layout.Top, layout.Width, layout.Height);
            if (IsOnScreen(bounds))
            {
                StartPosition = FormStartPosition.Manual;
                Bounds = bounds;
            }

            if (layout.BrowserSplitterDistance is int browser)
            {
                TrySetSplitter(browserSplitContainer, browser);
            }

            if (layout.SidebarSplitterDistance is int sidebar)
            {
                TrySetSplitter(splitContainer1, sidebar);
            }

            WindowState = layout.WindowState == FormWindowState.Minimized ? FormWindowState.Normal : layout.WindowState;
        }
        catch
        {
            // Ignore a corrupt persisted layout.
        }
    }

    private void SaveWindowLayout()
    {
        if (!UiStateStore.Instance.RememberWindowLayout)
        {
            return;
        }

        Rectangle bounds = WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
        UiStateStore.Instance.SaveMainWindowLayout(new WindowLayoutSettings
        {
            WindowState = WindowState == FormWindowState.Minimized ? FormWindowState.Normal : WindowState,
            Left = bounds.Left,
            Top = bounds.Top,
            Width = bounds.Width,
            Height = bounds.Height,
            BrowserSplitterDistance = SafeSplitter(browserSplitContainer),
            SidebarSplitterDistance = SafeSplitter(splitContainer1)
        });
    }

    private static int? SafeSplitter(SplitContainer container)
    {
        try { return container.SplitterDistance; } catch { return null; }
    }

    private static void TrySetSplitter(SplitContainer container, int distance)
    {
        try { container.SplitterDistance = distance; } catch { }
    }

    private static bool IsOnScreen(Rectangle bounds)
    {
        foreach (Screen screen in Screen.AllScreens)
        {
            if (screen.WorkingArea.IntersectsWith(bounds))
            {
                return true;
            }
        }

        return false;
    }

    private void ConfigureAutoLock()
    {
        if (UiStateStore.Instance.AutoLockMinutes <= 0)
        {
            _autoLockTimer?.Stop();
            return;
        }

        if (_autoLockTimer is null)
        {
            _autoLockTimer = new System.Windows.Forms.Timer { Interval = 15000 };
            _autoLockTimer.Tick += AutoLockTimer_Tick;
        }

        if (!_messageFilterAdded)
        {
            Application.AddMessageFilter(this);
            _messageFilterAdded = true;
        }

        _lastActivityUtc = DateTime.UtcNow;
        _autoLockTimer.Start();
    }

    private void AutoLockTimer_Tick(object? sender, EventArgs e)
    {
        int minutes = UiStateStore.Instance.AutoLockMinutes;
        if (minutes <= 0 || _isLocked || !Enabled)
        {
            return;
        }

        if (DateTime.UtcNow - _lastActivityUtc >= TimeSpan.FromMinutes(minutes))
        {
            LockSession();
        }
    }

    public bool PreFilterMessage(ref Message m)
    {
        switch (m.Msg)
        {
            case 0x0100:
            case 0x0200:
            case 0x0201:
            case 0x0204:
            case 0x020A:
                _lastActivityUtc = DateTime.UtcNow;
                break;
        }

        return false;
    }

    private void LockSession()
    {
        if (_isLocked)
        {
            return;
        }

        _isLocked = true;
        browserSplitContainer.Visible = false;
        try
        {
            while (true)
            {
                using LockDialog dialog = new LockDialog(Session.Overview.VaultPath);
                if (dialog.ShowDialog(this) != DialogResult.OK)
                {
                    Close();
                    return;
                }

                if (TryUnlock(dialog.Password))
                {
                    break;
                }

                MessageBox.Show(this, "Incorrect vault password.", "Locked", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }
        finally
        {
            browserSplitContainer.Visible = true;
            _isLocked = false;
            _lastActivityUtc = DateTime.UtcNow;
        }

        OpenedFileSession[] pending;
        lock (_openedFileSessions)
        {
            pending = _openedFileSessions.Where(session => session.ReimportPending).ToArray();
        }

        foreach (OpenedFileSession session in pending)
        {
            OfferReimportIfModified(session);
        }
    }

    private bool TryUnlock(string password)
    {
        try
        {
            VaultConnectionOptions probe = Session.Connection with { VaultPassword = password };
            ProgressDialog.Execute(this, "Unlocking", "Verifying the vault password...",
                options => _toolkit.CreateClient(probe).GetOverviewAsync(options.CancellationToken));
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static void EnsureHardenedDirectory(string path)
    {
        Directory.CreateDirectory(path);
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        try
        {
            DirectoryInfo info = new DirectoryInfo(path);
            DirectorySecurity security = info.GetAccessControl();
            security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
            foreach (FileSystemAccessRule existing in security.GetAccessRules(true, false, typeof(SecurityIdentifier)))
            {
                security.RemoveAccessRule(existing);
            }

            SecurityIdentifier? user = WindowsIdentity.GetCurrent().User;
            if (user is not null)
            {
                security.AddAccessRule(new FileSystemAccessRule(
                    user,
                    FileSystemRights.FullControl,
                    InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit,
                    PropagationFlags.None,
                    AccessControlType.Allow));
            }

            info.SetAccessControl(security);
        }
        catch
        {
            // Best-effort ACL tightening; the per-user temp location is the primary protection.
        }
    }

    private void SecureCleanupAllTemporaryWorkspace()
    {
        try
        {
            if (!Directory.Exists(_temporaryWorkspaceRoot))
            {
                return;
            }

            foreach (string directory in Directory.GetDirectories(_temporaryWorkspaceRoot))
            {
                SecureDeleteDirectory(directory);
            }
        }
        catch
        {
            // Best-effort cleanup only.
        }
    }

    private static void SecureDeleteDirectory(string directoryPath)
    {
        try
        {
            if (!Directory.Exists(directoryPath))
            {
                return;
            }

            foreach (string file in Directory.EnumerateFiles(directoryPath, "*", SearchOption.AllDirectories))
            {
                TryOverwriteFile(file);
            }

            Directory.Delete(directoryPath, true);
        }
        catch
        {
            // Best-effort; the directory may still be deleted by the OS later.
        }
    }

    private static void TryOverwriteFile(string filePath)
    {
        try
        {
            FileInfo info = new FileInfo(filePath);
            if (!info.Exists)
            {
                return;
            }

            info.Attributes = FileAttributes.Normal;
            long length = info.Length;
            using FileStream stream = new FileStream(filePath, FileMode.Open, FileAccess.Write, FileShare.None);
            int bufferSize = (int)Math.Clamp(length, 1L, 81920L);
            byte[] buffer = new byte[bufferSize];
            RandomNumberGenerator.Fill(buffer);

            long remaining = length;
            while (remaining > 0)
            {
                int chunk = (int)Math.Min(remaining, buffer.Length);
                stream.Write(buffer, 0, chunk);
                remaining -= chunk;
            }

            stream.Flush(true);
        }
        catch
        {
            // If overwrite fails, the subsequent delete still removes the entry.
        }
    }

    private static void TryDeleteDirectory(string directoryPath)
    {
        // Decrypted plaintext copies are overwritten before deletion so they do not linger on disk.
        SecureDeleteDirectory(directoryPath);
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

    /// <summary>Tracks a vault file that was exported to a temporary location and opened externally, so a
    /// modified copy can be offered back into the vault. Default opens track the launched process
    /// (<see cref="ProcessId"/>); "Open with…" opens have no trackable process and watch the temp file via
    /// <see cref="Watcher"/> instead.</summary>
    private sealed class OpenedFileSession
    {
        public OpenedFileSession(VaultSessionContext origin, int? processId, string vaultPath, string tempDirectory, string tempFilePath, string originalHash)
        {
            Origin = origin;
            ProcessId = processId;
            VaultPath = vaultPath;
            TempDirectory = tempDirectory;
            TempFilePath = tempFilePath;
            OriginalHash = originalHash;
        }

        public VaultSessionContext Origin { get; }
        public int? ProcessId { get; }
        public string VaultPath { get; }
        public string TempDirectory { get; }
        public string TempFilePath { get; }
        public string OriginalHash { get; }
        public FileSystemWatcher? Watcher { get; set; }
        public System.Windows.Forms.Timer? DebounceTimer { get; set; }
        public bool ReimportPending { get; set; }
    }

    private sealed record VaultDragPayload(
        string SourcePath,
        string Name,
        bool IsDirectory,
        bool CanCopy,
        bool CanMove);
}
