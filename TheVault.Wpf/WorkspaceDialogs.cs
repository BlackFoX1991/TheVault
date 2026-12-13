using System.Diagnostics;
using TheVault.Api.Workspace;

namespace TheVault.Wpf;

internal sealed record WorkspaceRequest(string LocalPath, IReadOnlyList<string> Ignore, string OpenWith);

internal enum DeletionChoice { Approve, Restore, Later }

internal static partial class VaultDialogs
{
    /// <summary>Asks where a vault folder becomes a workspace, what to leave out, and what to open it with.</summary>
    internal static WorkspaceRequest? OpenWorkspace(Window owner, string vaultFolder, string suggestedPath)
    {
        var dialog = new ExplorerDialog(T("OpenAsWorkspace"), "Workspace", T("CreateWorkspace"), T("WorkspaceDescription"), width: 640);
        dialog.TextField(T("VaultFolder"), vaultFolder, readOnly: true);
        var local = dialog.PathField(T("WorkspaceFolder"), suggestedPath, value =>
            ExplorerDialog.PickFolder(dialog, T("WorkspaceFolder"), Directory.Exists(value) ? value : Path.GetDirectoryName(value) ?? value) is { } picked
                ? Path.Combine(picked, Path.GetFileName(suggestedPath))
                : null);
        var ignore = new TextBox
        {
            Text = string.Join(Environment.NewLine, WorkspaceIgnore.Defaults), AcceptsReturn = true, TextWrapping = TextWrapping.NoWrap,
            MinHeight = 96, MaxHeight = 150, VerticalScrollBarVisibility = ScrollBarVisibility.Auto
        };
        ignore.SetResourceReference(FrameworkElement.StyleProperty, "DialogTextBox");
        ExplorerDialog.AddField(dialog.Body, T("WorkspaceIgnore"), ignore);
        dialog.Body.Children.Add(ExplorerDialog.Note(T("WorkspaceIgnoreHint")));
        List<WorkspaceLauncher> launchers = WorkspaceLauncher.Available();
        var openWith = dialog.Choice(T("OpenWorkspaceWith"), [], 0);
        WorkspaceLauncher.Bind(dialog, openWith, launchers, launchers[0].Id);
        dialog.Body.Children.Add(ExplorerDialog.Note(T("WorkspacePlaintextNote")));

        WorkspaceRequest? result = null;
        dialog.AcceptAsync = () =>
        {
            string path = Path.GetFullPath(ExplorerDialog.Require(local.Text, T("WorkspaceFolderRequired")));
            if (Directory.Exists(path) && Directory.EnumerateFileSystemEntries(path).Any())
                throw new InvalidOperationException(T("WorkspaceFolderNotEmpty"));
            if (PlaintextFolders.LocationWarning(path) is { } warning &&
                !ExplorerDialog.Message(dialog, T("OpenAsWorkspace"), warning, T("UseAnyway"), warning: true))
                return Task.FromResult(false);
            string launcher = launchers[Math.Max(0, openWith.SelectedIndex)].Id;
            result = new WorkspaceRequest(path,
                ignore.Text.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries),
                launcher == WorkspaceLauncher.Other ? WorkspaceLauncher.None : launcher);
            return Task.FromResult(true);
        };
        return ExplorerDialog.Show(owner, dialog) ? result : null;
    }

    /// <summary>Lists the workspaces of the open vault with their state and the actions on them.</summary>
    internal static void ManageWorkspaces(MainWindow owner, WorkspaceManager manager)
    {
        var dialog = new ExplorerDialog(T("Workspaces"), "Workspace", T("Close"), T("WorkspacesDescription"), width: 820, cancel: null);
        DataGrid table = Table(T("Workspaces"), 230, (T("VaultFolder"), nameof(ActiveWorkspace.VaultFolder), 1.2),
            (T("WorkspaceFolder"), nameof(ActiveWorkspace.LocalPath), 2), (T("Status"), nameof(ActiveWorkspace.Status), 1.4));
        void Reload()
        {
            object? selected = table.SelectedItem;
            table.ItemsSource = manager.Active.ToList();
            table.SelectedItem = selected is ActiveWorkspace workspace && manager.Active.Contains(workspace) ? workspace : manager.Active.FirstOrDefault();
        }
        Reload();
        manager.Changed += Reload;
        dialog.Closed += (_, _) => manager.Changed -= Reload;
        dialog.Body.Children.Add(table);
        if (manager.Active.Count == 0)
            dialog.Body.Children.Add(ExplorerDialog.Note(T("NoWorkspaces")));

        ActiveWorkspace Selected() => table.SelectedItem as ActiveWorkspace ?? throw new InvalidOperationException(T("SelectWorkspace"));
        var actions = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
        dialog.Body.Children.Add(actions);
        dialog.Action(actions, T("OpenWith"), () =>
        {
            ActiveWorkspace workspace = Selected();
            List<WorkspaceLauncher> launchers = WorkspaceLauncher.Available(workspace.Workspace.State.OpenWith)
                .Where(launcher => launcher.Id != WorkspaceLauncher.None).ToList();
            var choose = new ExplorerDialog(T("OpenWith"), "External", T("Open"));
            var choice = choose.Choice(T("OpenWorkspaceWith"), [], 0);
            WorkspaceLauncher.Bind(choose, choice, launchers, workspace.Workspace.State.OpenWith);
            if (ExplorerDialog.Show(dialog, choose) && launchers[Math.Max(0, choice.SelectedIndex)].Id is var id && id != WorkspaceLauncher.Other)
            {
                workspace.Workspace.State.OpenWith = id;
                workspace.Workspace.State.Save(workspace.Workspace.StatePath);
                WorkspaceLauncher.Open(id, workspace.LocalPath);
            }
            return Task.CompletedTask;
        });
        dialog.Action(actions, T("ShowInExplorer"), () =>
        {
            WorkspaceLauncher.Open(WorkspaceLauncher.Explorer, Selected().LocalPath);
            return Task.CompletedTask;
        });
        dialog.Action(actions, T("SyncNow"), async () =>
        {
            ActiveWorkspace workspace = Selected();
            await manager.SyncNowAsync(workspace);
            if (workspace.LastReport is { DeletionApprovalNeeded: true })
                await owner.ResolveDeletionsAsync(workspace, dialog);
        });
        dialog.Action(actions, T("EndWorkspace"), async () =>
        {
            ActiveWorkspace workspace = Selected();
            if (!ExplorerDialog.Message(dialog, T("EndWorkspace"), T("EndWorkspaceConfirm", workspace.LocalPath), T("EndWorkspace"), warning: true))
                return;
            await manager.SyncNowAsync(workspace);
            if (workspace.Workspace.HasUnsyncedLocalChanges() &&
                !ExplorerDialog.Message(dialog, T("EndWorkspace"), T("WorkspaceUnsyncedChanges", workspace.LocalPath), T("DeleteAnyway"), warning: true))
                return;
            ReportBusyFiles(dialog, await manager.EndAsync(workspace, syncFirst: false));
        });
        dialog.Action(actions, T("DiscardWorkspace"), async () =>
        {
            ActiveWorkspace workspace = Selected();
            if (!ExplorerDialog.Message(dialog, T("DiscardWorkspace"), T("DiscardWorkspaceConfirm", workspace.LocalPath), T("DiscardWorkspace"), warning: true))
                return;
            ReportBusyFiles(dialog, await manager.EndAsync(workspace, syncFirst: false));
        });
        ExplorerDialog.Show(owner, dialog);
    }

    /// <summary>Many files were deleted in a workspace at once: delete them in the vault too, bring them back,
    /// or decide later.</summary>
    internal static DeletionChoice AskDeletions(Window owner, ActiveWorkspace workspace)
    {
        IReadOnlyList<string> pending = workspace.LastReport?.PendingDeletions ?? [];
        var dialog = new ExplorerDialog(T("WorkspaceDeletions"), "Delete", T("DeleteInVaultToo"), width: 640, cancel: T("Later"), destructive: true);
        string list = string.Join(Environment.NewLine, pending.Take(25)) + (pending.Count > 25 ? Environment.NewLine + "…" : "");
        dialog.Body.Children.Add(new TextBox
        {
            Text = T("WorkspaceDeletionsText", pending.Count, workspace.LocalPath, Environment.NewLine, list),
            IsReadOnly = true, TextWrapping = TextWrapping.Wrap, BorderThickness = new Thickness(0),
            Background = Brushes.Transparent, MaxHeight = 300, VerticalScrollBarVisibility = ScrollBarVisibility.Auto
        });
        DeletionChoice choice = DeletionChoice.Later;
        var actions = new WrapPanel();
        dialog.Body.Children.Add(actions);
        dialog.Action(actions, T("RestoreLocally"), () =>
        {
            choice = DeletionChoice.Restore;
            dialog.DialogResult = true;
            return Task.CompletedTask;
        });
        dialog.AcceptAsync = () =>
        {
            choice = DeletionChoice.Approve;
            return Task.FromResult(true);
        };
        return ExplorerDialog.Show(owner, dialog) || choice == DeletionChoice.Restore ? choice : DeletionChoice.Later;
    }

    /// <summary>Closing the app with workspaces open: end them (wipe the folders) or keep them for next time.</summary>
    internal static bool EndWorkspacesOnExit(Window owner, IReadOnlyList<ActiveWorkspace> workspaces, bool unsynced)
    {
        var dialog = new ExplorerDialog(T("Workspaces"), "Workspace", T("EndWorkspacesAndWipe"), width: 620, cancel: T("KeepWorkspaces"), destructive: true);
        dialog.Body.Children.Add(new TextBox
        {
            Text = T("WorkspacesOnExit", Environment.NewLine, string.Join(Environment.NewLine, workspaces.Select(workspace => workspace.LocalPath))),
            IsReadOnly = true, TextWrapping = TextWrapping.Wrap, BorderThickness = new Thickness(0),
            Background = Brushes.Transparent, MaxHeight = 220, VerticalScrollBarVisibility = ScrollBarVisibility.Auto
        });
        if (unsynced)
            dialog.Body.Children.Add(ExplorerDialog.Note(T("WorkspacesUnsyncedOnExit")));
        return ExplorerDialog.Show(owner, dialog, allowLocked: true);
    }

    /// <summary>Workspaces left behind by a crash (not kept on purpose): keep them (they continue when their
    /// vault is opened) or wipe them now.</summary>
    internal static void ReportStoredWorkspaces(MainWindow owner, IReadOnlyList<StoredWorkspace> stored)
    {
        var dialog = new ExplorerDialog(T("LeftoverWorkspaces"), "Workspace", T("WipeWorkspaces"), width: 680, cancel: T("KeepWorkspaces"), destructive: true);
        IEnumerable<string> lines = stored.Select(item =>
        {
            bool changed;
            try { changed = VaultWorkspace.Load(item.StatePath).HasUnsyncedLocalChanges(); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or System.Text.Json.JsonException) { changed = false; }
            return $"{item.State.LocalPath}  ←  {item.State.VaultLocation} {item.State.VaultFolder}" + (changed ? "  " + T("WorkspaceHasChanges") : "");
        });
        dialog.Body.Children.Add(new TextBox
        {
            Text = T("LeftoverWorkspacesText", Environment.NewLine, string.Join(Environment.NewLine, lines)),
            IsReadOnly = true, TextWrapping = TextWrapping.Wrap, BorderThickness = new Thickness(0),
            Background = Brushes.Transparent, MaxHeight = 260, VerticalScrollBarVisibility = ScrollBarVisibility.Auto
        });
        var actions = new WrapPanel();
        dialog.Body.Children.Add(actions);
        dialog.Action(actions, T("OpenFolder"), () =>
        {
            foreach (StoredWorkspace item in stored.Take(5))
                if (Directory.Exists(item.State.LocalPath))
                    Process.Start(new ProcessStartInfo("explorer.exe") { ArgumentList = { item.State.LocalPath }, UseShellExecute = false })?.Dispose();
            return Task.CompletedTask;
        });
        dialog.AcceptAsync = async () =>
        {
            var busy = new List<string>();
            await Task.Run(() =>
            {
                foreach (StoredWorkspace item in stored)
                    busy.AddRange(WorkspaceManager.Wipe(item));
            });
            ReportBusyFiles(dialog, busy);
            return true;
        };
        ExplorerDialog.Show(owner, dialog, allowLocked: true);
    }

    private static void ReportBusyFiles(Window owner, IReadOnlyList<string> busy)
    {
        if (busy.Count > 0)
            ExplorerDialog.Message(owner, T("Workspaces"), T("WorkspaceFilesBusy", Environment.NewLine,
                string.Join(Environment.NewLine, busy.Take(10))), warning: true);
    }
}
