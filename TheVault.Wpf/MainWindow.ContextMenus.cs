using System.Windows.Automation;
using System.Windows.Controls.Primitives;

namespace TheVault.Wpf;

public partial class MainWindow
{
    private void ListingMenuOpening(object sender, ContextMenuEventArgs e)
    {
        var owner = (FrameworkElement)sender;
        var view = owner as ItemsControl;
        var menu = owner.ContextMenu;
        if (!Browsing)
        {
            e.Handled = true;
            return;
        }

        bool keyboard = e.CursorLeft == -1 && e.CursorTop == -1;
        var selection = ActiveSelection;
        bool onEntries = view is not null && keyboard && selection.Count != 0;
        if (view is not null && !keyboard && e.OriginalSource is DependencyObject source)
        {
            DataGridCell? cell = null;
            for (DependencyObject? element = source; element is not null && element != view; element = MenuSourceParent(element))
            {
                if (element is DataGridColumnHeader or ScrollBar)
                {
                    e.Handled = true;
                    return;
                }
                cell ??= element as DataGridCell;
            }

            if (ItemsControl.ContainerFromElement(view, source) is FrameworkElement { DataContext: ExplorerEntry entry } container)
            {
                onEntries = true;
                if (!selection.Contains(entry))
                {
                    // Set the selection before opening the popup so its actions use the clicked entry.
                    selection.Clear();
                    selection.Add(entry);
                    if (view is DataGrid grid && (cell?.Column ?? grid.CurrentColumn ?? grid.Columns.FirstOrDefault()) is { } column)
                        grid.CurrentCell = new DataGridCellInfo(entry, column);
                    (cell is not null ? cell : container).Focus();
                }
            }
        }

        var selected = SingleSelected();
        if (keyboard && selected is not null && view?.ItemContainerGenerator.ContainerFromItem(selected) is UIElement row)
            menu.PlacementTarget = row;
        else
            menu.ClearValue(ContextMenu.PlacementTargetProperty);

        menu.Items.Clear();
        if (onEntries)
        {
            menu.Tag = selected?.DisplayName ?? T("SelectedItemsMenu", selection.Count);
            bool editable = selected?.Source.CanWrite == true;
            AddMenuGroup(menu,
            [
                new("OpenItem", T("Open"), selected?.IsDirectory == true ? "FolderOpen" : "File", T("KeyEnter")),
                new("OpenWith", T("OpenWith"), "External"),
                new("EditText", editable ? T("EditText") : T("ViewText"), editable ? "Edit" : "File"),
                new("Versions", T("VersionsMenu"), "History"),
                new("OpenWorkspace", T("OpenAsWorkspaceAction"), "Workspace")
            ]);
            AddMenuGroup(menu,
            [
                new("Cut", T("Cut"), "Cut", T("KeyCut")),
                new("Copy", T("Copy"), "Copy", T("KeyCopy")),
                new("Rename", T("RenameAction"), "Edit", "F2"),
                new("MoveTo", T("MoveToAction"), "Move"),
                new("CopyTo", T("CopyToAction"), "Copy"),
                new("Export", T("ExportAction"), "Export")
            ]);
            AddMenuGroup(menu,
            [
                new("Properties", T("Properties"), "Info", T("KeyAltEnter")),
                new("Permissions", T("Permissions"), "Key"),
                new("ConfirmContent", T("ConfirmContentAction"), "Shield"),
                new("ItemJournal", T("JournalMenu"), "Journal")
            ]);
            AddMenuGroup(menu,
            [
                new("Delete", _session?.Overview.TrashDays == 0 ? T("DeleteAction") : T("MoveToTrashAction"), "Delete", T("KeyDelete")),
                new("DeletePermanently", T("DeletePermanentlyAction"), "Delete", T("KeyShiftDelete"))
            ]);
        }
        else
        {
            menu.Tag = null;
            AddMenuGroup(menu,
            [
                new("NewFolder", T("NewFolderAction"), "FolderAdd"),
                new("NewText", T("NewTextAction"), "FileAdd"),
                new("Paste", T("Paste"), "Paste", T("KeyPaste"))
            ]);
            AddMenuGroup(menu,
            [
                new("ImportFiles", T("ImportFilesAction"), "Import"),
                new("ImportFolder", T("ImportFolderAction"), "FolderImport"),
                new("OpenWorkspace", T("OpenFolderAsWorkspaceAction"), "Workspace")
            ]);
            AddMenuGroup(menu,
            [
                new("ClearFilter", T("ClearFilter"), "Filter"),
                new("Refresh", T("Refresh"), "Refresh", "F5")
            ]);
        }

        AutomationProperties.SetName(menu, menu.Tag is string target ? T("ItemActions", target) : T("FolderActions"));
        e.Handled = menu.Items.Count == 0;
    }

    private void FolderMenuOpening(object sender, ContextMenuEventArgs e)
    {
        var tree = (TreeView)sender;
        if (!Browsing)
        {
            e.Handled = true;
            return;
        }

        TreeViewItem? target = null;
        for (var element = e.OriginalSource as DependencyObject; element is not null && element != tree; element = MenuSourceParent(element))
        {
            if (element is ScrollBar)
            {
                e.Handled = true;
                return;
            }
            if (element is TreeViewItem item)
            {
                target = item;
                break;
            }
        }

        bool keyboard = e.CursorLeft == -1 && e.CursorTop == -1;
        ExplorerFolder? folder = target?.DataContext as ExplorerFolder ?? (keyboard ? tree.SelectedItem as ExplorerFolder : null);
        if (keyboard && target is not null)
            tree.ContextMenu.PlacementTarget = target;
        else
            tree.ContextMenu.ClearValue(ContextMenu.PlacementTargetProperty);

        var menu = tree.ContextMenu;
        menu.Items.Clear();
        menu.Tag = null;
        if (folder is { IsPlaceholder: false })
        {
            menu.Tag = folder.Name;
            AddMenuGroup(menu, [new("GoTo", T("OpenFolder"), "FolderOpen")], folder.Path);
            AddMenuGroup(menu,
            [
                new("TreeNewFolder", T("NewSubfolder"), "FolderAdd"),
                new("TreePaste", T("PasteHere"), "Paste"),
                new("TreeImportFiles", T("ImportFilesHere"), "Import"),
                new("TreeImportFolder", T("ImportFolderHere"), "FolderImport")
            ], folder);
            AddMenuGroup(menu, [new("TreeOpenWorkspace", T("OpenAsWorkspaceAction"), "Workspace")], folder);
            AddMenuGroup(menu,
            [
                new("TreeProperties", T("Properties"), "Info"),
                new("TreePermissions", T("Permissions"), "Key"),
                new("TreeJournal", T("JournalMenu"), "Journal")
            ], folder);
        }
        AddMenuGroup(menu, [new("Refresh", T("RefreshTree"), "Refresh", "F5")]);
        AutomationProperties.SetName(menu, menu.Tag is string name ? T("FolderActionsFor", name) : T("FolderTree"));
        e.Handled = menu.Items.Count == 0;
    }

    private void AddMenuGroup(ContextMenu menu, ReadOnlySpan<MenuAction> actions, object? parameter = null)
    {
        bool separatorNeeded = menu.Items.Count != 0;
        foreach (var action in actions)
        {
            ICommand command = Commands[action.Command];
            if (!command.CanExecute(parameter)) continue;

            if (separatorNeeded)
            {
                var separator = new Separator();
                separator.SetResourceReference(StyleProperty, "ExplorerMenuSeparator");
                menu.Items.Add(separator);
                separatorNeeded = false;
            }
            var item = new MenuItem
            {
                Header = action.Label,
                InputGestureText = action.Shortcut,
                Icon = new Image { Source = IconResource(action.Icon), Width = 17, Height = 17 },
                Command = command,
                CommandParameter = parameter
            };
            item.SetResourceReference(StyleProperty, action.Command == "Delete" ? "ExplorerDangerMenuItem" : "ExplorerMenuItem");
            menu.Items.Add(item);
        }
    }

    private void ListingPreviewKeyDown(object sender, KeyEventArgs e)
    {
        Key key = e.Key == Key.System ? e.SystemKey : e.Key;
        var view = (ItemsControl)sender;
        if (key != Key.Enter || e.OriginalSource is not DependencyObject source ||
            (source != view && ItemsControl.ContainerFromElement(view, source) is null))
            return;

        ICommand? command = Keyboard.Modifiers switch
        {
            ModifierKeys.None => Commands["OpenItem"],
            ModifierKeys.Alt => Commands["Properties"],
            _ => null
        };
        if (command?.CanExecute(null) == true)
        {
            e.Handled = true;
            command.Execute(null);
        }
    }

    private static DependencyObject? MenuSourceParent(DependencyObject element) => element switch
    {
        Visual visual => VisualTreeHelper.GetParent(visual),
        FrameworkContentElement content => content.Parent,
        _ => null
    };

    private readonly record struct MenuAction(string Command, string Label, string Icon, string Shortcut = "");
}
