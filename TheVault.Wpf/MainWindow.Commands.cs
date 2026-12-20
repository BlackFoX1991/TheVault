using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Windows.Controls.Primitives;
using Microsoft.Win32;

namespace TheVault.Wpf;

public partial class MainWindow
{
    private ClipboardEntries? _clipboard;
    private ClipboardEntries? _dragged;
    private Point? _dragStart;
    private const string VaultDragFormat = "TheVault.Wpf.Entries";

    private IReadOnlyDictionary<string, ICommand> CreateCommands()
    {
        var commands = new Dictionary<string, ICommand>(StringComparer.Ordinal);
        void Add(string name, Func<Task> execute, Func<bool>? enabled = null) =>
            commands.Add(name, new ExplorerCommand(_ => ExecuteCommandAsync(execute), _ => enabled?.Invoke() ?? Ready));
        void AddAction(string name, Action execute, Func<bool>? enabled = null) => Add(name, () => { execute(); return Task.CompletedTask; }, enabled);
        bool CanCreate() => Browsing && _directory!.CanCreate && _searchTerm is null;
        bool HasSelection() => Browsing && SingleSelected() is not null;
        bool CanReadFile() => Browsing && SingleSelected() is { IsDirectory: false, Source.CanRead: true };
        bool CanCopySelection() => Browsing && SelectedEntries() is { Count: > 0 } entries && entries.All(CanCopy);
        bool CanDeleteSelection() => Browsing && SelectedEntries() is { Count: > 0 } entries && entries.All(entry => entry.Source.CanDelete);
        bool CanOpenSelection() => Browsing && SingleSelected() is { } entry && (entry.IsDirectory ? entry.Source.CanList : entry.Source.CanRead);

        Add("NewVault", NewVaultAsync);
        Add("OpenVault", () => OpenVaultAsync());
        Add("Recent", OpenRecentAsync);
        AddAction("Exit", Close, () => _running is null);
        AddAction("Cancel", () => _running?.Cancel(), () => CanCancel);
        AddAction("AppSettings", AppSettings);
        AddAction("About", () => VaultDialogs.About(this), () => !_closed && _running is null && !_dialogOpen);
        Add("VaultSettings", VaultSettingsAsync, () => Browsing);
        Add("Users", ShowUsersAsync, () => Browsing);
        Add("Journal", () => ShowJournalAsync(null), () => Browsing);
        Add("ItemJournal", () => ShowJournalAsync(SingleSelected()!.Path), HasSelection);
        Add("Verify", () => RunAsync(T("CheckingIntegrity"), options => VerifyCoreAsync(options.CancellationToken, showReport: true)), () => Browsing);
        AddAction("Lock", () => Lock(), () => Browsing);
        Add("Unlock", UnlockAsync, () => IsLocked && _running is null && !_dialogOpen && _sessionDialogs.Count == 0);
        AddAction("GenerateKey", () => VaultDialogs.GenerateKey(this, _toolkit, _session?.Overview.CryptoProfile ?? VaultCryptoProfile.Rsa));
        AddAction("ProtectKey", () => VaultDialogs.ProtectKey(this, _toolkit));
        AddAction("PublicKey", () => VaultDialogs.ExportPublicKey(this, _toolkit, _session?.SessionInfo.KeyPath));
        Add("Back", () => NavigateFromHistoryAsync(_historyIndex - 1), () => Browsing && _historyIndex > 0);
        Add("Forward", () => NavigateFromHistoryAsync(_historyIndex + 1), () => Browsing && _historyIndex + 1 < _history.Count);
        Add("Up", () => RunAsync(T("OpeningFolder"), options => NavigateAsync(VaultPathUtility.GetParent(_currentPath), options)),
            () => Browsing && _currentPath != _rootPath);
        Add("Refresh", () => RunAsync(T("RefreshingVault"), options => ReloadAsync(options.CancellationToken)), () => Browsing);
        commands.Add("GoTo", new ExplorerCommand(parameter => ExecuteCommandAsync(() => RunAsync(T("OpeningFolder"),
            options => NavigateAsync((string)parameter!, options))), parameter => Browsing && parameter is string));
        AddAction("Details", () => SetLayout(LayoutMode.Details), () => Browsing);
        AddAction("List", () => SetLayout(LayoutMode.List), () => Browsing);
        AddAction("Tiles", () => SetLayout(LayoutMode.Tiles), () => Browsing);
        AddAction("FocusSearch", () => { SearchBox.Focus(); SearchBox.SelectAll(); }, () => Browsing);
        AddAction("ClearFilter", () => FilterText = "", () => Browsing && FilterText.Length != 0);
        Add("Search", SearchAsync, () => Browsing && !string.IsNullOrWhiteSpace(FilterText));
        Add("NewFolder", () => NewFolderAsync(_currentPath), CanCreate);
        Add("NewText", NewTextAsync, CanCreate);
        Add("ImportFiles", () => ChooseFilesAsync(_currentPath), CanCreate);
        Add("ImportFolder", () => ChooseFolderAsync(_currentPath), CanCreate);
        Add("Export", ExportAsync, () => Browsing && SelectedEntries() is { Count: > 0 } entries && entries.All(entry => !entry.IsDirectory && entry.Source.CanRead));
        Add("OpenItem", OpenItemAsync, CanOpenSelection);
        Add("OpenWith", () => OpenExternalAsync(SingleSelected()!, usePicker: true), CanReadFile);
        Add("EditText", EditTextAsync, CanReadFile);
        Add("Rename", () => RunPathActionAsync(PathOperationMode.Rename), () => HasSelection() && SingleSelected()!.Source.CanDelete);
        Add("MoveTo", () => RunPathActionAsync(PathOperationMode.Move), () => HasSelection() && SingleSelected()!.Source.CanDelete);
        Add("CopyTo", () => RunPathActionAsync(PathOperationMode.Copy), () => HasSelection() && CanCopy(SingleSelected()!));
        Add("Delete", () => DeleteAsync(permanent: false), CanDeleteSelection);
        Add("DeletePermanently", () => DeleteAsync(permanent: true), CanDeleteSelection);
        Add("Trash", ShowTrashAsync, () => Browsing);
        commands.Add("BackupNow", new ExplorerCommand(_ => ExecuteCommandAsync(BackupNowAsync), _ => CanBackUp));
        commands.Add("Backups", new ExplorerCommand(_ => ExecuteCommandAsync(ShowBackupsAsync), _ => CanBackUp));
        Add("Versions", ShowVersionsAsync, () => Browsing && SingleSelected() is { IsDirectory: false, Source.CanRead: true });
        Add("ConfirmContent", ConfirmContentAsync, () => Browsing && SelectedEntries() is { Count: > 0 } entries
            && entries.Any(entry => entry.IsUnverified) && entries.All(entry => entry.Source.CanGrant));
        AddAction("Cut", () => CaptureClipboard(move: true), CanDeleteSelection);
        AddAction("Copy", () => CaptureClipboard(move: false), CanCopySelection);
        Add("Paste", () => PasteAsync(_currentPath), () => CanCreate() && CanPasteTo(_currentPath));
        Add("OpenWorkspace", () => OpenWorkspaceAsync(WorkspaceTarget()!), () => WorkspaceTarget() is not null);
        AddAction("Workspaces", () => VaultDialogs.ManageWorkspaces(this, _workspaces), () => Browsing);
        Add("Properties", () => ShowPropertiesAsync(SingleSelected()!.Path, permissions: false), HasSelection);
        Add("Permissions", () => ShowPropertiesAsync(SingleSelected()!.Path, permissions: true), HasSelection);

        void AddFolderCommand(string name, Func<string, Task> execute, Func<ExplorerFolder, bool>? enabled = null) =>
            commands.Add(name, new ExplorerCommand(target => ExecuteCommandAsync(() => execute(((ExplorerFolder)target!).Path)),
                target => Browsing && target is ExplorerFolder { IsPlaceholder: false } folder &&
                    VaultPathUtility.IsDescendantOrSelf(_rootPath, folder.Path) && (enabled?.Invoke(folder) ?? true)));
        AddFolderCommand("TreeNewFolder", NewFolderAsync, folder => folder.CanCreate);
        AddFolderCommand("TreeImportFiles", ChooseFilesAsync, folder => folder.CanCreate);
        AddFolderCommand("TreeImportFolder", ChooseFolderAsync, folder => folder.CanCreate);
        AddFolderCommand("TreePaste", PasteAsync, folder => folder.CanCreate && CanPasteTo(folder.Path));
        AddFolderCommand("TreeOpenWorkspace", OpenWorkspaceAsync);
        AddFolderCommand("TreeProperties", path => ShowPropertiesAsync(path, permissions: false));
        AddFolderCommand("TreePermissions", path => ShowPropertiesAsync(path, permissions: true));
        AddFolderCommand("TreeJournal", path => ShowJournalAsync(path));

        foreach (var (name, key, modifier) in new (string, Key, ModifierKeys)[]
        {
            ("NewVault", Key.N, ModifierKeys.Control), ("OpenVault", Key.O, ModifierKeys.Control),
            ("FocusSearch", Key.F, ModifierKeys.Control), ("Refresh", Key.F5, ModifierKeys.None),
            ("Rename", Key.F2, ModifierKeys.None), ("Delete", Key.Delete, ModifierKeys.None), ("DeletePermanently", Key.Delete, ModifierKeys.Shift),
            ("Copy", Key.C, ModifierKeys.Control), ("Cut", Key.X, ModifierKeys.Control), ("Paste", Key.V, ModifierKeys.Control),
            ("Back", Key.Left, ModifierKeys.Alt), ("Forward", Key.Right, ModifierKeys.Alt), ("Up", Key.Up, ModifierKeys.Alt)
        })
            InputBindings.Add(new KeyBinding(commands[name], key, modifier));

        return commands;
    }

    private async Task ExecuteCommandAsync(Func<Task> execute)
    {
        long epoch = _sessionEpoch;
        CheckIdle();
        if (epoch != _sessionEpoch)
            return;
        try { await execute(); }
        catch (Exception ex)
        {
            if (epoch == _sessionEpoch)
                ExplorerDialog.Message(this, "TheVault", ExplorerDialog.DescribeError(ex), error: true);
        }
    }

    private async Task NewVaultAsync()
    {
        if (VaultDialogs.Connect(this, _toolkit, create: true) is { } session)
            await LeaveAndOpenAsync(session);
    }

    private async Task OpenVaultAsync(RecentVaultEntry? recent = null)
    {
        if (VaultDialogs.Connect(this, _toolkit, create: false, recent) is { } session)
            await LeaveAndOpenAsync(session);
    }

    /// <summary>Opens <paramref name="session"/>; the vault shown so far is backed up first when it asks for that.</summary>
    private Task LeaveAndOpenAsync(VaultSessionContext session) =>
        RunAsync(T("OpeningVault"), options => OpenSessionAsync(session, options, backUpPrevious: true));

    private async Task OpenRecentAsync()
    {
        if (VaultDialogs.ChooseRecent(this, _session?.Overview.VaultPath) is { } entry)
            await OpenVaultAsync(entry);
    }

    private void AppSettings()
    {
        if (!VaultDialogs.AppSettings(this))
            return;

        string previousLanguage = Culture.Name;
        UiLanguage.Use(UiStateStore.Instance.WpfLanguage);
        LoadIcons();
        foreach (ExplorerEntry entry in _entries)
            entry.RefreshPresentation(EntryIcon(entry.Source));
        if (previousLanguage != Culture.Name)
            RefreshLocalizedView();
    }

    private async Task VaultSettingsAsync()
    {
        VaultRetentionStatus? retention = null;
        await RunAsync(T("ReadingSettings"), async options =>
            retention = await Task.Run(() => Client.GetRetentionAsync(options.CancellationToken), options.CancellationToken));
        if (retention is null || !HasSession)
            return;
        var result = VaultDialogs.VaultSettings(this, _session!, _sessionPolicy!, retention);
        if (!HasSession || CheckIdle())
            return;
        if (result.PolicyChanged)
        {
            Lock();
            return;
        }
        if (result.UpdatedConnection is { } connection)
        {
            async Task Reopen(VaultExecutionOptions options)
            {
                var session = await VaultDialogs.LoadSessionAsync(_toolkit, connection, options.CancellationToken);
                await OpenSessionAsync(session, options);
            }
            await RunAsync(T("ReconnectingVault"), Reopen, allowCancel: false, onError: CloseSession);
        }
        else if (result.NeedsReload)
            await RunAsync(T("RefreshingVault"), options => ReloadAsync(options.CancellationToken));
    }

    private void CloseSession()
    {
        CloseTextEditor();
        CancelSizes();
        ClearFileTiming();
        // Running transfers to Windows stop, and the clipboard no longer offers this session's files.
        VirtualFileTransfer.RevokeAll();
        // Workspaces stop syncing (their files stay); a lock has already run their last round.
        _workspaces.Pause();
        // Zeroes the session's cached vault key and releases its private key.
        _session?.Client.Dispose();
        _session = null;
        _shownWarnings.Clear();
        _sessionPolicy = null;
        _deadline = null;
        _clipboard = null;
        _dragged = null;
        _directory = null;
        _rootNode = null;
        _selectedFolder = null;
        _history.Clear();
        _historyIndex = -1;
        _filterText = "";
        _searchTerm = null;
        _directoryStats = null;
        _operationStatus = "";
        Changed(nameof(FilterText));
        Changed(nameof(OperationStatus));
        _integrity = IntegrityState.Unchecked;
        _directories.Clear();
        RenderEntries([]);
        Folders.Clear();
        Breadcrumbs.Clear();
        InfoRows.Clear();
        NotifyState();
    }

    private async Task ReloadAsync(CancellationToken token)
    {
        CancelSizes();
        _integrity = IntegrityState.Unchecked;
        _directories.Clear();
        var overview = await Task.Run(() => Client.GetOverviewAsync(token), token);
        _session!.UpdateMetadata(overview, _session.SessionInfo);
        VaultDirectoryView directory = await GetDirectoryAsync(_currentPath, token);
        ResetTree();
        DisplayDirectory(directory);
        await SyncTreeAsync(_currentPath, token);
    }

    private async Task VerifyCoreAsync(CancellationToken token, bool showReport)
    {
        try
        {
            int? workers = UiStateStore.Instance.FileWorkerCount;
            VaultVerificationReport report = await Task.Run(() => Client.VerifyReportAsync(token, workers), token);
            _integrity = report.IsComplete ? IntegrityState.Verified : IntegrityState.Partial;
            if (showReport)
            {
                AcknowledgeWarnings(report.Warnings);
                ExplorerDialog.Message(this, T("IntegrityCheck"), VaultDialogs.FormatReport(report));
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _integrity = IntegrityState.Failed;
            throw;
        }
        finally { NotifyState(); }
    }

    private async Task ShowUsersAsync() => await RunAsync(T("LoadingUsers"), async options =>
    {
        var users = await Task.Run(() => Client.GetUsersAsync(options.CancellationToken), options.CancellationToken);
        VaultDialogs.Users(this, users);
    });

    /// <summary>The vault journal, filtered to <paramref name="path"/> and below when given.</summary>
    private async Task ShowJournalAsync(string? path) => await RunAsync(T("LoadingJournal"), async options =>
    {
        VaultJournalView journal = await Task.Run(() => Client.GetJournalAsync(null, options.CancellationToken), options.CancellationToken);
        VaultDialogs.Journal(this, journal, path);
    });

    private async Task UnlockAsync()
    {
        if (_lockedVault is not { } locked || VaultDialogs.Unlock(this, _toolkit, locked) is not { } session)
            return;

        await RunAsync(T("OpeningVault"), options => OpenSessionAsync(session, options), allowLocked: true);
    }

    private async Task NavigateFromHistoryAsync(int index) =>
        await RunAsync(T("OpeningFolder"), options => NavigateAsync(_history[index], options, index));

    private async Task SearchAsync()
    {
        string term = FilterText.Trim();
        await RunAsync(T("SearchingVault"), async options =>
        {
            var matches = new List<VaultEntryView>();
            var pending = new Stack<string>();
            pending.Push(_currentPath);
            CancellationToken token = options.CancellationToken;
            while (pending.TryPop(out string? path))
            {
                token.ThrowIfCancellationRequested();
                VaultDirectoryView view = await GetDirectoryAsync(path, token);
                foreach (VaultEntryView entry in view.Entries)
                {
                    if (MatchesSearch(entry.Name, term))
                        matches.Add(entry);
                    if (entry.Type == "dir" && entry.CanList)
                        pending.Push(entry.Path);
                }
            }
            CancelSizes();
            _searchTerm = term;
            RenderEntries(matches);
            NotifyState();
        });
    }

    private void SearchBoxKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && Commands["Search"].CanExecute(null))
        {
            Commands["Search"].Execute(null);
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
            FilterText = "";
    }

    private async Task NewFolderAsync(string destination)
    {
        if (VaultDialogs.NewFolder(this) is not { } name) return;
        string path = VaultPathUtility.Combine(destination, name);
        await MutateAsync(T("CreatingFolder"), options => Client.CreateDirectoryAsync(path, options));
    }

    private async Task ChooseFilesAsync(string destination)
    {
        OpenFileDialog dialog = new() { Title = T("ImportFilesToVault"), Multiselect = true };
        if (ShowWpfFileDialog(dialog))
            await ImportAsync(dialog.FileNames, destination);
    }

    private async Task ChooseFolderAsync(string destination)
    {
        OpenFolderDialog dialog = new() { Title = T("ImportFolderToVault") };
        if (ShowWpfFileDialog(dialog))
            await ImportAsync([dialog.FolderName], destination);
    }

    private bool ShowWpfFileDialog(CommonDialog dialog)
    {
        if (CheckIdle()) return false;
        long epoch = _sessionEpoch;
        _dialogOpen = true;
        try { return dialog.ShowDialog(this) == true && epoch == _sessionEpoch && !CheckIdle(); }
        finally { FinishDialog(); }
    }

    private async Task ImportAsync(IReadOnlyList<string> paths, string destination) =>
        await MutateAsync(T("EncryptingImport"), options => Client.ImportManyAsync(paths, destination, options),
            FileOperationKind.Encrypt);

    private async Task ExportAsync()
    {
        var items = SelectedEntries();
        List<VaultExportRequest> requests = new();
        if (items.Count == 1)
        {
            SaveFileDialog dialog = new() { Title = T("ExportDecryptedFile"), FileName = SafeFileName(items[0].Source.Name), OverwritePrompt = true };
            if (!ShowWpfFileDialog(dialog)) return;
            requests.Add(new VaultExportRequest(items[0].Path, dialog.FileName));
        }
        else
        {
            OpenFolderDialog dialog = new() { Title = T("ExportDestination") };
            if (!ShowWpfFileDialog(dialog)) return;
            HashSet<string> outputNames = new(StringComparer.OrdinalIgnoreCase);
            foreach (ExplorerEntry item in items)
            {
                string path = Path.Combine(dialog.FolderName, SafeFileName(item.Source.Name));
                if (!outputNames.Add(path))
                    throw new InvalidOperationException(T("DuplicateExportNames"));
                requests.Add(new VaultExportRequest(item.Path, path));
            }
            if (requests.Any(request => File.Exists(request.OutputPath)) &&
                !ExplorerDialog.Message(this, T("ExportFiles"), T("OverwriteExportConfirm"), T("YesOverwrite"), warning: true))
                return;
        }
        await RunAsync(T("DecryptingExport"), options =>
            Task.Run(() => Client.ExportManyAsync(requests, options), options.CancellationToken), fileOperation: FileOperationKind.Decrypt);
    }

    internal static string SafeFileName(string name) =>
        WindowsNameValidator.TryValidateName(name, out _) ? name.Trim() : "TheVault-Datei";

    private async Task OpenItemAsync()
    {
        ExplorerEntry entry = SingleSelected()!;
        if (entry.IsDirectory)
            await RunAsync(T("OpeningFolder"), options => NavigateAsync(entry.Path, options));
        else
            await OpenExternalAsync(entry, usePicker: false);
    }

    /// <summary>An admin vouches for the content of the selected files that no valid signature covers.</summary>
    private async Task ConfirmContentAsync()
    {
        List<ExplorerEntry> unverified = SelectedEntries().Where(entry => entry.IsUnverified).ToList();
        if (unverified.Count == 0 || !ExplorerDialog.Message(this, T("ConfirmContentAction"),
                T("ConfirmContentQuestion", unverified.Count == 1 ? unverified[0].DisplayName : T("SelectedItemsMenu", unverified.Count)),
                T("ConfirmContentAction"), warning: true))
            return;
        VaultSignatureResult total = new(0, 0, 0, 0);
        await MutateAsync(T("ConfirmingContent"), async options =>
        {
            foreach (ExplorerEntry entry in unverified)
            {
                VaultSignatureResult result = await Client.ConfirmContentAsync(entry.Path, options);
                total = new VaultSignatureResult(0, total.Contents + result.Contents, total.Versions + result.Versions, total.Mismatches + result.Mismatches);
            }
        });
        if (total.Mismatches > 0)
            ExplorerDialog.Message(this, T("ConfirmContentAction"), T("ConfirmContentMismatch", total.Mismatches), warning: true);
    }

    private async Task RunPathActionAsync(PathOperationMode mode)
    {
        ExplorerEntry entry = SingleSelected()!;
        if (VaultDialogs.Destination(this, mode, entry.Path) is not { } target)
            return;
        await MutateAsync(T(mode == PathOperationMode.Copy ? "CopyingItems" : "RefreshingVault"), options => mode == PathOperationMode.Copy
            ? Client.CopyAsync(entry.Path, target, options)
            : Client.MoveAsync(entry.Path, target, options));
    }

    /// <summary>Moves the selection to the trash, or deletes it for good (Shift+Del, or a vault without trash).</summary>
    private async Task DeleteAsync(bool permanent)
    {
        var items = SelectedEntries();
        permanent |= _session!.Overview.TrashDays == 0;
        if (permanent)
        {
            string message = items.Count == 1
                ? T("DeleteSingleConfirm", items[0].DisplayName)
                : T("DeleteManyConfirm", items.Count);
            if (!ExplorerDialog.Message(this, T("DeleteItems"), message, T("PermanentDelete"), warning: true))
                return;
        }
        else
        {
            string message = items.Count == 1
                ? T("TrashSingleConfirm", items[0].DisplayName, _session.Overview.TrashDays)
                : T("TrashManyConfirm", items.Count, _session.Overview.TrashDays);
            if (!ExplorerDialog.Message(this, T("MoveToTrash"), message, T("MoveToTrash")))
                return;
        }

        await MutateAsync(T("DeletingItems"), async options =>
        {
            foreach (ExplorerEntry entry in items)
            {
                if (permanent)
                    await Client.DeletePermanentlyAsync(entry.Path, options);
                else
                    await Client.DeleteAsync(entry.Path, options);
            }
        });
    }

    private async Task ShowTrashAsync()
    {
        IReadOnlyList<VaultTrashEntry>? entries = null;
        await RunAsync(T("ReadingTrash"), async options =>
            entries = await Task.Run(() => Client.GetTrashAsync(options.CancellationToken), options.CancellationToken));
        if (entries is null || !HasSession)
            return;
        VaultSessionContext session = _session!;
        bool isOwner = string.Equals(session.Overview.ActorId, session.Overview.OwnerId, StringComparison.OrdinalIgnoreCase);
        if (VaultDialogs.Trash(this, Client, entries, isOwner, session.Overview.TrashDays, _currentPath) && HasSession && !CheckIdle())
            await RunAsync(T("RefreshingVault"), options => ReloadAsync(options.CancellationToken));
    }

    private async Task ShowVersionsAsync()
    {
        ExplorerEntry entry = SingleSelected()!;
        VaultFileHistoryView? history = null;
        await RunAsync(T("ReadingVersions"), async options =>
            history = await Task.Run(() => Client.GetHistoryAsync(entry.Path, options.CancellationToken), options.CancellationToken));
        if (history is null || !HasSession)
            return;
        VaultSessionContext origin = _session!;
        // Opening runs while the versions dialog is up, inside the dialog's own busy state.
        Task OpenVersion(int version, CancellationToken token) => _externalDocuments.OpenAsync(origin, entry, usePicker: false,
            new VaultExecutionOptions { CancellationToken = token }, () => { }, version);
        if (VaultDialogs.Versions(this, Client, history, entry.Source.CanWrite, entry.Source.CanDelete, OpenVersion) && HasSession && !CheckIdle())
            await RunAsync(T("RefreshingVault"), options => ReloadAsync(options.CancellationToken));
    }

    private async Task ShowPropertiesAsync(string path, bool permissions)
    {
        VaultNodeDetails? details = null;
        await RunAsync(T("ReadingProperties"), async options =>
            details = await Task.Run(() => Client.GetNodeDetailsAsync(path, options.CancellationToken), options.CancellationToken));
        if (details is not null && VaultDialogs.Properties(this, Client, details, permissions))
            await RunAsync(T("RefreshingPermissions"), options => ReloadAsync(options.CancellationToken));
    }

    private static bool CanCopy(ExplorerEntry item) => item.IsDirectory ? item.Source.CanList : item.Source.CanRead;

    private void CaptureClipboard(bool move)
    {
        var entries = SelectedEntries();
        _clipboard = new ClipboardEntries(_session!, entries, move);
        if (!move)
        {
            // A copy can also be pasted in Explorer. Cut stays inside the vault: pasting a cut elsewhere
            // would have to delete vault files.
            try
            {
                VirtualFileTransfer.SetClipboard(new VirtualFileDataObject(Client, entries.Select(entry => entry.Source).ToList(),
                    null, VirtualFileTransfer.Token));
            }
            catch (COMException) { }
        }
        UpdateProgress(T(move ? "ClipboardMove" : "ClipboardCopy", _clipboard.Items.Count), null);
        CommandManager.InvalidateRequerySuggested();
    }

    private async Task PasteAsync(string destination)
    {
        if (WindowsClipboardFiles() is { } files)
        {
            await ImportAsync(files, destination);
            return;
        }
        ClipboardEntries clipboard = _clipboard!;
        await TransferAsync(clipboard, destination);
    }

    private bool CanPasteTo(string destination) => WindowsClipboardFiles() is not null || _clipboard is { } clipboard &&
        ReferenceEquals(clipboard.Origin, _session) && IsTransferDestination(clipboard, destination);

    /// <summary>Files copied in Explorer (or another program) since the last copy in the vault; pasting them
    /// imports them. <c>null</c> while the clipboard holds the vault's own copy or no files.</summary>
    private static string[]? WindowsClipboardFiles()
    {
        if (VirtualFileTransfer.OwnsClipboard)
            return null;
        try
        {
            if (Clipboard.ContainsFileDropList() && Clipboard.GetFileDropList() is { Count: > 0 } list)
                return list.Cast<string>().ToArray();
        }
        catch (Exception ex) when (ex is COMException or ExternalException) { }
        return null;
    }

    private static bool IsTransferDestination(ClipboardEntries clipboard, string target) =>
        !clipboard.Items.Any(entry => VaultPathUtility.IsDescendantOrSelf(entry.Path, target) ||
            string.Equals(VaultPathUtility.GetParent(entry.Path), target, StringComparison.Ordinal));

    private async Task TransferAsync(ClipboardEntries clipboard, string target)
    {
        if (!ReferenceEquals(_session, clipboard.Origin))
            return;
        if (!IsTransferDestination(clipboard, target))
            throw new InvalidOperationException(T("ChooseOtherDestination"));

        await MutateAsync(clipboard.Move ? T("MovingItems") : T("CopyingItems"), async options =>
        {
            if (!clipboard.Move)
            {
                await Client.CopyManyAsync(clipboard.Items.Select(entry =>
                    new VaultCopyRequest(entry.Path, VaultPathUtility.Combine(target, entry.Source.Name))).ToArray(), options);
                return;
            }

            foreach (ExplorerEntry entry in clipboard.Items)
            {
                string path = VaultPathUtility.Combine(target, entry.Source.Name);
                await Client.MoveAsync(entry.Path, path, options);
            }
            if (ReferenceEquals(_clipboard, clipboard))
                _clipboard = null;
        });
    }

    internal async Task MutateAsync(string status, Func<VaultExecutionOptions, Task> work,
        FileOperationKind fileOperation = FileOperationKind.None, Window? errorOwner = null)
    {
        _integrity = IntegrityState.Unchecked;
        await RunAsync(status, async options =>
        {
            CancelSizes();
            _directories.Clear();
            try
            {
                await Task.Run(() => work(options), options.CancellationToken);
                if (fileOperation != FileOperationKind.None)
                    FinishFileTiming(FileOperationResult.Completed);
            }
            catch
            {
                try { if (HasSession && !CheckIdle()) await ReloadAsync(CancellationToken.None); }
                catch { _directories.Clear(); }
                throw;
            }
            if (HasSession && !CheckIdle())
                await ReloadAsync(CancellationToken.None);
        }, fileOperation: fileOperation, errorOwner: errorOwner);
    }

    private void OpenDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton == MouseButton.Left && IsItemTarget(e.OriginalSource as DependencyObject) &&
            Commands["OpenItem"].CanExecute(null))
            Commands["OpenItem"].Execute(null);
    }

    private void TrackDragStart(object sender, MouseButtonEventArgs e) =>
        _dragStart = IsItemTarget(e.OriginalSource as DependencyObject) ? e.GetPosition(this) : null;

    private void StartEntryDrag(object sender, MouseEventArgs e)
    {
        if (_dragStart is not Point start || e.LeftButton != MouseButtonState.Pressed || !Browsing)
            return;
        Point current = e.GetPosition(this);
        if (Math.Abs(current.X - start.X) < SystemParameters.MinimumHorizontalDragDistance &&
            Math.Abs(current.Y - start.Y) < SystemParameters.MinimumVerticalDragDistance)
            return;
        _dragStart = null;
        var entries = SelectedEntries();
        if (entries.Count > 0 && entries.All(CanCopy))
        {
            _dragged = new ClipboardEntries(_session!, entries, false);
            try
            {
                // Inside the vault the drag moves or copies entries; dropped on Explorer or the desktop it
                // hands the files over as virtual files, decrypted only into the stream Windows reads.
                var data = new VirtualFileDataObject(Client, entries.Select(entry => entry.Source).ToList(), VaultDragFormat,
                    VirtualFileTransfer.Token);
                VirtualFileTransfer.DoDragDrop(data,
                    entries.All(entry => entry.Source.CanDelete) ? DragDropEffects.Copy | DragDropEffects.Move : DragDropEffects.Copy);
            }
            finally { _dragged = null; }
        }
    }

    private static bool IsItemTarget(DependencyObject? element)
    {
        while (element is Visual)
        {
            if (element is DataGridRow or ListBoxItem) return true;
            if (element is ScrollBar or DataGridColumnHeader) return false;
            element = VisualTreeHelper.GetParent(element);
        }
        return false;
    }

    private string? DropTarget(DependencyObject? element)
    {
        while (element is Visual)
        {
            if (element is DataGridRow { DataContext: ExplorerEntry { IsDirectory: true } fileRow }) return fileRow.Path;
            if (element is ListBoxItem { DataContext: ExplorerEntry { IsDirectory: true } tile }) return tile.Path;
            if (element is TreeViewItem { DataContext: ExplorerFolder { IsPlaceholder: false } folder }) return folder.Path;
            element = VisualTreeHelper.GetParent(element);
        }
        return _directory?.CanCreate == true && _searchTerm is null ? _currentPath : null;
    }

    private void OnDragOver(object sender, DragEventArgs e)
    {
        e.Effects = DragDropEffects.None;
        if (Browsing && DropTarget(e.OriginalSource as DependencyObject) is not null)
        {
            if (e.Data.GetDataPresent(DataFormats.FileDrop)) e.Effects = DragDropEffects.Copy;
            else if (_dragged is not null && e.Data.GetDataPresent(VaultDragFormat))
                e.Effects = e.KeyStates.HasFlag(DragDropKeyStates.ShiftKey) && e.AllowedEffects.HasFlag(DragDropEffects.Move)
                    ? DragDropEffects.Move : DragDropEffects.Copy;
        }
        e.Handled = true;
    }

    private async void OnDrop(object sender, DragEventArgs e)
    {
        if (!Browsing || DropTarget(e.OriginalSource as DependencyObject) is not { } destination)
            return;
        e.Handled = true;
        if (e.Data.GetData(DataFormats.FileDrop) is string[] { Length: > 0 } paths)
            await ExecuteCommandAsync(() => ImportAsync(paths, destination));
        else if (_dragged is { } clipboard && e.Data.GetDataPresent(VaultDragFormat))
        {
            bool move = e.KeyStates.HasFlag(DragDropKeyStates.ShiftKey) && e.AllowedEffects.HasFlag(DragDropEffects.Move);
            await ExecuteCommandAsync(() => TransferAsync(clipboard with { Move = move }, destination));
        }
    }

    private async Task OpenExternalAsync(ExplorerEntry entry, bool usePicker)
    {
        VaultSessionContext origin = _session!;
        await RunAsync(T("DecryptingToOpen"), options =>
            _externalDocuments.OpenAsync(origin, entry, usePicker, options, () => FinishFileTiming(FileOperationResult.Completed)),
            fileOperation: FileOperationKind.Decrypt);
    }

    internal bool CanReviewExternalEdits => Browsing;
    internal bool IsCurrentSession(string vaultId, string actorId) => !CheckIdle() && _session is { } session
        && session.Overview.VaultId == vaultId && session.SessionInfo.ActorId == actorId;

    internal async Task<bool> ReimportExternalAsync(string vaultId, string actorId, ExplorerEntry entry, string localPath)
    {
        if (!IsCurrentSession(vaultId, actorId) || !Ready)
            return false;
        bool saved = false;
        await MutateAsync(T("EncryptingEdits"), async options =>
        {
            await Client.WriteFromFileAsync(entry.Path, localPath, options);
            saved = true;
        }, FileOperationKind.Encrypt);
        return saved;
    }

    private sealed record ClipboardEntries(VaultSessionContext Origin, IReadOnlyList<ExplorerEntry> Items, bool Move);
}
