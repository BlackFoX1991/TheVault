using System.Security.Cryptography;
using System.Windows.Threading;
using TheVault.Api.Workspace;

namespace TheVault.Wpf;

/// <summary>A workspace that is synced while its vault session is open.</summary>
internal sealed class ActiveWorkspace : NotifyModel
{
    internal ActiveWorkspace(VaultWorkspace workspace) => Workspace = workspace;

    public VaultWorkspace Workspace { get; }
    public string VaultFolder => Workspace.State.VaultFolder;
    public string LocalPath => Workspace.State.LocalPath;
    internal FileSystemWatcher? Watcher { get; set; }
    internal DispatcherTimer? Debounce { get; set; }
    internal Task<WorkspaceSyncReport?>? Running { get; set; }
    /// <summary>The watcher saw changes the last round has not picked up yet.</summary>
    internal bool Dirty { get; set; }
    internal bool RunAgain { get; set; }
    /// <summary>The user answered "later" to the deletion question; not asked again this session.</summary>
    internal bool DeletionsDeferred { get; set; }
    public WorkspaceSyncReport? LastReport { get; internal set; }
    public string? LastError { get; internal set; }
    public bool IsSyncing => Running is not null;

    public string Status =>
        IsSyncing ? T("WorkspaceSyncing") :
        LastError is { } error ? T("WorkspaceError", error) :
        LastReport is { DeletionApprovalNeeded: true } report ? T("WorkspaceDeletionsWaiting", report.PendingDeletions.Count) :
        LastReport is { Conflicts.Count: > 0 } conflicts ? T("WorkspaceConflicts", conflicts.Conflicts.Count) :
        Workspace.State.LastSyncUtc is { } time ? T("WorkspaceSyncedAt", time.ToLocalTime().ToString("t", Culture)) :
        T("WorkspaceWaiting");

    internal void Refresh()
    {
        Notify(nameof(Status));
        Notify(nameof(IsSyncing));
    }
}

/// <summary>A workspace found on disk (any vault), for the start-up report.</summary>
internal sealed record StoredWorkspace(string StatePath, WorkspaceState State);

/// <summary>
/// Runs the workspaces of the open vault session: watches each folder, syncs two seconds after the last
/// change and once a minute (to pick up vault changes), pauses when the session locks or closes, and
/// resumes when the same vault is opened again by the same user. Rounds run on the thread pool, so the UI
/// thread may wait for one (before a lock) without blocking it.
/// </summary>
internal sealed class WorkspaceManager : IDisposable
{
    private static readonly TimeSpan Quiet = TimeSpan.FromSeconds(2);
    private readonly Dispatcher _dispatcher;
    private readonly List<ActiveWorkspace> _active = new();
    private readonly DispatcherTimer _periodic;
    private VaultSessionContext? _session;
    private bool _flushing;

    public WorkspaceManager(Dispatcher dispatcher)
    {
        _dispatcher = dispatcher;
        _periodic = new DispatcherTimer(DispatcherPriority.Background, dispatcher) { Interval = TimeSpan.FromMinutes(1) };
        _periodic.Tick += (_, _) =>
        {
            foreach (ActiveWorkspace workspace in _active.ToArray())
                if (!workspace.IsSyncing)
                    _ = RunRoundAsync(workspace);
        };
    }

    /// <summary>All workspace folders live below this folder unless the user picked another place.</summary>
    public static string Root { get; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TheVault", "Workspaces");

    private static string StateFolder => Path.Combine(Root, ".state");

    public IReadOnlyList<ActiveWorkspace> Active => _active;
    public bool HasActive => _active.Count > 0;

    /// <summary>Raised on the UI thread when a workspace starts or ends, or a round changed its status.</summary>
    public event Action? Changed;

    /// <summary>Raised on the UI thread after each round.</summary>
    public event Action<ActiveWorkspace, WorkspaceSyncReport>? RoundCompleted;

    public bool IsWorkspaceFolder(string vaultPath) =>
        _active.Any(workspace => string.Equals(workspace.VaultFolder, vaultPath, StringComparison.Ordinal));

    public static IReadOnlyList<StoredWorkspace> Stored()
    {
        var result = new List<StoredWorkspace>();
        if (!Directory.Exists(StateFolder))
            return result;
        foreach (string file in Directory.EnumerateFiles(StateFolder, "*.json"))
        {
            try { result.Add(new StoredWorkspace(file, WorkspaceState.Load(file))); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or System.Text.Json.JsonException) { }
        }
        return result;
    }

    /// <summary>A vault session started: resume this user's workspaces of this vault.</summary>
    public void Attach(VaultSessionContext session)
    {
        Pause();
        _session = session;
        foreach (StoredWorkspace stored in Stored())
        {
            if (!BelongsTo(stored.State, session))
                continue;
            VaultWorkspace workspace;
            try { workspace = VaultWorkspace.Load(stored.StatePath); }
            catch (Exception ex) when (ex is IOException or InvalidDataException or System.Text.Json.JsonException) { continue; }
            workspace.ConflictName = ConflictName;
            if (workspace.State.Kept)
            {
                workspace.State.Kept = false;
                workspace.State.Save(workspace.StatePath);
            }
            Activate(new ActiveWorkspace(workspace));
        }
        if (_active.Count > 0)
            _periodic.Start();
        Changed?.Invoke();
        foreach (ActiveWorkspace workspace in _active.ToArray())
            _ = RunRoundAsync(workspace);
    }

    public string SuggestLocalPath(VaultSessionContext session, string vaultFolder)
    {
        string vaultName = VaultExportPlan.SafeName(session.Overview.Name ?? Path.GetFileName(session.Overview.VaultPath.TrimEnd('\\', '/')));
        string folderName = VaultExportPlan.SafeName(vaultFolder == "/" ? vaultName : vaultFolder[(vaultFolder.LastIndexOf('/') + 1)..]);
        string parent = Path.Combine(Root, $"{vaultName}-{session.Overview.VaultId[..Math.Min(8, session.Overview.VaultId.Length)]}");
        string path = Path.Combine(parent, folderName);
        for (int number = 2; Directory.Exists(path) || File.Exists(path); number++)
            path = Path.Combine(parent, $"{folderName} ({number})");
        return path;
    }

    /// <summary>The existing workspace for this folder, or one that overlaps it (contains it or lies inside it).</summary>
    public ActiveWorkspace? Overlapping(string vaultFolder) => _active.FirstOrDefault(workspace =>
        VaultPathUtility.IsDescendantOrSelf(workspace.VaultFolder, vaultFolder) || VaultPathUtility.IsDescendantOrSelf(vaultFolder, workspace.VaultFolder));

    public async Task<(ActiveWorkspace Workspace, WorkspaceSyncReport Report)> CreateAsync(VaultSessionContext session, string vaultFolder,
        string localPath, IReadOnlyList<string> ignore, string openWith, CancellationToken cancellationToken)
    {
        if (!Directory.Exists(Root))
            PlaintextFolders.CreateProtectedDirectory(Root);
        Directory.CreateDirectory(StateFolder);
        if (!Directory.Exists(localPath))
            PlaintextFolders.CreateProtectedDirectory(localPath);
        else
            PlaintextFolders.MarkNotIndexed(localPath);

        string id = session.Overview.VaultId[..Math.Min(8, session.Overview.VaultId.Length)];
        string location = Path.TrimEndingDirectorySeparator(Path.GetFullPath(session.Overview.VaultPath)).ToUpperInvariant();
        string key = Convert.ToHexStringLower(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(session.SessionInfo.ActorId + "\n" + location + "\n" + vaultFolder)))[..16];
        string statePath = Path.Combine(StateFolder, $"{id}-{key}.json");
        if (File.Exists(statePath) || Stored().Any(item => BelongsTo(item.State, session) && item.State.VaultFolder == vaultFolder))
            throw new InvalidOperationException(T("WorkspaceExists", vaultFolder));

        VaultWorkspace workspace;
        WorkspaceSyncReport report;
        try
        {
            (workspace, report) = await Task.Run(() => VaultWorkspace.CreateAsync(session.Client, new WorkspaceOptions
            {
                VaultId = session.Overview.VaultId,
                ActorId = session.SessionInfo.ActorId,
                VaultLocation = session.Overview.VaultPath,
                VaultFolder = vaultFolder,
                LocalPath = localPath,
                StatePath = statePath,
                Ignore = ignore
            }, cancellationToken), cancellationToken);
        }
        catch
        {
            // A half-filled folder is not left behind.
            try
            {
                Wipe(new StoredWorkspace(statePath, new WorkspaceState { LocalPath = localPath }));
                if (File.Exists(statePath)) File.Delete(statePath);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException) { }
            throw;
        }
        workspace.ConflictName = ConflictName;
        workspace.State.OpenWith = openWith;
        workspace.State.Save(workspace.StatePath);

        var active = new ActiveWorkspace(workspace) { LastReport = report };
        if (ReferenceEquals(_session, session))
        {
            Activate(active);
            _periodic.Start();
            Changed?.Invoke();
        }
        return (active, report);
    }

    public Task<WorkspaceSyncReport?> SyncNowAsync(ActiveWorkspace workspace, bool approveDeletions = false) =>
        RunRoundAsync(workspace, approveDeletions ? RoundKind.Approve : RoundKind.Normal);

    public Task<WorkspaceSyncReport?> RestoreDeletionsAsync(ActiveWorkspace workspace) => RunRoundAsync(workspace, RoundKind.Restore);

    private enum RoundKind { Normal, Approve, Restore }

    private async Task<WorkspaceSyncReport?> RunRoundAsync(ActiveWorkspace workspace, RoundKind kind = RoundKind.Normal)
    {
        if (_flushing || _session is not { } session || !_active.Contains(workspace))
            return null;
        if (workspace.Running is { } running)
        {
            workspace.RunAgain = true;
            return await running;
        }

        workspace.Dirty = false;
        workspace.Debounce?.Stop();
        IVaultClient client = session.Client;
        Task<WorkspaceSyncReport?> round = Task.Run<WorkspaceSyncReport?>(async () => kind switch
        {
            RoundKind.Restore => await workspace.Workspace.RestorePendingDeletionsAsync(client),
            RoundKind.Approve => await workspace.Workspace.SyncAsync(client, approveDeletions: true),
            _ => await workspace.Workspace.SyncAsync(client)
        });
        workspace.Running = round;
        workspace.Refresh();
        WorkspaceSyncReport? report = null;
        try
        {
            report = await round;
            workspace.LastReport = report;
            workspace.LastError = null;
        }
        catch (Exception ex)
        {
            workspace.LastError = ExplorerDialog.DescribeError(ex);
        }
        finally
        {
            workspace.Running = null;
            workspace.Refresh();
        }

        Changed?.Invoke();
        if (!_flushing && report is not null && _active.Contains(workspace))
            RoundCompleted?.Invoke(workspace, report);
        if (!_flushing && (workspace.RunAgain || workspace.Dirty) && _active.Contains(workspace))
        {
            workspace.RunAgain = false;
            workspace.Debounce?.Start();
        }
        return report;
    }

    /// <summary>
    /// Before a lock or close: waits for a running round and runs a last one where the folder changed
    /// since, all within <paramref name="timeout"/>; then pauses. Blocks the calling (UI) thread; the rounds
    /// themselves run on the thread pool.
    /// </summary>
    public void FlushAndPause(TimeSpan timeout)
    {
        Flush(timeout);
        Pause();
    }

    /// <summary>Waits for running rounds and runs a last one where needed, within <paramref name="timeout"/>;
    /// stops the watchers but keeps the workspaces listed (for the exit question).</summary>
    public bool Flush(TimeSpan timeout, bool forceRound = false)
    {
        if (_flushing)
            return false;
        _flushing = true;
        _periodic.Stop();
        bool complete = true;
        DateTime deadline = DateTime.UtcNow + timeout;
        TimeSpan Remaining() => deadline - DateTime.UtcNow is { Ticks: > 0 } left ? left : TimeSpan.Zero;
        foreach (ActiveWorkspace workspace in _active.ToArray())
        {
            if (workspace.Watcher is { } watcher)
                watcher.EnableRaisingEvents = false;
            workspace.Debounce?.Stop();
            try
            {
                if (workspace.Running is { } running && !running.Wait(Remaining()))
                {
                    complete = false;
                    continue;
                }
                if ((forceRound || workspace.Dirty || workspace.RunAgain) && _session is { } session)
                {
                    TimeSpan remaining = Remaining();
                    if (remaining <= TimeSpan.Zero)
                    {
                        complete = false;
                        continue;
                    }
                    using var cancellation = new CancellationTokenSource(remaining);
                    CancellationToken token = cancellation.Token;
                    Task<WorkspaceSyncReport> round = Task.Run(() => workspace.Workspace.SyncAsync(session.Client, cancellationToken: token), token);
                    if (!round.Wait(Remaining()))
                    {
                        cancellation.Cancel();
                        complete = false;
                        continue;
                    }
                    WorkspaceSyncReport report = round.Result;
                    complete &= report is { Failed.Count: 0, Denied.Count: 0, PendingDeletions.Count: 0, Warnings.Count: 0 };
                }
            }
            catch (AggregateException) { complete = false; }
        }
        return complete;
    }

    public void ResumeAfterFlush()
    {
        _flushing = false;
        foreach (ActiveWorkspace workspace in _active)
        {
            if (workspace.Watcher is { } watcher)
                watcher.EnableRaisingEvents = true;
            workspace.Dirty = true;
            workspace.Debounce?.Start();
        }
        if (_active.Count > 0)
            _periodic.Start();
    }

    /// <summary>Closing the app: wipes every active workspace now (on the calling thread). Returns busy files.</summary>
    public IReadOnlyList<string> EndAllNow()
    {
        var busy = new List<string>();
        foreach (ActiveWorkspace workspace in _active.ToArray())
        {
            workspace.Watcher?.Dispose();
            workspace.Watcher = null;
            try { busy.AddRange(Wipe(new StoredWorkspace(workspace.Workspace.StatePath, workspace.Workspace.State))); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException) { busy.Add(workspace.LocalPath); }
        }
        Pause();
        return busy;
    }

    /// <summary>Stops watching and syncing; the folders stay as they are.</summary>
    public void Pause()
    {
        _flushing = false;
        _periodic.Stop();
        foreach (ActiveWorkspace workspace in _active)
        {
            workspace.Watcher?.Dispose();
            workspace.Watcher = null;
            workspace.Debounce?.Stop();
        }
        bool changed = _active.Count > 0;
        _active.Clear();
        _session = null;
        if (changed)
            Changed?.Invoke();
    }

    private static bool BelongsTo(WorkspaceState state, VaultSessionContext session) =>
        state.VaultId == session.Overview.VaultId && state.ActorId == session.SessionInfo.ActorId
        && !string.IsNullOrWhiteSpace(state.VaultLocation)
        && string.Equals(Path.TrimEndingDirectorySeparator(state.VaultLocation),
            Path.TrimEndingDirectorySeparator(session.Overview.VaultPath), StringComparison.OrdinalIgnoreCase);

    /// <summary>Marks the active workspaces as kept on purpose (closing the app), then pauses.</summary>
    public void KeepAndPause()
    {
        foreach (ActiveWorkspace workspace in _active)
        {
            workspace.Workspace.State.Kept = true;
            try { workspace.Workspace.State.Save(workspace.Workspace.StatePath); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
        Pause();
    }

    /// <summary>
    /// Ends a workspace: optionally a last round first, then the folder is wiped and the state removed.
    /// Returns the files that could not be wiped (still open in a program).
    /// </summary>
    public async Task<IReadOnlyList<string>> EndAsync(ActiveWorkspace workspace, bool syncFirst)
    {
        if (syncFirst)
            await RunRoundAsync(workspace);
        workspace.Watcher?.Dispose();
        workspace.Watcher = null;
        workspace.Debounce?.Stop();
        _active.Remove(workspace);
        if (_active.Count == 0)
            _periodic.Stop();
        IReadOnlyList<string> busy = await Task.Run(() => Wipe(new StoredWorkspace(workspace.Workspace.StatePath, workspace.Workspace.State)));
        Changed?.Invoke();
        return busy;
    }

    /// <summary>Wipes a workspace folder and removes its state.</summary>
    public static IReadOnlyList<string> Wipe(StoredWorkspace stored)
    {
        string local = stored.State.LocalPath;
        string allowed = local.StartsWith(Root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
            ? Root : Path.GetDirectoryName(Path.GetFullPath(local).TrimEnd(Path.DirectorySeparatorChar)) ?? local;
        IReadOnlyList<string> busy = Directory.Exists(local) ? PlaintextFolders.WipeDirectory(local, allowed) : [];
        if (busy.Count == 0)
        {
            File.Delete(stored.StatePath);
            // The per-vault folder below the root is removed once its last workspace is gone.
            if (Path.GetDirectoryName(local) is { } parent && parent.StartsWith(Root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) &&
                Directory.Exists(parent) && !Directory.EnumerateFileSystemEntries(parent).Any())
                Directory.Delete(parent);
        }
        return busy;
    }

    private void Activate(ActiveWorkspace workspace)
    {
        var debounce = new DispatcherTimer(DispatcherPriority.Background, _dispatcher) { Interval = Quiet };
        debounce.Tick += (_, _) =>
        {
            debounce.Stop();
            _ = RunRoundAsync(workspace);
        };
        workspace.Debounce = debounce;
        if (Directory.Exists(workspace.LocalPath))
        {
            var watcher = new FileSystemWatcher(workspace.LocalPath)
            {
                IncludeSubdirectories = true,
                NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite | NotifyFilters.Size,
                InternalBufferSize = 64 * 1024
            };
            void Touched() => _dispatcher.BeginInvoke(() =>
            {
                if (!_active.Contains(workspace))
                    return;
                workspace.Dirty = true;
                debounce.Stop();
                debounce.Start();
            });
            watcher.Created += (_, _) => Touched();
            watcher.Changed += (_, _) => Touched();
            watcher.Deleted += (_, _) => Touched();
            watcher.Renamed += (_, _) => Touched();
            watcher.Error += (_, _) => Touched();
            watcher.EnableRaisingEvents = true;
            workspace.Watcher = watcher;
        }
        _active.Add(workspace);
    }

    private static string ConflictName(string name, DateTimeOffset time) =>
        $"{Path.GetFileNameWithoutExtension(name)} ({T("WorkspaceConflictCopy")} {time.ToLocalTime():yyyy-MM-dd HHmm}){Path.GetExtension(name)}";

    public void Dispose() => Pause();
}

/// <summary>System-wide input, so typing in another program counts as activity while a workspace is open.</summary>
internal static class SystemInput
{
    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    private struct LastInputInfo
    {
        public uint Size;
        public uint Time;
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool GetLastInputInfo(ref LastInputInfo info);

    public static TimeSpan SinceLastInput
    {
        get
        {
            var info = new LastInputInfo { Size = (uint)System.Runtime.InteropServices.Marshal.SizeOf<LastInputInfo>() };
            return GetLastInputInfo(ref info) ? TimeSpan.FromMilliseconds(unchecked((uint)Environment.TickCount - info.Time)) : TimeSpan.MaxValue;
        }
    }
}
