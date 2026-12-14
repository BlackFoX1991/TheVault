namespace TheVault.Wpf;

/// <summary>
/// Backups of the open (or locked) vault: "Back up now", the backups dialog, the status bar hint and the
/// backup when TheVault closes or another vault is opened. A backup needs no key, so a locked vault can be
/// backed up too.
/// </summary>
public partial class MainWindow
{
    private static readonly TimeSpan BackupOverdue = TimeSpan.FromDays(7);
    private bool _closeBackupDone;

    /// <summary>The vault this window shows, open or locked.</summary>
    private string? CurrentVaultPath => _session?.Overview.VaultPath ?? _lockedVault?.Path;

    private bool CanBackUp => !_closed && _running is null && !_dialogOpen && CurrentVaultPath is not null;

    public bool HasBackupStatus => CurrentVaultPath is not null;

    public string BackupStatus => CurrentVaultPath is { } path && UiStateStore.Instance.GetBackupSettings(path) is { LastBackupUtc: { } last }
        ? T("LastBackup", RelativeAge(last))
        : T("NoBackupYet");

    /// <summary>No backup yet, or the last one is more than a week old.</summary>
    public bool BackupOverdueWarning => CurrentVaultPath is { } path
        && (UiStateStore.Instance.GetBackupSettings(path) is not { LastBackupUtc: { } last } || DateTime.UtcNow - last >= BackupOverdue);

    private void NotifyBackupStatus()
    {
        Changed(nameof(HasBackupStatus));
        Changed(nameof(BackupStatus));
        Changed(nameof(BackupOverdueWarning));
    }

    private static string RelativeAge(DateTime utc)
    {
        TimeSpan age = DateTime.UtcNow - utc;
        return age.TotalMinutes < 1 ? T("JustNow")
            : age.TotalHours < 1 ? T("MinutesAgo", (int)age.TotalMinutes)
            : age.TotalDays < 1 ? T("HoursAgo", (int)age.TotalHours)
            : T("DaysAgo", (int)age.TotalDays);
    }

    private async Task BackupNowAsync()
    {
        if (CurrentVaultPath is not { } vaultPath)
            return;
        VaultBackupSettings settings = UiStateStore.Instance.GetBackupSettings(vaultPath) ?? new VaultBackupSettings();
        string? target = settings.Target;
        if (target is null)
        {
            target = VaultDialogs.ChooseBackupTarget(this, vaultPath, null);
            if (target is null)
                return;
            UiStateStore.Instance.SaveBackupSettings(vaultPath, target, settings.OnClose);
        }
        if (!VaultDialogs.IsBackupTargetReachable(target))
        {
            ExplorerDialog.Message(this, T("Backup"), T("BackupTargetUnreachable", target), warning: true, allowLocked: true);
            return;
        }
        // Errors are shown here rather than by RunAsync, which stays quiet while the vault is locked.
        VaultBackupResult? result = null;
        Exception? failure = null;
        await RunAsync(T("BackingUp"), async options =>
        {
            try { result = await BackUpAsync(vaultPath, target, options.Progress, options.CancellationToken); }
            catch (Exception ex) when (ex is not OperationCanceledException) { failure = ex; }
        }, allowLocked: true);
        NotifyBackupStatus();
        if (failure is not null)
            ExplorerDialog.Message(this, T("Backup"), T("BackupFailed", ExplorerDialog.DescribeError(failure)), error: true, allowLocked: true);
        else if (result is not null)
            UpdateProgress(T("BackupDone", result.FilesAdded, ExplorerEntry.FormatBytes(result.BytesAdded)), null);
    }

    /// <summary>Runs one backup off the UI thread and records it for the status bar.</summary>
    private async Task<VaultBackupResult> BackUpAsync(string vaultPath, string target, IProgress<VaultOperationProgress>? progress, CancellationToken token)
    {
        // A fresh overview, so a change made elsewhere still gets its generation recorded (the backup checks
        // that vault.json is still that state). A locked vault is backed up without one.
        VaultStateStamp? state = null;
        if (HasSession && _session is { } session && string.Equals(session.Overview.VaultPath, vaultPath, StringComparison.OrdinalIgnoreCase))
        {
            try { state = (await Task.Run(() => session.Client.GetOverviewAsync(token), token)).StateStamp; }
            catch (Exception ex) when (ex is not OperationCanceledException) { state = null; }
        }
        VaultBackupResult result = await Task.Run(() => _toolkit.BackupAsync(vaultPath, target, progress, token, state), token);
        UiStateStore.Instance.RecordBackup(vaultPath, DateTime.UtcNow);
        return result;
    }

    private async Task ShowBackupsAsync()
    {
        if (CurrentVaultPath is not { } vaultPath)
            return;
        VaultSessionContext? session = HasSession ? _session : null;
        string vaultId = _session?.Overview.VaultId ?? _lockedVault!.Id;
        var context = new BackupDialogContext(vaultPath, vaultId, _toolkit, session?.Connection,
            (target, progress, token) => BackUpAsync(vaultPath, target, progress, token));
        RestoredBackupLocation? restored = VaultDialogs.Backups(this, context);
        NotifyBackupStatus();
        if (restored is not null && session is not null
            && ExplorerDialog.Message(this, T("Backups"), T("OpenRestoredVault", restored.VaultPath), T("OpenVault")))
        {
            await OpenVaultAsync(new RecentVaultEntry
            {
                VaultPath = restored.VaultPath,
                KeyPath = restored.KeyPath
            });
        }
    }

    /// <summary>
    /// The backup to run before this vault is left (TheVault closes or another vault is opened): its path
    /// and target, or <c>null</c> when "back up when closing" is off or no target is set.
    /// </summary>
    private (string VaultPath, string Target)? LeaveBackupPlan(string? nextVault = null)
    {
        if (CurrentVaultPath is not { } vaultPath
            || (nextVault is not null && string.Equals(Path.TrimEndingDirectorySeparator(Path.GetFullPath(nextVault)),
                Path.TrimEndingDirectorySeparator(Path.GetFullPath(vaultPath)), StringComparison.OrdinalIgnoreCase))
            || UiStateStore.Instance.GetBackupSettings(vaultPath) is not { OnClose: true, Target: { } target })
        {
            return null;
        }
        return (vaultPath, target);
    }

    /// <summary>Backs up before the vault is left, in a small window with progress and "Skip". An
    /// unreachable target (a USB drive that is not plugged in) only gets a short note.</summary>
    private void BackupBeforeLeaving((string VaultPath, string Target) plan)
    {
        if (!VaultDialogs.IsBackupTargetReachable(plan.Target))
        {
            ExplorerDialog.Message(this, T("Backup"), T("BackupTargetUnreachableOnClose", plan.Target), allowLocked: true);
            return;
        }
        VaultDialogs.RunLeaveBackup(this, plan.Target, (progress, token) => BackUpAsync(plan.VaultPath, plan.Target, progress, token));
        NotifyBackupStatus();
    }
}
