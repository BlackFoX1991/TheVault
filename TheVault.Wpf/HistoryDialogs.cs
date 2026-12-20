namespace TheVault.Wpf;

internal static partial class VaultDialogs
{
    private sealed record VersionRow(VaultVersionView Version, bool Signed)
    {
        public string Number => Version.Number.ToString(Culture);
        public string When => ExplorerEntry.FormatTimestamp(Version.WrittenUtc);
        public string By => Version.WrittenByName ?? Version.WrittenBy ?? "—";
        public string Size => ExplorerEntry.FormatBytes(Version.Size);
        public string Access => Version.CanRead ? "" : T("VersionNotReadable");
        public string Signature => Signed ? DescribeContent(Version.ContentStatus) : "—";
    }

    /// <summary>
    /// The earlier versions of a file: open one read-only, export it, make it current again, or delete it.
    /// Returns whether the vault changed (restore or delete).
    /// </summary>
    internal static bool Versions(Window owner, IVaultClient client, VaultFileHistoryView history, bool canWrite, bool canDelete,
        Func<int, CancellationToken, Task> open)
    {
        string name = Path.GetFileName(history.Path);
        var dialog = new ExplorerDialog(T("VersionsOf", name), "History", T("Close"), T("VersionsDescription"), width: 760, cancel: null);
        TextBlock current = ExplorerDialog.Note("");
        dialog.Body.Children.Add(current);
        DataGrid table = Table(T("Versions"), 300, (T("VersionColumn"), nameof(VersionRow.Number), 0.5), (T("Modified"), nameof(VersionRow.When), 1.3),
            (T("ModifiedBy"), nameof(VersionRow.By), 1), (T("Size"), nameof(VersionRow.Size), 0.8), (T("Access"), nameof(VersionRow.Access), 1.2),
            (T("SignatureColumn"), nameof(VersionRow.Signature), 1.1));
        dialog.Body.Children.Add(table);
        TextBlock empty = ExplorerDialog.Note(T("NoVersions"));
        dialog.Body.Children.Add(empty);
        bool changed = false;

        void Populate()
        {
            current.Text = T("CurrentVersion", ExplorerEntry.FormatTimestamp(history.CurrentWrittenUtc),
                history.CurrentWrittenByName ?? history.CurrentWrittenBy ?? "—", ExplorerEntry.FormatBytes(history.CurrentSize))
                + (history.PermissionsSigned ? " — " + DescribeContent(history.CurrentContentStatus) : "");
            table.ItemsSource = history.Versions.Select(version => new VersionRow(version, history.PermissionsSigned)).ToList();
            if (history.Versions.Count > 0)
                table.SelectedIndex = 0;
            empty.Visibility = history.Versions.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        }
        VaultVersionView Selected() => (table.SelectedItem as VersionRow)?.Version ?? throw new InvalidOperationException(T("SelectVersion"));
        VaultVersionView Readable()
        {
            VaultVersionView version = Selected();
            return version.CanRead ? version : throw new UnauthorizedAccessException(T("VersionNotReadableHint"));
        }
        async Task ReloadAsync() => await dialog.RunAsync(T("ReadingVersions"), async token =>
            history = await Task.Run(() => client.GetHistoryAsync(history.Path, token), token));

        var actions = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
        dialog.Body.Children.Add(actions);
        dialog.Action(actions, T("Open"), async () =>
        {
            int number = Readable().Number;
            await dialog.RunAsync(T("DecryptingToOpen"), token => open(number, token));
        });
        dialog.Action(actions, T("ExportAction"), async () =>
        {
            VaultVersionView version = Readable();
            string suggested = $"{Path.GetFileNameWithoutExtension(name)} ({T("VersionNumber", version.Number)}){Path.GetExtension(name)}";
            if (ExplorerDialog.PickFile(dialog, T("ExportVersion"), T("AllFilesFilter"), MainWindow.SafeFileName(suggested), save: true) is not { } file)
                return;
            if (File.Exists(file) && !ExplorerDialog.Message(dialog, T("ExportVersion"), T("CsvExistsConfirm", file), T("OverwriteFile"), warning: true))
                return;
            await dialog.RunAsync(T("ExportingVersion"), token => Task.Run(() => client.ExportVersionAsync(history.Path, version.Number, file,
                new VaultExecutionOptions { CancellationToken = token }), token));
        }).IsEnabled = history.Versions.Count > 0;
        if (canWrite)
        {
            dialog.Action(actions, T("RestoreVersion"), async () =>
            {
                VaultVersionView version = Readable();
                if (!ExplorerDialog.Message(dialog, T("RestoreVersion"), T("RestoreVersionConfirm", ExplorerEntry.FormatTimestamp(version.WrittenUtc), name), T("RestoreVersion")))
                    return;
                await dialog.RunAsync(T("RestoringVersion"), token => Task.Run(() => client.RestoreVersionAsync(history.Path, version.Number,
                    new VaultExecutionOptions { CancellationToken = token }), token), canCancel: false);
                changed = true;
                await ReloadAsync();
                Populate();
            });
        }
        if (canDelete)
        {
            dialog.Action(actions, T("DeleteVersion"), async () =>
            {
                VaultVersionView version = Selected();
                if (!ExplorerDialog.Message(dialog, T("DeleteVersion"), T("DeleteVersionConfirm", ExplorerEntry.FormatTimestamp(version.WrittenUtc)), T("PermanentDelete"), warning: true))
                    return;
                await dialog.RunAsync(T("DeletingVersion"), token => Task.Run(() => client.DeleteVersionAsync(history.Path, version.Number,
                    new VaultExecutionOptions { CancellationToken = token }), token), canCancel: false);
                changed = true;
                await ReloadAsync();
                Populate();
            });
        }
        Populate();
        ExplorerDialog.Show(owner, dialog);
        return changed;
    }

    /// <summary>Asks for a folder in the vault (a vault path such as /root/docs).</summary>
    internal static string? ChooseVaultFolder(Window owner, string title, string initial)
    {
        var dialog = new ExplorerDialog(title, "FolderOpen", T("Choose"));
        var input = dialog.TextField(T("TargetVaultFolder"), initial);
        string? result = null;
        dialog.AcceptAsync = () =>
        {
            result = ValidateVaultPath(input.Text);
            return Task.FromResult(true);
        };
        return ExplorerDialog.Show(owner, dialog) ? result : null;
    }

    private sealed record TrashRow(VaultTrashEntry Entry)
    {
        public string Name => Entry.Name;
        public string Location => Entry.OriginalPath;
        public string When => ExplorerEntry.FormatTimestamp(Entry.DeletedUtc);
        public string By => Entry.DeletedByName;
        public string Size => Entry.Type == "dir" ? T("TrashFolderSize", Entry.ItemCount - 1, ExplorerEntry.FormatBytes(Entry.TotalSize)) : ExplorerEntry.FormatBytes(Entry.TotalSize);
    }

    /// <summary>
    /// The trash: restore an item (where it was, or into another folder), delete it for good, or (owner)
    /// empty the trash. Returns whether the vault changed.
    /// </summary>
    internal static bool Trash(Window owner, IVaultClient client, IReadOnlyList<VaultTrashEntry> entries, bool isOwner, int trashDays,
        string currentFolder)
    {
        var dialog = new ExplorerDialog(T("Trash"), "Delete", T("Close"), T("TrashDescription", trashDays), width: 900, cancel: null);
        DataGrid table = Table(T("Trash"), 320, (T("Name"), nameof(TrashRow.Name), 1), (T("OriginalLocation"), nameof(TrashRow.Location), 2),
            (T("DeletedOn"), nameof(TrashRow.When), 1.1), (T("DeletedBy"), nameof(TrashRow.By), 0.9), (T("Size"), nameof(TrashRow.Size), 1));
        table.SelectionMode = DataGridSelectionMode.Extended;
        dialog.Body.Children.Add(table);
        TextBlock empty = ExplorerDialog.Note(T("TrashEmpty"));
        dialog.Body.Children.Add(empty);
        bool changed = false;

        void Populate()
        {
            table.ItemsSource = entries.Select(entry => new TrashRow(entry)).ToList();
            if (entries.Count > 0)
                table.SelectedIndex = 0;
            empty.Visibility = entries.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        }
        List<VaultTrashEntry> Selected()
        {
            List<VaultTrashEntry> selected = table.SelectedItems.OfType<TrashRow>().Select(row => row.Entry).ToList();
            return selected.Count > 0 ? selected : throw new InvalidOperationException(T("SelectTrashItem"));
        }
        async Task ChangeAsync(string status, Func<CancellationToken, Task> work)
        {
            try
            {
                await dialog.RunAsync(status, work, canCancel: false);
            }
            finally
            {
                changed = true;
                await dialog.RunAsync(T("ReadingTrash"), async token => entries = await Task.Run(() => client.GetTrashAsync(token), token));
                Populate();
            }
        }
        async Task RestoreAsync(string? folder)
        {
            List<VaultTrashEntry> selected = Selected();
            var restored = new List<string>();
            await ChangeAsync(T("RestoringFromTrash"), async token =>
            {
                foreach (VaultTrashEntry entry in selected)
                    restored.Add(await Task.Run(() => client.RestoreFromTrashAsync(entry.Id, folder, token), token));
            });
            List<string> renamed = restored.Where((path, index) => folder is null && path != selected[index].OriginalPath).ToList();
            if (renamed.Count > 0)
                ExplorerDialog.Message(dialog, T("Trash"), T("RestoredUnderNewName", Environment.NewLine, string.Join(Environment.NewLine, renamed)));
        }

        var actions = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
        dialog.Body.Children.Add(actions);
        dialog.Action(actions, T("RestoreFromTrash"), () => RestoreAsync(null));
        dialog.Action(actions, T("RestoreToFolder"), async () =>
        {
            Selected();
            if (ChooseVaultFolder(dialog, T("RestoreToFolder"), currentFolder) is { } folder)
                await RestoreAsync(folder);
        });
        dialog.Action(actions, T("DeletePermanentlyAction"), async () =>
        {
            List<VaultTrashEntry> selected = Selected();
            if (selected.Any(entry => !entry.CanPurge))
                throw new UnauthorizedAccessException(T("TrashPurgeDenied"));
            string message = selected.Count == 1 ? T("DeleteSingleConfirm", selected[0].Name) : T("DeleteManyConfirm", selected.Count);
            if (!ExplorerDialog.Message(dialog, T("DeletePermanently"), message, T("PermanentDelete"), warning: true))
                return;
            await ChangeAsync(T("DeletingItems"), async token =>
            {
                foreach (VaultTrashEntry entry in selected)
                    await Task.Run(() => client.PurgeFromTrashAsync(entry.Id, token), token);
            });
        });
        if (isOwner)
        {
            dialog.Action(actions, T("EmptyTrash"), async () =>
            {
                if (entries.Count == 0 || !ExplorerDialog.Message(dialog, T("EmptyTrash"), T("EmptyTrashConfirm", entries.Count), T("EmptyTrash"), warning: true))
                    return;
                await ChangeAsync(T("EmptyingTrash"), token => Task.Run(() => client.EmptyTrashAsync(token), token));
            });
        }
        Populate();
        ExplorerDialog.Show(owner, dialog);
        return changed;
    }
}
