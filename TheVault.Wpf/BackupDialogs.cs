using System.Diagnostics;
using TheVault.Services;

namespace TheVault.Wpf;

/// <summary>What the backups dialog works with. <paramref name="Connection"/> is the open session's
/// credentials (needed to check deeply and to restore); <c>null</c> while the vault is locked.</summary>
internal sealed record BackupDialogContext(string VaultPath, string VaultId, IVaultToolkit Toolkit, VaultConnectionOptions? Connection,
    Func<string, IProgress<VaultOperationProgress>?, CancellationToken, Task<VaultBackupResult>> BackUpAsync);

internal sealed record RestoredBackupLocation(string VaultPath, string? KeyPath);

internal static partial class VaultDialogs
{
    private sealed record BackupRow(VaultBackupSet Set)
    {
        public string When => Set.CreatedUtc.ToLocalTime().ToString("g", Culture);
        public string Computer => Set.Machine;
        public string Generation => Set.Generation?.ToString(Culture) ?? "—";
        public string Added => ExplorerEntry.FormatBytes(Set.AddedBytes);
        public string Size => ExplorerEntry.FormatBytes(Set.TotalBytes);
    }

    /// <summary>Whether backups can go to <paramref name="target"/> now: the folder, or the folder it would
    /// be created in, exists (a USB drive that is not plugged in does not).</summary>
    internal static bool IsBackupTargetReachable(string target)
    {
        try
        {
            return Directory.Exists(target) || Path.GetDirectoryName(Path.GetFullPath(target)) is { } parent && Directory.Exists(parent);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return false;
        }
    }

    /// <summary>Asks for the backup folder. Refuses a folder inside the vault and warns when it is on the
    /// same drive as the vault.</summary>
    internal static string? ChooseBackupTarget(Window owner, string vaultPath, string? current)
    {
        while (ExplorerDialog.PickFolder(owner, T("ChooseBackupFolder"), current ?? "") is { } folder)
        {
            string full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));
            string vault = Path.TrimEndingDirectorySeparator(Path.GetFullPath(vaultPath));
            if (string.Equals(full, vault, StringComparison.OrdinalIgnoreCase)
                || full.StartsWith(vault + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            {
                ExplorerDialog.Message(owner, T("ChooseBackupFolder"), T("BackupTargetInsideVault"), error: true, allowLocked: true);
                current = folder;
                continue;
            }
            if (string.Equals(Path.GetPathRoot(full), Path.GetPathRoot(vault), StringComparison.OrdinalIgnoreCase)
                && !ExplorerDialog.Message(owner, T("ChooseBackupFolder"), T("BackupTargetSameDrive"), T("UseFolderAnyway"), warning: true, allowLocked: true))
            {
                current = folder;
                continue;
            }
            return full;
        }
        return null;
    }

    /// <summary>
    /// The backups of the vault: where they go, whether TheVault backs up on closing, the list of backups,
    /// and the actions back up now, check, restore and open the folder. Returns the folder a backup was
    /// restored into, or <c>null</c>.
    /// </summary>
    internal static RestoredBackupLocation? Backups(Window owner, BackupDialogContext context)
    {
        var dialog = new ExplorerDialog(T("Backups"), "History", T("Close"), T("BackupsDescription"), width: 820, cancel: null);
        VaultBackupSettings settings = UiStateStore.Instance.GetBackupSettings(context.VaultPath) ?? new VaultBackupSettings();
        TextBlock folder = ExplorerDialog.Note("");
        dialog.Body.Children.Add(folder);
        var folderActions = new WrapPanel { Margin = new Thickness(0, 2, 0, 6) };
        dialog.Body.Children.Add(folderActions);
        CheckBox onClose = ExplorerDialog.Check(dialog.Body, T("BackupOnClose"), settings.OnClose);
        DataGrid table = Table(T("Backups"), 260, (T("BackupDate"), nameof(BackupRow.When), 1.2), (T("Computer"), nameof(BackupRow.Computer), 1.1),
            (T("GenerationColumn"), nameof(BackupRow.Generation), 0.7), (T("AddedColumn"), nameof(BackupRow.Added), 0.8), (T("Size"), nameof(BackupRow.Size), 0.8));
        dialog.Body.Children.Add(table);
        TextBlock empty = ExplorerDialog.Note(T("NoBackups"));
        dialog.Body.Children.Add(empty);
        IReadOnlyList<VaultBackupSet> sets = [];
        RestoredBackupLocation? restored = null;

        void Populate()
        {
            folder.Text = settings.Target is { } target ? T("BackupFolderLabel", target) : T("NoBackupFolder");
            table.ItemsSource = sets.Reverse().Select(set => new BackupRow(set)).ToList();
            if (sets.Count > 0)
                table.SelectedIndex = 0;
            empty.Visibility = sets.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        }
        string Target() => settings.Target ?? throw new InvalidOperationException(T("NoBackupFolder"));
        VaultBackupSet Selected() => (table.SelectedItem as BackupRow)?.Set ?? throw new InvalidOperationException(T("SelectBackup"));
        async Task ReloadAsync()
        {
            if (settings.Target is not { } target || !Directory.Exists(target))
            {
                sets = [];
                return;
            }
            await dialog.RunAsync(T("ReadingBackups"), async token =>
            {
                bool any = (await Task.Run(() => VaultBackupService.ListVaults(target), token)).Contains(context.VaultId, StringComparer.OrdinalIgnoreCase);
                sets = any ? await Task.Run(() => context.Toolkit.ListBackupsAsync(target, context.VaultId, token), token) : [];
            });
        }
        void SaveSettings() => UiStateStore.Instance.SaveBackupSettings(context.VaultPath, settings.Target, settings.OnClose);

        onClose.Checked += (_, _) => { settings.OnClose = true; SaveSettings(); };
        onClose.Unchecked += (_, _) => { settings.OnClose = false; SaveSettings(); };
        dialog.Action(folderActions, T("ChangeBackupFolder"), async () =>
        {
            if (ChooseBackupTarget(dialog, context.VaultPath, settings.Target) is not { } chosen)
                return;
            settings.Target = chosen;
            SaveSettings();
            await ReloadAsync();
            Populate();
        });
        dialog.Action(folderActions, T("OpenBackupFolder"), () =>
        {
            string target = Target();
            string backups = Path.Combine(target, VaultBackupService.RootFolderName, context.VaultId);
            string open = Directory.Exists(backups) ? backups : target;
            Process.Start(new ProcessStartInfo("explorer.exe") { ArgumentList = { open }, UseShellExecute = false })?.Dispose();
            return Task.CompletedTask;
        });

        var actions = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
        dialog.Body.Children.Add(actions);
        dialog.Action(actions, T("BackupNow"), async () =>
        {
            if (settings.Target is null)
            {
                if (ChooseBackupTarget(dialog, context.VaultPath, null) is not { } chosen)
                    return;
                settings.Target = chosen;
                SaveSettings();
            }
            string target = Target();
            if (!IsBackupTargetReachable(target))
                throw new DirectoryNotFoundException(T("BackupTargetUnreachable", target));
            await dialog.RunAsync(T("BackingUp"), token => context.BackUpAsync(target, null, token));
            await ReloadAsync();
            Populate();
        });
        dialog.Action(actions, T("CheckBackup"), async () =>
        {
            VaultBackupSet set = Selected();
            VaultConnectionOptions? connection = null;
            if (context.Connection is not null && !ChooseBackupAccess(dialog, context, null, out connection))
                return;
            VaultBackupVerification? check = null;
            await dialog.RunAsync(T("CheckingBackup"), async token => check = await Task.Run(() =>
                context.Toolkit.VerifyBackupAsync(Target(), context.VaultId, set.Id, connection, null, token), token));
            string when = set.CreatedUtc.ToLocalTime().ToString("g", Culture);
            if (check!.IsValid)
                ExplorerDialog.Message(dialog, T("CheckBackup"), check.Deep is { } deep
                    ? T("BackupCheckOkDeep", when, check.FilesChecked, deep.FilesAuthenticated)
                    : T("BackupCheckOk", when, check.FilesChecked), allowLocked: true);
            else
                ExplorerDialog.Message(dialog, T("CheckBackup"), T("BackupCheckFailed", when, Environment.NewLine,
                    string.Join(Environment.NewLine, check.Problems.Take(20))), error: true, allowLocked: true);
        });
        dialog.Action(actions, T("RestoreBackupTo"), async () =>
        {
            VaultBackupSet set = Selected();
            if (context.Connection is null)
                throw new InvalidOperationException(T("RestoreNeedsUnlock"));
            if (ExplorerDialog.PickFolder(dialog, T("RestoreBackupTo"), "") is not { } picked)
                return;
            string destination = Directory.Exists(picked) && Directory.EnumerateFileSystemEntries(picked).Any()
                ? Path.Combine(picked, SafeFolderName($"{Path.GetFileName(Path.TrimEndingDirectorySeparator(context.VaultPath))} ({set.Id})"))
                : picked;
            string when = set.CreatedUtc.ToLocalTime().ToString("g", Culture);
            if (!ExplorerDialog.Message(dialog, T("RestoreBackupTo"), T("RestoreBackupConfirm", when, destination), T("RestoreBackupAction")))
                return;
            if (!ChooseBackupAccess(dialog, context, destination, out VaultConnectionOptions? restoreTo) || restoreTo is null)
                return;
            await dialog.RunAsync(T("RestoringBackup"), token => Task.Run(() =>
                context.Toolkit.RestoreBackupAsync(Target(), restoreTo, context.VaultId, set.Id, null, token), token));
            restored = new RestoredBackupLocation(destination, restoreTo.KeyPath);
            if (dialog.IsVisible)
                dialog.DialogResult = true;
        });

        dialog.Loaded += async (_, _) =>
        {
            try
            {
                await ReloadAsync();
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (Exception ex)
            {
                if (dialog.IsVisible)
                    ExplorerDialog.Message(dialog, T("Backups"), ExplorerDialog.DescribeError(ex), error: true, allowLocked: true);
            }
            Populate();
        };
        Populate();
        return ExplorerDialog.Show(owner, dialog, allowLocked: true) ? restored : null;
    }

    private static bool ChooseBackupAccess(Window owner, BackupDialogContext context, string? destination, out VaultConnectionOptions? selection)
    {
        VaultConnectionOptions session = context.Connection!;
        string title = destination is null ? T("CheckBackup") : T("RestoreBackupTo");
        var dialog = new ExplorerDialog(title, "Unlock", T("Continue"));
        string[] choices = destination is null
            ? [T("BackupUseSession"), T("BackupOtherCredentials"), T("BackupCheckHashes")]
            : [T("BackupUseSession"), T("BackupOtherCredentials")];
        ComboBox choice = dialog.Choice(T("BackupAccess"), choices);
        var fields = new StackPanel { Visibility = Visibility.Collapsed };
        dialog.Body.Children.Add(fields);
        PasswordField password = dialog.Password(T("VaultPassword"), fields);
        TextBox key = dialog.PathField(T("BackupKeyFileOptional"), session.KeyPath ?? "",
            value => ExplorerDialog.PickFile(dialog, T("SelectKeyContainer"), KeyFiles, value), fields);
        PasswordField keyPassword = dialog.Password(T("KeyPasswordOptional"), fields);
        choice.SelectionChanged += (_, _) => fields.Visibility = choice.SelectedIndex == 1 ? Visibility.Visible : Visibility.Collapsed;

        VaultConnectionOptions? access = null;
        dialog.AcceptAsync = () =>
        {
            if (choice.SelectedIndex == 0)
                access = session;
            else if (choice.SelectedIndex == 1)
                access = new VaultConnectionOptions(context.VaultPath, ExplorerDialog.Require(password.Value, T("VaultPasswordRequired")),
                    ExplorerDialog.Optional(key.Text), EmptyPassword(keyPassword), session.AllowUnencryptedKey);

            if (access is not null && destination is not null)
            {
                string? keyPath = access.KeyPath;
                if (choice.SelectedIndex == 0 || string.Equals(keyPath, session.KeyPath, StringComparison.OrdinalIgnoreCase))
                    keyPath = RestoreKeyPath(access, context.VaultPath, destination);
                access = access with { VaultPath = destination, KeyPath = keyPath };
            }
            return Task.FromResult(true);
        };
        bool accepted = ExplorerDialog.Show(owner, dialog);
        selection = accepted ? access : null;
        return accepted;
    }

    /// <summary>A key kept inside the vault folder has its copy in the restored folder; any other key is used as it is.</summary>
    private static string? RestoreKeyPath(VaultConnectionOptions connection, string vaultPath, string destination)
    {
        if (connection.KeyPath is not { } keyPath)
            return null;
        string key = Path.GetFullPath(keyPath);
        string vault = Path.TrimEndingDirectorySeparator(Path.GetFullPath(vaultPath));
        return key.StartsWith(vault + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
            ? Path.Combine(destination, Path.GetRelativePath(vault, key))
            : key;
    }

    private static string SafeFolderName(string name) =>
        string.Concat(name.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c));

    /// <summary>
    /// The backup when the vault is left: a small window with progress and "Skip". A failure is reported;
    /// closing goes on either way.
    /// </summary>
    internal static void RunLeaveBackup(Window owner, string target,
        Func<IProgress<VaultOperationProgress>, CancellationToken, Task<VaultBackupResult>> backup)
    {
        var dialog = new ExplorerDialog(T("Backup"), "History", T("Close"), T("BackupBeforeClosing", target), width: 480, cancel: null);
        dialog.AcceptEnabled = false;
        Exception? failure = null;
        dialog.Loaded += async (_, _) =>
        {
            var progress = new Progress<VaultOperationProgress>(value =>
            {
                if (value.Percentage is { } percent)
                    dialog.SetBusyText(T("BackingUpPercent", (int)percent));
            });
            try
            {
                await dialog.RunAsync(T("BackingUp"), token => Task.Run(() => backup(progress, token), token), cancelText: T("Skip"));
            }
            catch (OperationCanceledException)
            {
                // Skipped by the user.
            }
            catch (Exception ex)
            {
                failure = ex;
            }
            if (dialog.IsVisible)
                dialog.DialogResult = true;
        };
        ExplorerDialog.Show(owner, dialog, allowLocked: true);
        if (failure is not null)
            ExplorerDialog.Message(owner, T("Backup"), T("BackupFailed", ExplorerDialog.DescribeError(failure)), error: true, allowLocked: true);
    }
}
