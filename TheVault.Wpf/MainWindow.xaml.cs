using System.Collections;
using System.Diagnostics;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Windows.Data;
using System.Windows.Interop;
using System.Windows.Threading;

namespace TheVault.Wpf;

public partial class MainWindow : Window, INotifyPropertyChanged
{
    private readonly IVaultToolkit _toolkit;
    private readonly List<ExplorerEntry> _entries = new();
    private readonly Dictionary<string, VaultDirectoryView> _directories = new(StringComparer.Ordinal);
    private readonly Dictionary<string, ImageSource> _customIcons = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<string> _history = new();
    private readonly DispatcherTimer _idleTimer = new(DispatcherPriority.Input) { Interval = TimeSpan.FromSeconds(1) };
    private readonly DispatcherTimer _backupStatusTimer = new(DispatcherPriority.Background) { Interval = TimeSpan.FromMinutes(1) };
    private readonly DispatcherTimer _fileTimer = new() { Interval = TimeSpan.FromMilliseconds(500) };
    private readonly ExternalDocuments _externalDocuments;
    private VaultSessionContext? _session;
    private VaultDirectoryView? _directory;
    private ExplorerFolder? _rootNode;
    private ExplorerFolder? _selectedFolder;
    private CancellationTokenSource? _running;
    private CancellationTokenSource? _sizeRequest;
    private int _historyIndex = -1;
    private string _rootPath = "/";
    private string _currentPath = "/";
    private string _filterText = "";
    private string _operationStatus = "";
    private string? _searchTerm;
    private VaultDirectoryStats? _directoryStats;
    private bool _restoringTree;
    private bool _changingView;
    private bool _dialogOpen;
    private bool _closed;
    private bool _allowCancel;
    private double? _progress;
    private FileOperationTiming? _fileTiming;
    private IntegrityState _integrity;
    private LayoutMode _layout;

    public MainWindow() : this(new VaultToolkit())
    {
    }

    internal MainWindow(IVaultToolkit toolkit)
    {
        _toolkit = toolkit;
        _externalDocuments = new ExternalDocuments(this);
        EntriesView = CollectionViewSource.GetDefaultView(_entries);
        EntriesView.Culture = Culture;
        EntriesView.Filter = item => item is ExplorerEntry entry &&
            (_searchTerm is not null || MatchesSearch(entry.DisplayName, FilterText.Trim()));
        EntriesView.SortDescriptions.Add(new SortDescription(nameof(ExplorerEntry.IsDirectory), ListSortDirection.Descending));
        EntriesView.SortDescriptions.Add(new SortDescription(nameof(ExplorerEntry.DisplayName), ListSortDirection.Ascending));
        Commands = CreateCommands();

        InitializeComponent();
        // The data grid has its own Ctrl+C binding (copy cell text) that swallows the key even when it is
        // off; route it to the vault copy, which also offers the files to Windows.
        DetailsList.CommandBindings.Add(new CommandBinding(ApplicationCommands.Copy,
            (_, e) => { if (Commands["Copy"].CanExecute(null)) Commands["Copy"].Execute(null); e.Handled = true; },
            (_, e) => { e.CanExecute = Commands["Copy"].CanExecute(null); e.Handled = true; }));
        MaximizedWindowBounds.Attach(this);
        SetBinding(LanguageProperty, new Binding(nameof(UiLanguage.Language)) { Source = UiLanguage.Instance });
        DataContext = this;
        LoadIcons();
        SetLayout(UiStateStore.Instance.EntryListViewMode, persist: false);
        PreviewMouseMove += RecordInput;
        PreviewKeyDown += RecordInput;
        PreviewMouseDown += RecordInput;
        PreviewMouseWheel += RecordInput;
        PreviewTextInput += RecordInput;
        SourceInitialized += (_, _) => StartSessionMonitoring();
        Activated += (_, _) => CheckIdle();
        _idleTimer.Tick += (_, _) =>
        {
            // While a workspace is open the user works in other programs: input anywhere counts as activity.
            if (_workspaces.HasActive && SystemInput.SinceLastInput < TimeSpan.FromSeconds(1.5))
                _deadline?.RecordActivity();
            CheckIdle();
        };
        _idleTimer.Start();
        _backupStatusTimer.Tick += (_, _) => NotifyBackupStatus();
        _backupStatusTimer.Start();
        _fileTimer.Tick += (_, _) => Changed(nameof(FileTimingText));
        Loaded += (_, _) =>
        {
            RestoreWindowLayout();
            Dispatcher.BeginInvoke(ReportLeftoverCopies, DispatcherPriority.ApplicationIdle);
            Dispatcher.BeginInvoke(ReportStoredWorkspaces, DispatcherPriority.ApplicationIdle);
        };
        VaultWarnings.Raised += OnVaultWarning;
        ThemeManager.Changed += ThemeChanged;
        InitializeWorkspaces();
    }

    /// <summary>Decrypted working copies an earlier run left in %TEMP% (crash, exit with unsaved edits).</summary>
    private void ReportLeftoverCopies()
    {
        IReadOnlyList<string> folders;
        try { folders = ExternalDocuments.FindLeftoverFolders(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return; }
        if (folders.Count == 0 || _closed)
            return;

        var dialog = new ExplorerDialog(T("LeftoverCopies"), "Info", T("WipeLeftoverCopies"), cancel: T("Later"), destructive: true);
        IEnumerable<string> files = folders.SelectMany(folder =>
            Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).Where(file => !file.EndsWith(".inuse", StringComparison.Ordinal)));
        dialog.Body.Children.Add(new TextBox
        {
            Text = T("LeftoverCopiesText", Environment.NewLine, string.Join(Environment.NewLine, files)),
            IsReadOnly = true, TextWrapping = TextWrapping.Wrap, BorderThickness = new Thickness(0),
            Background = Brushes.Transparent, MaxHeight = 260, VerticalScrollBarVisibility = ScrollBarVisibility.Auto
        });
        var actions = new WrapPanel();
        dialog.Body.Children.Add(actions);
        dialog.Action(actions, T("OpenFolder"), () =>
        {
            foreach (string folder in folders.Take(5))
                Process.Start(new ProcessStartInfo("explorer.exe") { ArgumentList = { folder }, UseShellExecute = false })?.Dispose();
            return Task.CompletedTask;
        });
        dialog.AcceptAsync = async () =>
        {
            await Task.Run(() =>
            {
                foreach (string folder in folders)
                    ExternalDocuments.WipeLeftoverFolder(folder);
            });
            return true;
        };
        ExplorerDialog.Show(this, dialog, allowLocked: true);
    }

    // Security warnings raised by the core (ignored anchor, nonce bound, discarded journal tail). They
    // arrive on worker threads, are queued, and are shown once per session when no operation or dialog
    // is running, so they never interrupt a write.
    private readonly Queue<string> _pendingWarnings = new();
    private readonly HashSet<string> _shownWarnings = new(StringComparer.Ordinal);
    private bool _showingWarnings;

    private void OnVaultWarning(string message) =>
        Dispatcher.BeginInvoke(() =>
        {
            if (_closed || !_shownWarnings.Add(message))
                return;
            _pendingWarnings.Enqueue(message);
            ShowPendingWarnings();
        });

    /// <summary>Warnings a report dialog already showed are not shown again as a separate message.</summary>
    internal void AcknowledgeWarnings(IEnumerable<string> warnings)
    {
        HashSet<string> seen = new(warnings, StringComparer.Ordinal);
        if (seen.Count == 0)
            return;
        _shownWarnings.UnionWith(seen);
        string[] remaining = _pendingWarnings.Where(message => !seen.Contains(message)).ToArray();
        _pendingWarnings.Clear();
        foreach (string message in remaining)
            _pendingWarnings.Enqueue(message);
    }

    private void ShowPendingWarnings()
    {
        if (_showingWarnings || _closed || _running is not null || _dialogOpen || IsLocked)
            return;
        _showingWarnings = true;
        try
        {
            while (_pendingWarnings.TryDequeue(out string? message))
                ExplorerDialog.Message(this, T("SecurityWarning"), message, warning: true);
            ShowWorkspaceQuestions();
        }
        finally { _showingWarnings = false; }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    public IReadOnlyDictionary<string, ICommand> Commands { get; }
    public ICollectionView EntriesView { get; }
    public ObservableCollection<ExplorerFolder> Folders { get; } = new();
    public ObservableCollection<ExplorerBreadcrumb> Breadcrumbs { get; } = new();
    public ObservableCollection<ExplorerInfo> InfoRows { get; } = new();
    public bool HasSession => _session is not null && !IsLocked;
    /// <summary>The trash button in the status bar: shown while the trash holds something the user may see.</summary>
    public bool HasTrash => HasSession && _session!.Overview.TrashCount > 0;
    public string TrashStatus => HasTrash ? T("TrashStatus", _session!.Overview.TrashCount) : "";
    public bool IsLocked => _lockedVault is not null;
    public bool ShowWelcome => _session is null && !IsLocked;
    public bool ShowEmptyFolder => HasSession && _directory is not null && EntriesView.IsEmpty;
    public string EmptyFolderText => _searchTerm is not null || FilterText.Length != 0 ? T("NoMatchingItems") : T("EmptyFolder");
    public string WindowTitle => $"TheVault {VaultVersion.Display} · {TitleDetail}";
    public string TitleDetail => HasSession ? $"{_session!.Overview.Name ?? Path.GetFileName(_session.Overview.VaultPath)}  /  {_currentPath.TrimStart('/')}" : VaultStatus;
    public string ListingTitle => _searchTerm is not null ? T("SearchResults", _searchTerm) : FolderDisplayName(_currentPath);
    public string VaultStatus => IsLocked ? T("VaultLocked") : _session is null ? T("NoVault") : T("VaultOpened", _session.Overview.Version);
    public ImageSource StatusIcon => IconResource(!HasSession ? "Lock" : _integrity switch
    {
        IntegrityState.Verified => "Shield",
        IntegrityState.Partial or IntegrityState.Failed => "Warning",
        _ => "Unlock"
    });
    public string SecurityStatus => !HasSession ? VaultStatus : _integrity switch
    {
        IntegrityState.Verified => T("IntegrityVerified"),
        IntegrityState.Partial => T("IntegrityPartial"),
        IntegrityState.Failed => T("IntegrityFailed"),
        _ => T("VerificationPending")
    };
    public Brush SecurityBackground => ResourceBrush(_integrity == IntegrityState.Verified && HasSession ? "SuccessWash"
        : _integrity is IntegrityState.Partial or IntegrityState.Failed && HasSession ? "WarningWash" : "HeaderBrush");
    public Brush SecurityForeground => ResourceBrush(_integrity == IntegrityState.Verified && HasSession ? "SuccessBrush"
        : _integrity is IntegrityState.Partial or IntegrityState.Failed && HasSession ? "WarningBrush" : "MutedBrush");
    public bool CanCancel => _running is not null && _allowCancel;
    public bool ShowOperationProgress => _running is not null && (_operationStatus.Length > 0 || _fileTiming is { Result: null });
    public bool HasFileTiming => _fileTiming is not null;
    public string? FileTimingTitle => _fileTiming?.Title;
    public string? FileTimingText => _fileTiming?.TimeText;
    public string? FilePercentText => _fileTiming is { Result: null, Percentage: { } percent } ? (percent / 100).ToString("P0", Culture) : null;
    public ImageSource FileTimingIcon => IconResource(_fileTiming?.Kind == FileOperationKind.Decrypt ? "Unlock" : "Lock");
    public double ProgressValue => _progress ?? 0;
    public bool ProgressIndeterminate => _progress is null;
    public string OperationStatus => _operationStatus;
    public string ItemStatus
    {
        get
        {
            if (!HasSession)
                return T("Ready");

            var selected = SelectedEntries();
            if (selected.Count > 0)
            {
                string count = T("SelectedCount", selected.Count);
                return selected.All(entry => entry.Size.HasValue) ? $"{count} · {ExplorerEntry.FormatBytes(selected.Sum(entry => entry.Size.GetValueOrDefault()))}" : count;
            }

            string total = T("ItemCount", EntriesView.Cast<ExplorerEntry>().Count());
            return _directoryStats is { } stats && _searchTerm is null
                ? T("TreeSize", total, stats.ItemCount, ExplorerEntry.FormatBytes(stats.TotalSize))
                : total;
        }
    }

    public string FilterText
    {
        get => _filterText;
        set
        {
            _filterText = value ?? "";
            if (_searchTerm is not null && !string.Equals(_searchTerm, _filterText.Trim(), StringComparison.Ordinal))
            {
                _searchTerm = null;
                if (_directory is not null)
                {
                    RenderEntries(_directory.Entries);
                    _ = LoadSizesAsync(_directory);
                }
            }
            EntriesView.Refresh();
            Changed();
            Changed(nameof(ListingTitle));
            UpdateSelection();
        }
    }

    private bool Ready => !_closed && _running is null && !IsLocked && !_dialogOpen && _deadline?.IsExpired != true;
    private bool Browsing => Ready && HasSession && _directory is not null;
    private IVaultClient Client => _deadline?.IsExpired != true && _session is { } session
        ? session.Client
        : throw new OperationCanceledException(T("VaultLocked"));

    private void Changed([CallerMemberName] string? propertyName = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));

    private ImageSource IconResource(string name) => (ImageSource)FindResource(name + "Icon");

    /// <summary>Colors and icons picked in code (status, list icons) are re-read after the theme changed;
    /// everything declared with DynamicResource follows by itself.</summary>
    private void ThemeChanged()
    {
        foreach (ExplorerEntry entry in _entries)
            entry.RefreshPresentation(EntryIcon(entry.Source));
        Changed(nameof(StatusIcon));
        Changed(nameof(SecurityBackground));
        Changed(nameof(SecurityForeground));
        Changed(nameof(FileTimingIcon));
    }
    private Brush ResourceBrush(string name) => (Brush)FindResource(name);

    private void NotifyState()
    {
        foreach (string property in new[] { nameof(HasSession), nameof(ShowWelcome), nameof(IsLocked), nameof(ShowEmptyFolder),
            nameof(WindowTitle), nameof(TitleDetail), nameof(ListingTitle), nameof(VaultStatus), nameof(StatusIcon), nameof(SecurityStatus),
            nameof(SecurityBackground), nameof(SecurityForeground), nameof(CanCancel), nameof(ShowOperationProgress), nameof(ItemStatus),
            nameof(HasTrash), nameof(TrashStatus), nameof(HasBackupStatus), nameof(BackupStatus), nameof(BackupOverdueWarning) })
            Changed(property);

        CommandManager.InvalidateRequerySuggested();
    }

    internal async Task RunAsync(string status, Func<VaultExecutionOptions, Task> work, bool allowCancel = true,
        Action? onError = null, FileOperationKind fileOperation = FileOperationKind.None, bool allowLocked = false, Window? errorOwner = null)
    {
        if (_running is not null || _closed || (CheckIdle() && !allowLocked))
            return;

        long epoch = _sessionEpoch;

        using CancellationTokenSource cancellation = new();
        _running = cancellation;
        _allowCancel = allowCancel;
        bool timed = fileOperation != FileOperationKind.None;
        if (timed)
        {
            _fileTiming = new FileOperationTiming(fileOperation, status);
            _fileTimer.Start();
            NotifyFileTiming();
        }
        UpdateProgress(timed ? "" : status, null);
        NotifyState();
        var options = new VaultExecutionOptions
        {
            CancellationToken = cancellation.Token,
            MaxDegreeOfParallelism = UiStateStore.Instance.FileWorkerCount,
            Progress = new Progress<VaultOperationProgress>(progress =>
            {
                if (!ReferenceEquals(_running, cancellation) || epoch != _sessionEpoch) return;
                if (!timed)
                    UpdateProgress(progress.Status == "Saving index" ? T("SavingVaultIndex") : status, progress.Percentage);
                else if (_fileTiming is { Result: null } timing)
                {
                    timing.Observe(progress);
                    UpdateProgress(progress.Status == "Saving index" ? T("SavingVaultIndex") : "", timing.Percentage);
                    NotifyFileTiming();
                }
            })
        };
        try
        {
            VaultUnverifiedContentException? unverified = null;
            try
            {
                await work(options);
            }
            catch (VaultUnverifiedContentException ex) when (!options.AllowUnverifiedContent && epoch == _sessionEpoch)
            {
                unverified = ex;
            }
            if (unverified is not null)
            {
                // Content no valid signature covers: the user decides whether to trust it this once.
                if (!ConfirmUnverifiedContent(errorOwner is { IsVisible: true } ? errorOwner : this, status, unverified))
                {
                    if (timed) FinishFileTiming(FileOperationResult.Canceled);
                    UpdateProgress(T("OperationCanceled"), null);
                    return;
                }
                options = new VaultExecutionOptions
                {
                    CancellationToken = options.CancellationToken,
                    MaxDegreeOfParallelism = options.MaxDegreeOfParallelism,
                    Progress = options.Progress,
                    AllowUnverifiedContent = true
                };
                await work(options);
            }
            CheckIdle();
            if (epoch != _sessionEpoch) return;
            if (timed) FinishFileTiming(FileOperationResult.Completed);
            UpdateProgress("", null);
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested || epoch != _sessionEpoch)
        {
            if (epoch != _sessionEpoch) return;
            if (timed) FinishFileTiming(FileOperationResult.Canceled);
            UpdateProgress(timed && _fileTiming?.Result == FileOperationResult.Canceled ? "" : T("OperationCanceled"), null);
        }
        catch (Exception ex)
        {
            if (epoch != _sessionEpoch) return;
            if (timed) FinishFileTiming(FileOperationResult.Failed);
            onError?.Invoke();
            UpdateProgress(timed && _fileTiming?.Result == FileOperationResult.Failed ? "" : T("OperationFailed"), null);
            ExplorerDialog.Message(errorOwner is { IsVisible: true } ? errorOwner : this, status, ExplorerDialog.DescribeError(ex), error: true);
        }
        finally
        {
            _running = null;
            NotifyState();
            _externalDocuments.Resume();
            ShowPendingWarnings();
        }
    }

    /// <summary>Asks whether to use content that no valid signature covers anyway.</summary>
    private static bool ConfirmUnverifiedContent(Window owner, string title, VaultUnverifiedContentException unverified) =>
        ExplorerDialog.Message(owner, title,
            T(unverified.Status == VaultContentStatus.Unsigned ? "UnverifiedContentUnsigned" : "UnverifiedContentInvalid", unverified.Path),
            T("UseAnyway"), warning: true);

    private void FinishFileTiming(FileOperationResult result)
    {
        if (_fileTiming is not { Result: null } timing) return;
        timing.Finish(result);
        _fileTimer.Stop();
        UpdateProgress("", null);
        NotifyFileTiming();
    }

    private void ClearFileTiming()
    {
        _fileTimer.Stop();
        _fileTiming = null;
        NotifyFileTiming();
    }

    private void NotifyFileTiming()
    {
        Changed(nameof(HasFileTiming));
        Changed(nameof(FileTimingTitle));
        Changed(nameof(FileTimingText));
        Changed(nameof(FileTimingIcon));
        Changed(nameof(FilePercentText));
    }

    internal bool ShowDialog(ExplorerDialog dialog, bool allowLocked = false)
    {
        if (CheckIdle() && !allowLocked)
            return false;

        bool wasDialogOpen = _dialogOpen;
        _dialogOpen = true;
        long epoch = _sessionEpoch;
        _sessionDialogs.Add(dialog);
        dialog.PreviewMouseMove += RecordInput;
        dialog.PreviewMouseDown += RecordInput;
        dialog.PreviewMouseWheel += RecordInput;
        dialog.PreviewKeyDown += RecordInput;
        dialog.PreviewTextInput += RecordInput;
        dialog.CanSubmit = () => epoch == _sessionEpoch && (!CheckIdle() || allowLocked);
        try { return dialog.ShowDialog() == true && epoch == _sessionEpoch && (!CheckIdle() || allowLocked); }
        finally
        {
            _sessionDialogs.Remove(dialog);
            dialog.CanSubmit = null;
            dialog.PreviewMouseMove -= RecordInput;
            dialog.PreviewMouseDown -= RecordInput;
            dialog.PreviewMouseWheel -= RecordInput;
            dialog.PreviewKeyDown -= RecordInput;
            dialog.PreviewTextInput -= RecordInput;
            _dialogOpen = wasDialogOpen;
            if (!wasDialogOpen) FinishDialog();
        }
    }

    private void FinishDialog()
    {
        _dialogOpen = false;
        CommandManager.InvalidateRequerySuggested();
        _externalDocuments.Resume();
        Dispatcher.BeginInvoke(ShowPendingWarnings);
    }

    private void UpdateProgress(string text, double? progress)
    {
        _operationStatus = text;
        _progress = progress;
        Changed(nameof(OperationStatus));
        Changed(nameof(ProgressValue));
        Changed(nameof(ProgressIndeterminate));
        Changed(nameof(ShowOperationProgress));
    }

    private async Task OpenSessionAsync(VaultSessionContext session, VaultExecutionOptions options, bool backUpPrevious = false)
    {
        try
        {
            await OpenSessionCoreAsync(session, options, backUpPrevious);
        }
        finally
        {
            // A session that was not installed (superseded, canceled, failed) releases its cached keys.
            if (!ReferenceEquals(_session?.Client, session.Client))
                session.Client.Dispose();
        }
    }

    private async Task OpenSessionCoreAsync(VaultSessionContext session, VaultExecutionOptions options, bool backUpPrevious)
    {
        CancellationToken token = options.CancellationToken;
        long epoch = _sessionEpoch;
        long authenticatedAt = TimeProvider.System.GetTimestamp();
        VaultSessionPolicyStatus policy = await Task.Run(() => _toolkit.GetSessionPolicyAsync(session.Connection, token), token);
        var deadline = new SessionDeadline(policy.Policy, TimeProvider.System, authenticatedAt);
        var (start, root, directory, rootDirectory) = await Task.Run(async () =>
        {
            string preferred = await session.Client.GetPreferredStartDirectoryAsync(token);
            VaultDirectoryView initial = await session.Client.BrowseDirectoryAsync(preferred, token);
            if (preferred != "/")
            {
                try
                {
                    var rootView = await session.Client.BrowseDirectoryAsync("/", token);
                    return (preferred, "/", initial, rootView);
                }
                catch (UnauthorizedAccessException)
                {
                    // A shared folder can be browseable even when the vault root is private.
                }
            }
            return (preferred, preferred, initial, initial);
        }, token);

        token.ThrowIfCancellationRequested();
        if (epoch != _sessionEpoch)
            return;

        if (_editorWindow?.ConfirmCloseWindow() == false || epoch != _sessionEpoch)
            return;
        var backup = backUpPrevious ? LeaveBackupPlan(session.Overview.VaultPath) : null;
        if (_session is { } previous && !ReferenceEquals(previous.Client, session.Client))
        {
            bool switching = !string.Equals(Path.TrimEndingDirectorySeparator(previous.Overview.VaultPath),
                Path.TrimEndingDirectorySeparator(session.Overview.VaultPath), StringComparison.OrdinalIgnoreCase);
            if (switching)
            {
                bool leave = false;
                try
                {
                    bool synced = _workspaces.Flush(TimeSpan.FromSeconds(10), forceRound: true);
                    if (!synced && !ExplorerDialog.Message(this, T("Workspaces"), T("WorkspaceUnsyncedOnSwitch"), T("Continue"), warning: true))
                        return;
                    if (backup is { } plan)
                        BackupBeforeLeaving(plan);
                    token.ThrowIfCancellationRequested();
                    if (epoch != _sessionEpoch)
                        return;
                    leave = true;
                }
                finally
                {
                    if (!leave && ReferenceEquals(_session, previous))
                        _workspaces.ResumeAfterFlush();
                }
                _workspaces.Pause();
            }
            else
                _workspaces.FlushAndPause(TimeSpan.FromSeconds(10));

            VirtualFileTransfer.RevokeAll();
            previous.Client.Dispose();
        }
        else if (backup is { } plan)
        {
            BackupBeforeLeaving(plan);
            token.ThrowIfCancellationRequested();
            if (epoch != _sessionEpoch)
                return;
        }
        CloseTextEditor();
        CancelSizes();
        ClearFileTiming();
        _session = session;
        _lockedVault = null;
        _sessionPolicy = policy;
        _deadline = deadline;
        if (CheckIdle())
            return;
        _workspaces.Attach(session);
        _clipboard = null;
        _integrity = IntegrityState.Unchecked;
        _directories.Clear();
        _directories[start] = directory;
        _directories[root] = rootDirectory;
        _rootPath = root;
        _history.Clear();
        _history.Add(start);
        _historyIndex = 0;
        ResetTree();
        DisplayDirectory(directory);
        await SyncTreeAsync(start, token);
        if (epoch == _sessionEpoch && !CheckIdle() && UiStateStore.Instance.VerifyOnOpen)
            await VerifyCoreAsync(token, showReport: false);
    }

    private void ResetTree()
    {
        _restoringTree = true;
        try
        {
            Folders.Clear();
            _selectedFolder = null;
            _rootNode = new ExplorerFolder(_rootPath, VaultPathUtility.GetName(_rootPath));
            Folders.Add(_rootNode);
        }
        finally { _restoringTree = false; }
    }

    private async Task<VaultDirectoryView> GetDirectoryAsync(string path, CancellationToken token)
    {
        if (_directories.TryGetValue(path, out VaultDirectoryView? cached))
            return cached;

        IVaultClient client = Client;
        VaultDirectoryView directory = await Task.Run(() => client.BrowseDirectoryAsync(path, token), token);
        _directories[path] = directory;
        return directory;
    }

    private async Task NavigateAsync(string path, VaultExecutionOptions options, int? newHistoryIndex = null)
    {
        path = Vfs.VfsPath.Normalize(path);
        if (!VaultPathUtility.IsDescendantOrSelf(_rootPath, path))
            throw new InvalidOperationException(T("PathOutsideVaultView"));

        VaultDirectoryView directory = await GetDirectoryAsync(path, options.CancellationToken);
        if (newHistoryIndex is int index)
            _historyIndex = index;
        else if (_historyIndex < 0 || _history[_historyIndex] != path)
        {
            _history.RemoveRange(_historyIndex + 1, _history.Count - _historyIndex - 1);
            _history.Add(path);
            _historyIndex = _history.Count - 1;
        }

        DisplayDirectory(directory);
        await SyncTreeAsync(path, options.CancellationToken);
    }

    private async Task SyncTreeAsync(string path, CancellationToken token)
    {
        if (_rootNode is null)
            return;

        _restoringTree = true;
        try
        {
            ExplorerFolder node = _rootNode;
            foreach (string segment in VaultPathUtility.GetChain(_rootPath, path).Skip(1))
            {
                await LoadFolderChildrenAsync(node, token);
                node.IsExpanded = true;
                ExplorerFolder? child = node.Children.FirstOrDefault(folder => folder.Path == segment);
                if (child is null)
                    return;
                node = child;
            }
            await LoadFolderChildrenAsync(node, token);
            node.IsExpanded = node.Children.Count > 0;
            if (_selectedFolder is not null)
                _selectedFolder.IsSelected = false;
            node.IsSelected = true;
            _selectedFolder = node;
        }
        finally { _restoringTree = false; }
    }

    private async Task LoadFolderChildrenAsync(ExplorerFolder node, CancellationToken token)
    {
        if (node.IsLoaded || node.IsPlaceholder)
            return;

        var directory = await GetDirectoryAsync(node.Path, token);
        node.CanCreate = directory.CanCreate;
        node.Children.Clear();
        foreach (VaultEntryView entry in directory.Entries.Where(item => item.Type == "dir" && item.CanList)
            .OrderBy(item => item.Name, StringComparer.Create(Culture, ignoreCase: true)))
            node.Children.Add(new ExplorerFolder(entry.Path, entry.Name, canCreate: entry.CanCreate));
        node.IsLoaded = true;
    }

    private async void FolderExpanded(object sender, RoutedEventArgs e)
    {
        if (!_restoringTree && Browsing && e.OriginalSource is TreeViewItem { DataContext: ExplorerFolder node } && !node.IsLoaded && !node.IsPlaceholder)
            await RunAsync(T("LoadingFolders"), options => LoadFolderChildrenAsync(node, options.CancellationToken));
    }

    private async void FolderSelected(object sender, RoutedPropertyChangedEventArgs<object> e)
    {
        if (!_restoringTree && Browsing && e.NewValue is ExplorerFolder { IsPlaceholder: false } node && node.Path != _currentPath)
            await RunAsync(T("OpeningFolder"), options => NavigateAsync(node.Path, options));
    }

    private void DisplayDirectory(VaultDirectoryView directory)
    {
        _directory = directory;
        _currentPath = directory.Path;
        _searchTerm = null;
        _filterText = "";
        _directoryStats = null;
        Changed(nameof(FilterText));
        RefreshBreadcrumbs();
        RenderEntries(directory.Entries);
        RefreshInfo();
        _ = LoadSizesAsync(directory);
        NotifyState();
    }

    private static bool MatchesSearch(string value, string term) =>
        Culture.CompareInfo.IndexOf(value, term, CompareOptions.IgnoreCase) >= 0;

    private static string FolderDisplayName(string path) => path == "/" ? T("Vault") : VaultPathUtility.GetName(path);

    private void RefreshBreadcrumbs()
    {
        Breadcrumbs.Clear();
        foreach (string path in VaultPathUtility.GetChain(_rootPath, _currentPath))
            Breadcrumbs.Add(new ExplorerBreadcrumb(FolderDisplayName(path), path, Breadcrumbs.Count != 0));
    }

    private void RefreshLocalizedView()
    {
        var selected = SelectedEntries();
        EntriesView.Culture = Culture;
        EntriesView.Refresh();
        ActiveSelection.Clear();
        foreach (var entry in selected.Where(EntriesView.Contains))
            ActiveSelection.Add(entry);

        _rootNode?.RefreshLanguage();
        if (HasSession)
            RefreshBreadcrumbs();
        RefreshInfo();
        UpdateProgress("", null);
        NotifyFileTiming();
        NotifyState();
        Changed(nameof(EmptyFolderText));
    }

    private void RenderEntries(IEnumerable<VaultEntryView> entries)
    {
        _changingView = true;
        try
        {
            _entries.Clear();
            _entries.AddRange(entries.Select(entry => new ExplorerEntry(entry, EntryIcon(entry), _searchTerm is not null)
            {
                IsWorkspace = entry.Type == "dir" && _workspaces.IsWorkspaceFolder(entry.Path)
            }));
            EntriesView.Refresh();
        }
        finally { _changingView = false; }
    }

    private async Task LoadSizesAsync(VaultDirectoryView directory)
    {
        CancelSizes();
        using CancellationTokenSource cancellation = new();
        _sizeRequest = cancellation;
        CancellationToken token = cancellation.Token;
        try
        {
            IVaultClient client = Client;
            var stats = directory.Entries.Any(entry => entry.Type == "dir" && entry.CanList)
                ? await Task.Run(() => client.GetChildDirectoryStatsAsync(directory.Path, token), token)
                : new Dictionary<string, VaultDirectoryStats>();
            if (token.IsCancellationRequested || _directory != directory)
                return;

            _directoryStats = new VaultDirectoryStats(
                stats.Values.Sum(stat => stat.TotalSize) + directory.Entries.Where(entry => entry.Type != "dir").Sum(entry => entry.Size),
                stats.Values.Sum(stat => stat.ItemCount) + directory.Entries.Count);
            foreach (ExplorerEntry item in _entries)
            {
                if (item.IsDirectory && stats.TryGetValue(item.Path, out VaultDirectoryStats? value))
                    item.Size = value.TotalSize;
                item.FinishSizeLookup();
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch
        {
            // Folder sizes are supplemental, so the listing remains usable if they cannot be read.
            if (!token.IsCancellationRequested && ReferenceEquals(_directory, directory) && _searchTerm is null)
                foreach (ExplorerEntry entry in _entries)
                    entry.FinishSizeLookup();
        }
        finally
        {
            if (ReferenceEquals(_sizeRequest, cancellation))
                _sizeRequest = null;
            Changed(nameof(ItemStatus));
        }
    }

    private void CancelSizes()
    {
        _sizeRequest?.Cancel();
        _sizeRequest = null;
    }

    private void RefreshInfo()
    {
        InfoRows.Clear();
        if (!HasSession)
            return;

        VaultOverview overview = _session!.Overview;
        InfoRows.Add(new ExplorerInfo(T("Profile"), overview.CryptoProfile == VaultCryptoProfile.PostQuantum ? T("ProfilePostQuantumShort") : "RSA · OAEP / PSS"));
        InfoRows.Add(new ExplorerInfo(T("Format"), $"{overview.Format} v{overview.Version}"));
        InfoRows.Add(new ExplorerInfo(T("Users"), T("RegisteredUsers", overview.ActorName, overview.UserCount)));
        InfoRows.Add(new ExplorerInfo(T("FileSystem"), T("NodesEntries", overview.NodeCount, overview.JournalCount)));
        InfoRows.Add(new ExplorerInfo(T("Key"), _session.SessionInfo.KeyPath));
        InfoRows.Add(new ExplorerInfo(T("Location"), overview.VaultPath));
    }

    private void LoadIcons()
    {
        _customIcons.Clear();
        LoadIcon("<folder>", UiStateStore.Instance.FolderIcon);
        LoadIcon("<file>", UiStateStore.Instance.GenericFileIcon);
        foreach (var pair in UiStateStore.Instance.GetFileTypeIcons())
            LoadIcon(pair.Key, pair.Value);
    }

    private void LoadIcon(string name, string? content)
    {
        if (!string.IsNullOrEmpty(content) && VaultDialogs.DecodeIcon(content) is { } image)
            _customIcons[name] = image;
    }

    private ImageSource EntryIcon(VaultEntryView item)
    {
        bool folder = item.Type == "dir";
        if (!folder && _customIcons.TryGetValue(Path.GetExtension(item.Name), out ImageSource? icon))
            return icon;
        return _customIcons.TryGetValue(folder ? "<folder>" : "<file>", out ImageSource? fallback) ? fallback : IconResource(folder ? "Folder" : "File");
    }

    public bool IsDetailsView => _layout == LayoutMode.Details;
    public bool IsListView => _layout == LayoutMode.List;
    public bool IsTilesView => _layout == LayoutMode.Tiles;

    private void SetLayout(LayoutMode layout, bool persist = true)
    {
        if (persist && layout == _layout)
        {
            Changed(nameof(IsDetailsView));
            Changed(nameof(IsListView));
            Changed(nameof(IsTilesView));
            return;
        }
        _changingView = true;
        try
        {
            var selected = SelectedEntries();
            _layout = layout;
            DetailsList.Visibility = layout == LayoutMode.Details ? Visibility.Visible : Visibility.Collapsed;
            CompactList.Visibility = layout != LayoutMode.Details ? Visibility.Visible : Visibility.Collapsed;
            CompactList.ItemTemplate = (DataTemplate)FindResource(layout == LayoutMode.Tiles ? "TileEntry" : "EntryName");
            Type panel = layout == LayoutMode.Tiles ? typeof(WrapPanel) : typeof(VirtualizingStackPanel);
            CompactList.ItemsPanel = new ItemsPanelTemplate(new FrameworkElementFactory(panel));
            ActiveSelection.Clear();
            foreach (ExplorerEntry entry in selected)
                ActiveSelection.Add(entry);
            if (persist)
                UiStateStore.Instance.EntryListViewMode = layout;
        }
        finally
        {
            _changingView = false;
            Changed(nameof(IsDetailsView));
            Changed(nameof(IsListView));
            Changed(nameof(IsTilesView));
            UpdateSelection();
        }
    }

    private IList ActiveSelection => _layout == LayoutMode.Details ? DetailsList.SelectedItems : CompactList.SelectedItems;
    private List<ExplorerEntry> SelectedEntries() => ActiveSelection.OfType<ExplorerEntry>().ToList();
    private ExplorerEntry? SingleSelected() => ActiveSelection.Count == 1 ? ActiveSelection[0] as ExplorerEntry : null;

    private void UpdateSelection()
    {
        Changed(nameof(ItemStatus));
        Changed(nameof(ShowEmptyFolder));
        Changed(nameof(EmptyFolderText));
        CommandManager.InvalidateRequerySuggested();
    }

    private void SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_changingView)
            UpdateSelection();
    }

    private void MinimizeWindow(object sender, RoutedEventArgs e) => SystemCommands.MinimizeWindow(this);
    private void ToggleMaximized(object sender, RoutedEventArgs e)
    {
        if (WindowState == WindowState.Maximized) SystemCommands.RestoreWindow(this);
        else SystemCommands.MaximizeWindow(this);
    }

    private void RestoreWindowLayout()
    {
        if (!UiStateStore.Instance.RememberWindowLayout)
            return;
        WindowLayoutSettings? layout = UiStateStore.Instance.GetWpfWindowLayout();
        if (layout is null || layout.Width < MinWidth || layout.Height < MinHeight)
            return;

        Rect bounds = new(layout.Left, layout.Top, layout.Width, layout.Height);
        Rect desktop = new(SystemParameters.VirtualScreenLeft, SystemParameters.VirtualScreenTop, SystemParameters.VirtualScreenWidth, SystemParameters.VirtualScreenHeight);
        if (desktop.Contains(new Point(bounds.Left + 40, bounds.Top + 20)))
        {
            Left = bounds.Left;
            Top = bounds.Top;
        }
        Width = Math.Min(bounds.Width, desktop.Width);
        Height = Math.Min(bounds.Height, desktop.Height);
        if (layout.WindowState == WindowState.Maximized)
            WindowState = WindowState.Maximized;
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (_running is not null)
            e.Cancel = true;
        if (!e.Cancel && _editorWindow?.ConfirmCloseWindow() == false)
            e.Cancel = true;
        if (!e.Cancel && !_closeBackupDone)
        {
            CloseWorkspaces();
            _closeBackupDone = true;
            if (LeaveBackupPlan() is { } plan)
                BackupBeforeLeaving(plan);
        }
        if (!e.Cancel && UiStateStore.Instance.RememberWindowLayout)
        {
            Rect bounds = RestoreBounds;
            if (!bounds.IsEmpty)
                UiStateStore.Instance.SaveWpfWindowLayout(new WindowLayoutSettings
                {
                    Left = (int)bounds.Left, Top = (int)bounds.Top, Width = (int)bounds.Width, Height = (int)bounds.Height,
                    WindowState = WindowState == WindowState.Maximized ? WindowState.Maximized : WindowState.Normal
                });
        }
        base.OnClosing(e);
    }

    protected override void OnClosed(EventArgs e)
    {
        _closed = true;
        VaultWarnings.Raised -= OnVaultWarning;
        ThemeManager.Changed -= ThemeChanged;
        CloseTextEditor();
        StopSessionMonitoring();
        _idleTimer.Stop();
        _backupStatusTimer.Stop();
        _fileTimer.Stop();
        CancelSizes();
        // Take vault files off the clipboard: a paste after exit must not reach a dead session.
        VirtualFileTransfer.RevokeAll();
        _workspaces.Dispose();
        _externalDocuments.Dispose();
        base.OnClosed(e);
    }

    private enum IntegrityState { Unchecked, Verified, Partial, Failed }
}
