using System.Windows.Threading;
using Microsoft.Win32;

namespace TheVault.Wpf;

public partial class MainWindow
{
    private readonly List<ExplorerDialog> _sessionDialogs = new();
    private SessionDeadline? _deadline;
    private VaultSessionPolicyStatus? _sessionPolicy;
    private LockedVault? _lockedVault;
    private long _sessionEpoch;

    private void StartSessionMonitoring()
    {
        SystemEvents.SessionSwitch += WindowsSessionSwitch;
        SystemEvents.PowerModeChanged += WindowsPowerModeChanged;
    }

    private void StopSessionMonitoring()
    {
        SystemEvents.SessionSwitch -= WindowsSessionSwitch;
        SystemEvents.PowerModeChanged -= WindowsPowerModeChanged;
    }

    private void WindowsSessionSwitch(object sender, SessionSwitchEventArgs e)
    {
        if (e.Reason is SessionSwitchReason.SessionLock or SessionSwitchReason.SessionLogoff
            or SessionSwitchReason.ConsoleDisconnect or SessionSwitchReason.RemoteDisconnect)
            RequestSystemLock();
    }

    private void WindowsPowerModeChanged(object sender, PowerModeChangedEventArgs e)
    {
        if (e.Mode is PowerModes.Suspend or PowerModes.Resume)
            RequestSystemLock();
    }

    private void RequestSystemLock() => Dispatcher.BeginInvoke(DispatcherPriority.Send, new Action(() =>
    {
        if (_session is not null)
        {
            Lock(system: true);
            return;
        }

        // An open or unlock dialog can still be authenticating when Windows locks.
        _sessionEpoch++;
        if (_allowCancel)
            _running?.Cancel();
        ExpireDialogs();
    }));

    private void RecordInput(object sender, InputEventArgs e)
    {
        if (!CheckIdle())
            _deadline?.RecordActivity();
    }

    internal bool CheckIdle()
    {
        if (_deadline?.IsExpired == true)
            Lock();
        return IsLocked;
    }

    /// <param name="system">Windows locks or suspends: the workspaces get less time for their last round.</param>
    private void Lock(bool system = false)
    {
        if (_session is not { } session)
            return;

        _lockedVault = new LockedVault(session.Overview.VaultId, session.Overview.VaultPath, session.SessionInfo.KeyPath,
            session.SessionInfo.ActorId, session.Connection.AllowUnencryptedKey);
        _sessionEpoch++;
        _deadline = null;
        _sessionPolicy = null;
        if (_allowCancel)
            _running?.Cancel();

        // Plaintext working copies must not outlive the session unless they hold unsaved edits.
        _externalDocuments.OnLocked();
        // Workspaces hand their pending changes to the vault, then pause; their folders stay.
        _workspaces.FlushAndPause(TimeSpan.FromSeconds(system ? 3 : 10));
        CloseSession();
        ExpireDialogs();
    }

    private void ExpireDialogs()
    {
        foreach (ExplorerDialog dialog in _sessionDialogs.ToArray().Reverse())
            dialog.Expire();
    }

    internal sealed record LockedVault(string Id, string Path, string KeyPath, string ActorId, bool AllowUnencryptedKey);
}

internal sealed class SessionDeadline
{
    private readonly TimeProvider _clock;
    private readonly TimeSpan _idleLimit;
    private readonly TimeSpan _maximum;
    private readonly long _started;
    private long _lastActivity;

    internal SessionDeadline(VaultSessionPolicy policy, TimeProvider clock, long started)
    {
        _clock = clock;
        _started = _lastActivity = started;
        _idleLimit = TimeSpan.FromMinutes(policy.IdleMinutes);
        _maximum = TimeSpan.FromMinutes(policy.MaximumMinutes);
    }

    internal bool IsExpired => IsExpiredAt(_clock.GetTimestamp());

    internal void RecordActivity()
    {
        long now = _clock.GetTimestamp();
        if (!IsExpiredAt(now))
            _lastActivity = now;
    }

    private bool IsExpiredAt(long now) => _clock.GetElapsedTime(_started, now) >= _maximum
        || _clock.GetElapsedTime(_lastActivity, now) >= _idleLimit;
}
