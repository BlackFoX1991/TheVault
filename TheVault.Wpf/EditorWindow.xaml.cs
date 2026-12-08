using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Windows.Automation;
using System.Windows.Interop;
using System.Windows.Threading;

namespace TheVault.Wpf;

internal sealed partial class EditorWindow : Window
{
    private readonly MainWindow _explorer;
    private readonly VaultSessionContext _session;
    private readonly ObservableCollection<EditorDocument> _documents = [];
    private readonly ExplorerCommand _new;
    private bool _saving;
    private bool _closing;
    private bool _forceClose;
    private bool _closed;

    internal EditorWindow(MainWindow explorer, VaultSessionContext session)
    {
        _explorer = explorer;
        _session = session;
        Language = UiLanguage.Instance.Language;
        InitializeComponent();
        Owner = explorer;
        MaximizedWindowBounds.Attach(this);
        SourceInitialized += (_, _) => ApplyRoundedCorners();
        StateChanged += (_, _) => UpdateCaptionButtons();
        UpdateCaptionButtons();
        VaultCaption.Text = T("EditorVaultCaption", session.Overview.Name ?? Path.GetFileName(Path.TrimEndingDirectorySeparator(session.Overview.VaultPath)));
        _new = Command(() => AddNew(_explorer.EditorNewPath(_session, Active?.DisplayPath)!), CanCreate);
        NewTabButton.Command = _new;
        var tabMenu = new ContextMenu();
        tabMenu.SetResourceReference(StyleProperty, "ExplorerContextMenu");
        tabMenu.Opened += TabMenu_Opened;
        var tabStyle = new Style(typeof(ListBoxItem), Tabs.ItemContainerStyle);
        tabStyle.Setters.Add(new Setter(ContextMenuProperty, tabMenu));
        Tabs.ItemContainerStyle = tabStyle;
        Tabs.ItemsSource = _documents;
        BuildMenus();
        RefreshState();
    }

    private EditorDocument? Active => Tabs.SelectedItem as EditorDocument;
    private TextEditor? ActiveView => Active?.View;

    internal bool FocusPath(string path)
    {
        if (_documents.FirstOrDefault(document => document.Path == path) is not { } document)
            return false;
        ShowDocument(document);
        return true;
    }

    internal void AddNew(string path) => AddDocument(new EditorDocument(path, [], create: true, writable: true));

    internal void AddFile(string path, byte[] content, bool writable)
    {
        if (!FocusPath(path))
            AddDocument(new EditorDocument(path, content, create: false, writable));
    }

    private void AddDocument(EditorDocument document)
    {
        document.PropertyChanged += DocumentChanged;
        _documents.Add(document);
        ShowDocument(document);
    }

    private void ShowDocument(EditorDocument document)
    {
        Tabs.SelectedItem = document;
        if (!IsVisible)
            Show();
        if (WindowState == WindowState.Minimized)
            SystemCommands.RestoreWindow(this);
        Activate();
        Tabs.ScrollIntoView(document);
        document.View?.FocusDocument();
    }

    private void Tabs_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!ReferenceEquals(e.Source, Tabs))
            return;
        EditorContent.Content = Active?.View ?? (FrameworkElement?)(
            Active is null ? null : ExplorerDialog.Note(T("BinaryFile")));
        RefreshState();
        ActiveView?.FocusDocument();
    }

    private void DocumentChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (ReferenceEquals(sender, Active))
            RefreshState();
    }

    private void RefreshState()
    {
        CaptionPath.Text = Active?.DisplayPath ?? "";
        string title = T("EditorWindowTitle");
        Title = Active is null ? title : $"{title}   {CaptionPath.Text}";
        OpenCount.Text = T(_documents.Count == 1 ? "EditorOneOpen" : "EditorOpenCount", _documents.Count);
        PositionStatus.Text = ActiveView?.Position ?? "";
        FormatStatus.Text = Active is { View: { } view } document
            ? $"{document.EncodingName}   ·   {document.NewlineName}   ·   {FormatZoom(view.Zoom)}"
            : "";
        CommandManager.InvalidateRequerySuggested();
    }

    private bool CanCreate() => !_saving && !_closed && _explorer.EditorNewPath(_session, Active?.DisplayPath) is not null;
    private bool CanSave(EditorDocument? document) =>
        !_saving && !_closed && document?.IsDirty == true && _explorer.EditorCanWrite(_session);

    private async Task SaveDocumentsAsync(IEnumerable<EditorDocument> documents)
    {
        EditorDocument[] pending = documents.Where(document => document.IsDirty).ToArray();
        if (_saving || _closed || pending.Length == 0 || !_explorer.EditorCanWrite(_session))
            return;
        _saving = true;
        EditorContent.IsEnabled = false;
        CommandManager.InvalidateRequerySuggested();
        try
        {
            foreach (EditorDocument document in pending)
            {
                if (_closed || !_explorer.EditorCanWrite(_session))
                    break;
                string? path = document.Path ?? ChoosePath(document);
                if (path is null || _closed)
                    break;
                byte[] content = document.Encode();
                byte[]? expected = document.CopyFingerprint();
                try
                {
                    if (!await _explorer.SaveEditorBytesAsync(_session, this, path, content, expected) || _closed)
                        break;
                    document.MarkSaved(path, content);
                }
                finally
                {
                    CryptographicOperations.ZeroMemory(content);
                    if (expected is not null)
                        CryptographicOperations.ZeroMemory(expected);
                }
            }
        }
        catch (Exception ex)
        {
            if (!_closed)
                ExplorerDialog.Message(this, T("Save"), ExplorerDialog.DescribeError(ex), error: true);
        }
        finally
        {
            _saving = false;
            if (!_closed)
            {
                EditorContent.IsEnabled = true;
                RefreshState();
                ActiveView?.FocusDocument();
            }
        }
    }

    private string? ChoosePath(EditorDocument document)
    {
        string? path = null;
        var dialog = new ExplorerDialog(T("EditorSaveNew"), "Save", T("Save"));
        var field = dialog.TextField(T("VaultPath"), document.SuggestedPath);
        field.IsUndoEnabled = false;
        dialog.Loaded += (_, _) =>
        {
            int name = field.Text.LastIndexOf('/') + 1;
            field.Select(name, field.Text.Length - name);
        };
        dialog.Closed += (_, _) => field.Clear();
        dialog.AcceptAsync = () =>
        {
            string candidate = VaultDialogs.ValidateVaultPath(field.Text);
            if (_documents.Any(other => !ReferenceEquals(other, document) && other.Path == candidate))
                throw new InvalidOperationException(T("EditorPathInOtherTab", candidate));
            path = candidate;
            return Task.FromResult(true);
        };
        return ExplorerDialog.Show(this, dialog) ? path : null;
    }

    private void CloseDocuments(IEnumerable<EditorDocument> documents)
    {
        if (_saving || _closed)
            return;
        EditorDocument[] selected = documents.ToArray();
        if (!ConfirmDiscard(selected) || _closed)
            return;
        int next = Tabs.SelectedIndex;
        foreach (EditorDocument document in selected)
        {
            document.PropertyChanged -= DocumentChanged;
            _documents.Remove(document);
            document.Dispose();
        }
        if (Active is null && _documents.Count > 0)
            Tabs.SelectedIndex = Math.Clamp(next, 0, _documents.Count - 1);
        RefreshState();
    }

    internal bool ConfirmCloseWindow() => !_saving && ConfirmDiscard(_documents);

    private bool ConfirmDiscard(IEnumerable<EditorDocument> documents)
    {
        EditorDocument[] dirty = documents.Where(document => document.IsDirty).ToArray();
        if (dirty.Length == 0)
            return true;
        string message = dirty.Length == 1 ? T("EditorDiscardOne", dirty[0].Name) : T("EditorDiscardMany", dirty.Length);
        return ExplorerDialog.Message(this, T("EditorUnsaved"), message, T("EditorDiscard"), warning: true);
    }

    internal void Expire()
    {
        if (_closed)
            return;
        _forceClose = true;
        Close();
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (!_forceClose && (_saving || _documents.Any(document => document.IsDirty)))
        {
            e.Cancel = true;
            if (!_saving && !_closing)
            {
                _closing = true;
                Dispatcher.BeginInvoke(DispatcherPriority.Normal, () =>
                {
                    try
                    {
                        if (!_closed && ConfirmCloseWindow())
                            Expire();
                    }
                    finally { _closing = false; }
                });
            }
        }
        base.OnClosing(e);
    }

    protected override void OnClosed(EventArgs e)
    {
        _closed = true;
        EditorContent.Content = null;
        foreach (EditorDocument document in _documents)
        {
            document.PropertyChanged -= DocumentChanged;
            document.Dispose();
        }
        _documents.Clear();
        base.OnClosed(e);
    }

    private void TabMenu_Opened(object sender, RoutedEventArgs e)
    {
        var menu = (ContextMenu)sender;
        menu.Items.Clear();
        if (menu.PlacementTarget is not FrameworkElement { DataContext: EditorDocument document })
            return;
        AddContext("Close", "Cancel", () => CloseDocuments([document]), !_saving);
        AddContext("EditorCloseOthers", "Cancel", () => CloseDocuments(_documents.Where(other => other != document)), !_saving && _documents.Count > 1);
        AddContext("EditorCloseAll", "Cancel", () => CloseDocuments(_documents), !_saving);
        menu.Items.Add(MenuSeparator());
        AddContext("EditorCopyPath", "Copy", () => CopyPath(document), document.Path is not null);
        MenuItem save = MenuAction("Save", "Save", context: true);
        save.IsEnabled = CanSave(document);
        save.Click += async (_, _) => await SaveDocumentsAsync([document]);
        menu.Items.Add(save);

        void AddContext(string label, string icon, Action action, bool enabled)
        {
            MenuItem item = MenuAction(label, icon, context: true);
            item.IsEnabled = enabled;
            item.Click += (_, _) => action();
            menu.Items.Add(item);
        }
    }

    private void CopyPath(EditorDocument document)
    {
        if (document.Path is not { } path)
            return;
        try { Clipboard.SetText(path); }
        catch (ExternalException ex) { ExplorerDialog.Message(this, T("EditorCopyPath"), ExplorerDialog.DescribeError(ex), error: true); }
    }

    private void CloseTab_Click(object sender, RoutedEventArgs e)
    {
        if (((Button)sender).Tag is EditorDocument document)
            CloseDocuments([document]);
    }

    private void Minimize_Click(object sender, RoutedEventArgs e) => SystemCommands.MinimizeWindow(this);
    private void CloseWindow_Click(object sender, RoutedEventArgs e) => Close();

    private void ToggleMaximize_Click(object sender, RoutedEventArgs e)
    {
        if (WindowState == WindowState.Maximized)
            SystemCommands.RestoreWindow(this);
        else
            SystemCommands.MaximizeWindow(this);
    }

    private void UpdateCaptionButtons()
    {
        bool maximized = WindowState == WindowState.Maximized;
        MaximizeButton.Content = maximized ? "❐" : "□";
        string label = T(maximized ? "EditorRestore" : "EditorMaximize");
        MaximizeButton.ToolTip = label;
        AutomationProperties.SetName(MaximizeButton, label);
    }

    private void ApplyRoundedCorners()
    {
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000))
            return;
        const int cornerPreference = 33;
        int round = 2;
        _ = DwmSetWindowAttribute(new WindowInteropHelper(this).Handle, cornerPreference, ref round, sizeof(int));
    }

    [DllImport("dwmapi.dll", ExactSpelling = true)]
    private static extern int DwmSetWindowAttribute(nint hwnd, int attribute, ref int value, int size);
}
