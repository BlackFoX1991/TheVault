using TheVault.Api.Workspace;

namespace TheVault.Wpf;

public partial class MainWindow
{
    private readonly WorkspaceManager _workspaces = new(System.Windows.Threading.Dispatcher.CurrentDispatcher);
    private readonly Queue<string> _workspaceNotices = new();
    private readonly Queue<ActiveWorkspace> _deletionQuestions = new();

    public bool HasWorkspaces => _workspaces.HasActive;

    public string WorkspaceStatus => _workspaces.Active.Count switch
    {
        0 => "",
        1 => T("WorkspaceStatusOne", _workspaces.Active[0].Status),
        int count => T("WorkspaceStatusMany", count, _workspaces.Active.Count(workspace => workspace.IsSyncing) > 0
            ? T("WorkspaceSyncing")
            : _workspaces.Active.Any(workspace => workspace.LastError is not null || workspace.LastReport is { Conflicts.Count: > 0 } or { DeletionApprovalNeeded: true })
                ? T("WorkspaceNeedsAttention") : T("WorkspaceAllSynced"))
    };

    private void InitializeWorkspaces()
    {
        _workspaces.Changed += () =>
        {
            Changed(nameof(HasWorkspaces));
            Changed(nameof(WorkspaceStatus));
            foreach (ExplorerEntry entry in _entries)
                entry.IsWorkspace = entry.IsDirectory && _workspaces.IsWorkspaceFolder(entry.Path);
        };
        _workspaces.RoundCompleted += OnWorkspaceRound;
    }

    /// <summary>The folder a workspace command acts on: the selected folder, otherwise the open folder.</summary>
    private string? WorkspaceTarget() => !Browsing ? null :
        SingleSelected() is { IsDirectory: true, Source.CanList: true } entry ? entry.Path :
        _directory is not null && _searchTerm is null ? _currentPath : null;

    private async Task OpenWorkspaceAsync(string vaultFolder)
    {
        if (_workspaces.Overlapping(vaultFolder) is { } existing)
        {
            if (existing.VaultFolder == vaultFolder)
                WorkspaceLauncher.Open(existing.Workspace.State.OpenWith, existing.LocalPath);
            else
                ExplorerDialog.Message(this, T("OpenAsWorkspace"), T("WorkspaceOverlaps", existing.VaultFolder, existing.LocalPath), warning: true);
            return;
        }

        VaultSessionContext origin = _session!;
        WorkspaceRequest? request = VaultDialogs.OpenWorkspace(this, vaultFolder, _workspaces.SuggestLocalPath(origin, vaultFolder));
        if (request is null || !ReferenceEquals(origin, _session))
            return;

        WorkspaceSyncReport? report = null;
        await RunAsync(T("CreatingWorkspace"), async options =>
        {
            (_, report) = await _workspaces.CreateAsync(origin, vaultFolder, request.LocalPath, request.Ignore, request.OpenWith, options.CancellationToken);
        });
        if (report is null)
            return;
        RefreshEntryMarks();
        if (report.Failed.Count > 0 || report.Warnings.Count > 0)
            QueueWorkspaceNotice(string.Join(Environment.NewLine,
                report.Warnings.Concat(report.Failed.Select(failed => $"{failed.Path}: {failed.Message}"))));
        WorkspaceLauncher.Open(request.OpenWith, request.LocalPath);
    }

    private void RefreshEntryMarks()
    {
        foreach (ExplorerEntry entry in _entries)
            entry.IsWorkspace = entry.IsDirectory && _workspaces.IsWorkspaceFolder(entry.Path);
    }

    private void OnWorkspaceRound(ActiveWorkspace workspace, WorkspaceSyncReport report)
    {
        Changed(nameof(WorkspaceStatus));
        var lines = new List<string>();
        foreach ((string path, string copy) in report.Conflicts)
            lines.Add(T("WorkspaceConflictNotice", path, copy));
        foreach ((string path, string message) in report.Denied)
            lines.Add($"{path}: {message}");
        lines.AddRange(report.Warnings);
        if (lines.Count > 0)
            QueueWorkspaceNotice(T("WorkspaceNoticeHeader", workspace.LocalPath) + Environment.NewLine + string.Join(Environment.NewLine, lines));
        if (report.DeletionApprovalNeeded && !workspace.DeletionsDeferred && !_deletionQuestions.Contains(workspace))
        {
            _deletionQuestions.Enqueue(workspace);
            ShowPendingWarnings();
        }
        // The listing shows vault changes a round made, when it shows that part of the vault.
        if (report.Uploaded + report.Moved + report.DeletedInVault + report.FoldersCreated > 0 && Browsing && _running is null &&
            (VaultPathUtility.IsDescendantOrSelf(workspace.VaultFolder, _currentPath) || VaultPathUtility.IsDescendantOrSelf(_currentPath, workspace.VaultFolder)))
            _ = ExecuteCommandAsync(() => RunAsync(T("RefreshingVault"), options => ReloadAsync(options.CancellationToken)));
    }

    /// <summary>Workspace notices (conflicts, refused changes) are shown once each, when no dialog is open.</summary>
    private void QueueWorkspaceNotice(string text)
    {
        if (!_shownWarnings.Add("workspace:" + text))
            return;
        _workspaceNotices.Enqueue(text);
        ShowPendingWarnings();
    }

    private void ShowWorkspaceQuestions()
    {
        while (_workspaceNotices.TryDequeue(out string? notice))
            ExplorerDialog.Message(this, T("Workspace"), notice, warning: true);
        if (_deletionQuestions.TryDequeue(out ActiveWorkspace? workspace) && _workspaces.Active.Contains(workspace))
            _ = ResolveDeletionsAsync(workspace, this);
    }

    internal async Task ResolveDeletionsAsync(ActiveWorkspace workspace, Window owner)
    {
        switch (VaultDialogs.AskDeletions(owner, workspace))
        {
            case DeletionChoice.Approve:
                await _workspaces.SyncNowAsync(workspace, approveDeletions: true);
                break;
            case DeletionChoice.Restore:
                await _workspaces.RestoreDeletionsAsync(workspace);
                break;
            default:
                workspace.DeletionsDeferred = true;
                break;
        }
        Changed(nameof(WorkspaceStatus));
    }

    /// <summary>Start-up: workspaces a crash left behind (not kept on purpose when the app closed).</summary>
    private void ReportStoredWorkspaces()
    {
        if (_closed)
            return;
        IReadOnlyList<StoredWorkspace> stored;
        try { stored = WorkspaceManager.Stored().Where(item => !item.State.Kept).ToList(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return; }
        if (stored.Count == 0)
            return;
        VaultDialogs.ReportStoredWorkspaces(this, stored);
        // Whatever is still there was kept: do not ask again at every start.
        foreach (StoredWorkspace item in stored.Where(item => File.Exists(item.StatePath)))
        {
            try
            {
                item.State.Kept = true;
                item.State.Save(item.StatePath);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }

    /// <summary>Closing the app: a last round, then end the workspaces (wipe) or keep them for next time.</summary>
    private void CloseWorkspaces()
    {
        if (!_workspaces.HasActive)
            return;
        List<ActiveWorkspace> active = _workspaces.Active.ToList();
        _workspaces.Flush(TimeSpan.FromSeconds(15));
        bool unsynced = active.Any(workspace => workspace.Workspace.HasUnsyncedLocalChanges());
        if (VaultDialogs.EndWorkspacesOnExit(this, active, unsynced))
        {
            IReadOnlyList<string> busy = _workspaces.EndAllNow();
            if (busy.Count > 0)
                ExplorerDialog.Message(this, T("Workspaces"), T("WorkspaceFilesBusy", Environment.NewLine, string.Join(Environment.NewLine, busy.Take(10))), warning: true);
        }
        else
            _workspaces.KeepAndPause();
    }
}
