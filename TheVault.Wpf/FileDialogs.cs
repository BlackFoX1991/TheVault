using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Windows.Automation;
using System.Windows.Data;
using TheVault.Text;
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

    internal sealed record TextEdit(string Path, byte[] Content) : IDisposable
    {
        public void Dispose() => CryptographicOperations.ZeroMemory(Content);
    }

    internal static TextEdit? EditText(Window owner, string path, byte[] content, bool create, bool writable)
    {
        EncodingDetectionResult detection = TextEncodingService.Detect(content);
        bool editable = writable && detection.IsText;
        var dialog = new ExplorerDialog(create ? T("NewText") : editable ? T("EditText") : T("ViewFile"),
            "File", editable ? T("Save") : T("Close"), width: 820, cancel: editable ? T("Cancel") : null);
        var file = dialog.TextField(T("VaultPath"), path, readOnly: !create);
        if (!detection.IsText)
        {
            CryptographicOperations.ZeroMemory(content);
            dialog.Body.Children.Add(ExplorerDialog.Note(T("BinaryFile")));
            ExplorerDialog.Show(owner, dialog);
            return null;
        }

        string initialText;
        try { initialText = detection.Encoding.Decode(content); }
        finally { CryptographicOperations.ZeroMemory(content); }
        string initialNewline = TextEncodingService.DetectNewline(initialText);
        TextEncodingOption[] encodings = TextEncodingService.CommonOptions.Concat(TextEncodingService.AllOptions)
            .DistinctBy(encoding => encoding.Id, StringComparer.OrdinalIgnoreCase).ToArray();
        int initialEncoding = Array.FindIndex(encodings, encoding => encoding.Id == detection.Encoding.Id);
        if (initialEncoding < 0)
        {
            encodings = [detection.Encoding, .. encodings];
            initialEncoding = 0;
        }
        var options = new Grid { Margin = new Thickness(0, 0, 0, 3) };
        options.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(3, GridUnitType.Star) });
        options.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(2, GridUnitType.Star) });
        var encodingPanel = new StackPanel { Margin = new Thickness(0, 0, 10, 0) };
        var breakPanel = new StackPanel();
        Grid.SetColumn(breakPanel, 1);
        options.Children.Add(encodingPanel);
        options.Children.Add(breakPanel);
        dialog.Body.Children.Add(options);
        var encodingChoice = dialog.Choice(T("TextEncoding"), encodings.Select(encoding => encoding.Id == "utf-8-bom"
            ? T("Utf8WithBom") : encoding.DisplayName), initialEncoding, encodingPanel);
        string[] newlines = ["\r\n", "\n", "\r"];
        int initialBreak = Math.Max(0, Array.IndexOf(newlines, initialNewline));
        var lineChoice = dialog.Choice(T("LineEndings"), ["CRLF · Windows", "LF · Unix", "CR"], initialBreak, breakPanel);
        options.IsEnabled = editable;
        var editor = new TextBox
        {
            FontFamily = new FontFamily("Consolas"), MinHeight = 210, Height = 290, Text = initialText,
            AcceptsReturn = true, TextWrapping = TextWrapping.NoWrap, IsReadOnly = !editable,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            IsUndoEnabled = false, SpellCheck = { IsEnabled = false }
        };
        editor.SetResourceReference(FrameworkElement.StyleProperty, "DialogTextBox");
        ExplorerDialog.AddField(dialog.Body, T("FileContent"), editor);
        if (editable)
            dialog.Body.Children.Add(ExplorerDialog.Note(T("SessionEditorDiscard")));
        TextEdit? result = null;
        byte[] originalDigest = SHA256.HashData(MemoryMarshal.AsBytes(editor.Text.AsSpan()));
        dialog.Closed += (_, _) => editor.Clear();
        dialog.AcceptAsync = () =>
        {
            if (editable)
            {
                string destination = create ? ValidateVaultPath(file.Text) : path;
                string text = editor.Text;
                Span<byte> digest = stackalloc byte[32];
                SHA256.HashData(MemoryMarshal.AsBytes(text.AsSpan()), digest);
                bool unchanged = !create && encodingChoice.SelectedIndex == initialEncoding && lineChoice.SelectedIndex == initialBreak
                    && CryptographicOperations.FixedTimeEquals(digest, originalDigest);
                CryptographicOperations.ZeroMemory(digest);
                if (!unchanged)
                {
                    byte[] bytes = encodings[encodingChoice.SelectedIndex].Encode(
                        TextEncodingService.NormalizeNewlines(text, newlines[lineChoice.SelectedIndex]));
                    result = new TextEdit(destination, bytes);
                }
            }
            return Task.FromResult(true);
        };
        if (editable)
        {
            dialog.PreviewKeyDown += async (_, e) =>
            {
                if (e.Key != Key.S || Keyboard.Modifiers != ModifierKeys.Control) return;
                e.Handled = true;
                await dialog.SubmitAsync();
            };
        }
        try
        {
            if (ExplorerDialog.Show(owner, dialog))
            {
                TextEdit? accepted = result;
                result = null;
                return accepted;
            }
            return null;
        }
        finally
        {
            editor.Clear();
            dialog.AcceptAsync = null;
            result?.Dispose();
            CryptographicOperations.ZeroMemory(originalDigest);
        }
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
        var detailsGrid = Table(T("FileProperties"), 318, (T("Property"), nameof(ExplorerInfo.Label), 1), (T("Value"), nameof(ExplorerInfo.Value), 3));
        overview.Children.Add(detailsGrid);
        var rightsGrid = Table(T("Permissions"), 214, (T("User"), nameof(PermissionRow.Name), 1), (T("KeyId"), nameof(PermissionRow.Id), 1),
            (T("Rights"), nameof(PermissionRow.Rights), 2), (T("Source"), nameof(PermissionRow.Source), 1));
        shares.Children.Add(rightsGrid);
        bool changed = false;
        VaultNodeDetails current = details;
        Button? grant = null;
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
            };
            var userNames = StringComparer.Create(Culture, ignoreCase: true);
            rightsGrid.ItemsSource = current.DirectPermissions.OrderBy(right => right.UserName, userNames)
                .Select(right => new PermissionRow(right, T("Direct")))
                .Concat(current.InheritedPermissions.OrderBy(right => right.UserName, userNames)
                    .Select(right => new PermissionRow(right, string.IsNullOrWhiteSpace(right.Source) || right.Source == "Inherited" ? T("Inherited") : right.Source))).ToList();
            if (grant is not null) grant.IsEnabled = current.CanGrant;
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

    private sealed record PermissionRow(VaultPermissionView Permission, string Source)
    {
        public string Name => Permission.UserName;
        public string Id => Permission.UserId;
        public string Rights => string.Join(", ", Permission.Rights.Select(right => right switch
        {
            "read" => T("Read"), "write" => T("Write"), "create" => T("CreateRight"), "list" => T("ListContents"),
            "delete" => T("Delete"), "admin" => T("Manage"), "owner" => T("Owner"), _ => right
        }));
    }

    private static DataGrid Table(string accessibleName, double height, params (string Header, string Member, double Weight)[] columns)
    {
        var table = new DataGrid { Height = height, AutoGenerateColumns = false, IsReadOnly = true, CanUserAddRows = false,
            SelectionMode = DataGridSelectionMode.Single, SelectionUnit = DataGridSelectionUnit.FullRow,
            HeadersVisibility = DataGridHeadersVisibility.Column, GridLinesVisibility = DataGridGridLinesVisibility.None,
            Background = Brushes.White,
            RowBackground = Brushes.White, AlternatingRowBackground = new SolidColorBrush(Color.FromRgb(245, 248, 252)), AlternationCount = 2 };
        table.SetResourceReference(Control.BorderBrushProperty, "BorderBrush");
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

    private static string ValidateVaultPath(string text)
    {
        if (!WindowsNameValidator.TryValidateRelativePath(text, out _))
            throw new ArgumentException(T("InvalidVaultPath"));
        return VfsPath.Normalize(text);
    }
}
