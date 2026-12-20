using System.Windows.Automation;
using System.Windows.Data;
using TheVault.Vfs;

namespace TheVault.Wpf;

internal static partial class VaultDialogs
{
    internal static string? NewFolder(Window owner)
    {
        var dialog = new ExplorerDialog(T("NewFolder"), "FolderAdd", T("Create"));
        var field = dialog.TextField(T("FolderName"));
        string? result = null;
        dialog.AcceptAsync = () =>
        {
            result = ValidateName(field.Text);
            return Task.FromResult(true);
        };
        return ExplorerDialog.Show(owner, dialog) ? result : null;
    }

    internal static string? Destination(Window owner, PathOperationMode mode, string source)
    {
        string sourceName = VaultPathUtility.GetName(source);
        string parent = VaultPathUtility.GetParent(source);
        string action = mode switch { PathOperationMode.Rename => T("Rename"), PathOperationMode.Move => T("Move"), _ => T("Copy") };
        string extension = Path.GetExtension(sourceName);
        string stem = Path.GetFileNameWithoutExtension(sourceName);
        string existing = mode switch
        {
            PathOperationMode.Rename => sourceName,
            PathOperationMode.Move => source,
            _ => VaultPathUtility.Combine(parent, stem.Length == 0 ? T("CopyName", sourceName) : T("CopyNameExtension", stem, extension))
        };
        var dialog = new ExplorerDialog(action, mode == PathOperationMode.Copy ? "Copy" : mode == PathOperationMode.Move ? "Move" : "Edit", action);
        dialog.TextField(T("Source"), source, readOnly: true);
        var input = dialog.TextField(mode == PathOperationMode.Rename ? T("NewName") : T("DestinationVaultPath"), existing);
        if (mode == PathOperationMode.Rename)
        {
            var preview = dialog.TextField(T("DestinationVaultPath"), source, readOnly: true);
            input.TextChanged += (_, _) => preview.Text = VaultPathUtility.Combine(parent, input.Text);
        }
        string? target = null;
        dialog.AcceptAsync = () =>
        {
            string candidate = mode == PathOperationMode.Rename ? VaultPathUtility.Combine(parent, ValidateName(input.Text)) : input.Text;
            target = ValidateVaultPath(candidate);
            if (string.Equals(target, source, StringComparison.Ordinal))
                throw new ArgumentException(T("SameDestination"));
            return Task.FromResult(true);
        };
        return ExplorerDialog.Show(owner, dialog) ? target : null;
    }

    internal static void Users(Window owner, IReadOnlyList<VaultUserView> users)
    {
        var dialog = new ExplorerDialog(T("VaultUsers"), "Users", T("Close"), width: 680, cancel: null);
        DataGrid grid = Table(T("VaultUsers"), 260, (T("Name"), nameof(VaultUserView.Name), 1), (T("KeyId"), nameof(VaultUserView.Id), 2));
        grid.ItemsSource = users;
        dialog.Body.Children.Add(grid);
        ExplorerDialog.Show(owner, dialog);
    }

    internal static bool Properties(Window owner, IVaultClient client, VaultNodeDetails details, bool permissions)
    {
        var dialog = new ExplorerDialog(T("Properties"), "Info", T("Close"), details.Name, 770, cancel: null);
        var tabs = ExplorerDialog.Tabs();
        var overview = new StackPanel { Margin = new Thickness(12) };
        var shares = new StackPanel { Margin = new Thickness(12) };
        tabs.Items.Add(new TabItem { Header = T("General"), Content = overview });
        tabs.Items.Add(new TabItem { Header = T("Permissions"), Content = shares });
        dialog.Body.Children.Add(tabs);
        // One row more for files in vaults with signed contents (the content signature).
        var detailsGrid = Table(T("FileProperties"), details.ContentStatus is null ? 318 : 354,
            (T("Property"), nameof(ExplorerInfo.Label), 1), (T("Value"), nameof(ExplorerInfo.Value), 3));
        overview.Children.Add(detailsGrid);
        var rightsGrid = Table(T("Permissions"), 214, (T("User"), nameof(PermissionRow.Name), 1), (T("KeyId"), nameof(PermissionRow.Id), 1),
            (T("Rights"), nameof(PermissionRow.Rights), 2), (T("Source"), nameof(PermissionRow.Source), 1), (T("GrantedBy"), nameof(PermissionRow.GrantedBy), 1));
        shares.Children.Add(rightsGrid);
        bool changed = false;
        VaultNodeDetails current = details;
        Button? grant = null;
        Button? revoke = null;
        grant = dialog.Action(shares, T("GrantAccessAction"), async () =>
        {
            var request = Grant(dialog, current.Path);
            if (request is not null)
            {
                await dialog.RunAsync(T("SavingPermissions"), async token =>
                {
                    current = await Task.Run(() => client.GrantAsync(current.Path, request.PublicKeyPath,
                        request.RightsText, request.DisplayName, token), token);
                    changed = true;
                });
                Populate();
            }
        });
        revoke = dialog.Action(shares, T("RevokeAccessAction"), async () =>
        {
            if (rightsGrid.SelectedItem is not PermissionRow { IsDirect: true } row)
            {
                ExplorerDialog.Message(dialog, T("RevokeAccess"), T("RevokeSelectDirect"));
                return;
            }

            if (!ExplorerDialog.Message(dialog, T("RevokeAccess"), T("RevokeAccessConfirm", row.Name, current.Path), T("Revoke"), warning: true))
                return;
            await dialog.RunAsync(T("RevokingPermissions"), async token =>
            {
                current = await Task.Run(() => client.RevokeAsync(current.Path, row.Id, token), token);
                changed = true;
            });
            Populate();
        });
        dialog.Action(shares, T("Refresh"), async () =>
        {
            await dialog.RunAsync(T("ReadingPermissions"), async token =>
                current = await Task.Run(() => client.GetNodeDetailsAsync(current.Path, token), token));
            Populate();
        });
        void Populate()
        {
            detailsGrid.ItemsSource = new ExplorerInfo[]
            {
                new(T("Path"), current.Path), new(T("Name"), current.Name), new(T("Type"), current.Type == "dir" ? T("Folder") : T("File")),
                new(T("ParentFolder"), current.ParentPath), new(T("Size"), current.Type == "dir" ? "—" : ExplorerEntry.FormatBytes(current.Size)),
                new(T("Created"), ExplorerEntry.FormatTimestamp(current.CreatedUtc)), new(T("Modified"), ExplorerEntry.FormatTimestamp(current.ModifiedUtc)),
                new(T("EffectiveRights"), string.Join(", ", new (bool Enabled, string Name)[]
                {
                    (current.CanList, T("ListContents")), (current.CanRead, T("Read")), (current.CanWrite, T("Write")),
                    (current.CanGrant, T("Grant")), (current.CanDelete, T("Delete"))
                }.Where(right => right.Enabled).Select(right => right.Name)))
            }.Concat(current.ContentStatus is { } status
                ? [new ExplorerInfo(T("ContentSignature"), DescribeContent(current, status))]
                : []).ToArray();
            var userNames = StringComparer.Create(Culture, ignoreCase: true);
            rightsGrid.ItemsSource = current.DirectPermissions.OrderBy(right => right.UserName, userNames)
                .Select(right => new PermissionRow(right, T("Direct"), IsDirect: true))
                .Concat(current.InheritedPermissions.OrderBy(right => right.UserName, userNames)
                    .Select(right => new PermissionRow(right, string.IsNullOrWhiteSpace(right.Source) || right.Source == "Inherited" ? T("Inherited") : right.Source, IsDirect: false))).ToList();
            if (grant is not null) grant.IsEnabled = current.CanGrant;
            if (revoke is not null) revoke.IsEnabled = current.CanGrant;
        }
        Populate();
        tabs.SelectedIndex = permissions ? 1 : 0;
        ExplorerDialog.Show(owner, dialog);
        return changed;
    }

    private static GrantPermissionRequest? Grant(Window owner, string path)
    {
        var dialog = new ExplorerDialog(T("GrantAccess"), "Key", T("Grant"), path);
        var key = dialog.PathField(T("PublicKey"), "", value => ExplorerDialog.PickFile(dialog, T("SelectPublicKey"), PublicKeys, value));
        var name = dialog.TextField(T("OptionalName"));
        var rights = new (string Value, CheckBox Field)[]
        {
            ("read", ExplorerDialog.Check(dialog.Body, T("Read"), true)), ("write", ExplorerDialog.Check(dialog.Body, T("Write"))),
            ("create", ExplorerDialog.Check(dialog.Body, T("CreateRight"))), ("list", ExplorerDialog.Check(dialog.Body, T("ListContents"))),
            ("delete", ExplorerDialog.Check(dialog.Body, T("Delete"))), ("admin", ExplorerDialog.Check(dialog.Body, T("Manage"))),
            ("owner", ExplorerDialog.Check(dialog.Body, T("Owner")))
        };
        GrantPermissionRequest? request = null;
        dialog.AcceptAsync = () =>
        {
            string keyPath = FullFilePath(key.Text, T("PublicKeyPathRequired"));
            if (!File.Exists(keyPath)) throw new FileNotFoundException(T("PublicKeyNotFound"));
            string[] selected = rights.Where(right => right.Field.IsChecked == true).Select(right => right.Value).ToArray();
            if (selected.Length == 0) throw new ArgumentException(T("RightsRequired"));
            request = new GrantPermissionRequest(keyPath, name.Text, selected);
            return Task.FromResult(true);
        };
        return ExplorerDialog.Show(owner, dialog) ? request : null;
    }

    private sealed record PermissionRow(VaultPermissionView Permission, string Source, bool IsDirect)
    {
        public string Name => Permission.UserName;
        public string Id => Permission.UserId;
        public string Rights => string.Join(", ", Permission.Rights.Select(RightName))
            + (Permission.IsValid ? "" : " — " + T("GrantInvalid"));
        public string GrantedBy => Permission.GrantedByName is not { } by ? "—"
            : Permission.CreatorGrant ? T("GrantedByCreator", by) : by;
    }

    /// <summary>"Signed by Bob", "Confirmed by owner", "Not signed", "Signature invalid".</summary>
    internal static string DescribeContent(VaultNodeDetails details, VaultContentStatus status) => status switch
    {
        VaultContentStatus.Valid => T("ContentSignedBy", details.WrittenByName ?? details.WrittenBy ?? "—"),
        VaultContentStatus.Endorsed => T("ContentConfirmedBy", details.ConfirmedBy.Count > 0 ? string.Join(", ", details.ConfirmedBy) : "—"),
        VaultContentStatus.Unsigned => T("ContentUnsigned"),
        _ => T("ContentInvalid")
    };

    internal static string DescribeContent(VaultContentStatus status) => status switch
    {
        VaultContentStatus.Valid => T("ContentSigned"),
        VaultContentStatus.Endorsed => T("ContentConfirmed"),
        VaultContentStatus.Unsigned => T("ContentUnsigned"),
        _ => T("ContentInvalid")
    };

    internal static string RightName(string right) => right switch
    {
        "read" => T("Read"), "write" => T("Write"), "create" => T("CreateRight"), "list" => T("ListContents"),
        "delete" => T("Delete"), "admin" => T("Manage"), "owner" => T("Owner"), _ => right
    };

    private static DataGrid Table(string accessibleName, double height, params (string Header, string Member, double Weight)[] columns)
    {
        var table = new DataGrid { Height = height, AutoGenerateColumns = false, IsReadOnly = true, CanUserAddRows = false,
            SelectionMode = DataGridSelectionMode.Single, SelectionUnit = DataGridSelectionUnit.FullRow,
            HeadersVisibility = DataGridHeadersVisibility.Column, GridLinesVisibility = DataGridGridLinesVisibility.None,
            AlternationCount = 2 };
        table.SetResourceReference(Control.BorderBrushProperty, "BorderBrush");
        table.SetResourceReference(Control.BackgroundProperty, "RowBrush");
        table.SetResourceReference(DataGrid.RowBackgroundProperty, "RowBrush");
        table.SetResourceReference(DataGrid.AlternatingRowBackgroundProperty, "AlternateRowBrush");
        table.SetResourceReference(DataGrid.RowStyleProperty, "FileRow");
        table.SetResourceReference(DataGrid.CellStyleProperty, "FileCell");
        table.SetResourceReference(DataGrid.ColumnHeaderStyleProperty, "FileColumn");
        AutomationProperties.SetName(table, accessibleName);
        foreach (var column in columns)
        {
            var textStyle = new Style(typeof(TextBlock));
            textStyle.Setters.Add(new Setter(TextBlock.TextTrimmingProperty, TextTrimming.CharacterEllipsis));
            textStyle.Setters.Add(new Setter(FrameworkElement.ToolTipProperty, new Binding(column.Member)));
            table.Columns.Add(new DataGridTextColumn { Header = column.Header, Binding = new Binding(column.Member), ElementStyle = textStyle,
                Width = new DataGridLength(column.Weight, DataGridLengthUnitType.Star), MinWidth = 75 });
        }
        return table;
    }

    private static string ValidateName(string text)
    {
        if (!WindowsNameValidator.TryValidateName(text, out _))
            throw new ArgumentException(T("InvalidWindowsName"));
        return text.Trim();
    }

    internal static string ValidateVaultPath(string text)
    {
        if (!WindowsNameValidator.TryValidateRelativePath(text, out _))
            throw new ArgumentException(T("InvalidVaultPath"));
        return VfsPath.Normalize(text);
    }
}
