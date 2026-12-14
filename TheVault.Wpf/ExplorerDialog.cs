using System.ComponentModel;
using System.Security.Cryptography;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Interop;
using System.Windows.Shell;
using Microsoft.Win32;

namespace TheVault.Wpf;

internal sealed class ExplorerDialog : Window
{
    private readonly TextBlock _error = new() { TextWrapping = TextWrapping.Wrap, Visibility = Visibility.Collapsed };
    private readonly ScrollViewer _errorContainer = new() { MaxHeight = 100, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Visibility = Visibility.Collapsed };
    private readonly TextBlock _busyText = new() { TextWrapping = TextWrapping.Wrap };
    private readonly StackPanel _progress = new() { Visibility = Visibility.Collapsed, Margin = new Thickness(0, 0, 0, 10) };
    private readonly Button _primary;
    private readonly Button _cancel;
    private readonly Button _close;
    private CancellationTokenSource? _busy;
    private bool _canCancel;
    private double _autoSizeHeightLimit = double.PositiveInfinity;
    private IInputElement? _firstInput;
    private ComboBox? _openChoice;

    internal ExplorerDialog(string title, string icon, string primary, string? description = null,
        double width = 560, string? cancel = "", bool destructive = false)
    {
        Title = title;
        Language = UiLanguage.Instance.Language;
        Width = width;
        MinWidth = 340;
        SizeToContent = SizeToContent.Height;
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.CanResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;
        UseLayoutRounding = true;
        FontFamily = new FontFamily("Segoe UI");
        FontSize = 14;
        SetResourceReference(BackgroundProperty, "PanelBrush");
        SetResourceReference(ForegroundProperty, "TextBrush");
        WindowChrome.SetWindowChrome(this, new WindowChrome
        {
            CaptionHeight = 34, GlassFrameThickness = new Thickness(0), ResizeBorderThickness = new Thickness(5),
            UseAeroCaptionButtons = false
        });
        MaximizedWindowBounds.Attach(this);

        var root = new DockPanel();
        root.SetResourceReference(Panel.BackgroundProperty, "PanelBrush");
        var caption = new DockPanel { Height = 34, LastChildFill = true };
        caption.SetResourceReference(Panel.BackgroundProperty, "TitleBrush");
        DockPanel.SetDock(caption, Dock.Top);
        _close = new Button { Content = "×", FontSize = 19, ToolTip = T("Close") };
        _close.SetResourceReference(StyleProperty, "CaptionButton");
        AutomationProperties.SetName(_close, T("Close"));
        WindowChrome.SetIsHitTestVisibleInChrome(_close, true);
        _close.Click += (_, _) => CancelOrClose();
        DockPanel.SetDock(_close, Dock.Right);
        caption.Children.Add(_close);
        caption.Children.Add(new TextBlock
        {
            Text = "TheVault", Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(17, 0, 0, 0), FontSize = 13, FontWeight = FontWeights.SemiBold
        });
        root.Children.Add(caption);

        var footer = new StackPanel { Margin = new Thickness(22, 12, 22, 16) };
        DockPanel.SetDock(footer, Dock.Bottom);
        _error.SetResourceReference(ForegroundProperty, "DangerBrush");
        _error.Margin = new Thickness(0, 0, 0, 8);
        AutomationProperties.SetLiveSetting(_error, AutomationLiveSetting.Assertive);
        _errorContainer.Content = _error;
        footer.Children.Add(_errorContainer);
        _busyText.SetResourceReference(ForegroundProperty, "MutedBrush");
        _progress.Children.Add(_busyText);
        _progress.Children.Add(new ProgressBar { Height = 5, IsIndeterminate = true, Margin = new Thickness(0, 5, 0, 0) });
        footer.Children.Add(_progress);

        var actions = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right };
        _cancel = MakeButton(string.IsNullOrEmpty(cancel) ? T("Cancel") : cancel, "DialogSecondaryButton");
        _cancel.Click += (_, _) => CancelOrClose();
        _cancel.Visibility = cancel is null ? Visibility.Collapsed : Visibility.Visible;
        actions.Children.Add(_cancel);
        _primary = MakeButton(primary, destructive ? "DialogDangerButton" : "DialogPrimaryButton");
        _primary.Margin = new Thickness(8, 0, 0, 0);
        _primary.IsDefault = !destructive;
        _primary.Click += async (_, _) => await SubmitAsync();
        actions.Children.Add(_primary);
        footer.Children.Add(actions);
        var footerBorder = new Border { Child = footer, BorderThickness = new Thickness(0, 1, 0, 0) };
        footerBorder.SetResourceReference(Border.BorderBrushProperty, "BorderBrush");
        footerBorder.SetResourceReference(Border.BackgroundProperty, "HeaderBrush");
        DockPanel.SetDock(footerBorder, Dock.Bottom);
        root.Children.Add(footerBorder);

        var heading = new DockPanel { Margin = new Thickness(22, 19, 22, 14), LastChildFill = true };
        var badge = new Border { Width = 42, Height = 42, CornerRadius = new CornerRadius(8), Margin = new Thickness(0, 0, 12, 0), VerticalAlignment = VerticalAlignment.Top };
        badge.SetResourceReference(Border.BackgroundProperty, destructive ? "WarningWash" : "AccentWash");
        var image = new Image { Width = 24, Height = 24 };
        image.SetResourceReference(Image.SourceProperty, icon + "Icon");
        badge.Child = image;
        DockPanel.SetDock(badge, Dock.Left);
        heading.Children.Add(badge);
        var headingText = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        headingText.Children.Add(new TextBlock { Text = title, FontSize = 23, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap });
        if (!string.IsNullOrWhiteSpace(description))
            headingText.Children.Add(Note(description));
        heading.Children.Add(headingText);
        DockPanel.SetDock(heading, Dock.Top);
        root.Children.Add(heading);

        Body = new StackPanel { Margin = new Thickness(22, 0, 22, 14) };
        root.Children.Add(new ScrollViewer { Content = Body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled });
        Content = root;
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                if (_openChoice is not null)
                    _openChoice.IsDropDownOpen = false;
                else
                    CancelOrClose();
                e.Handled = true;
            }
        };
        Loaded += (_, _) =>
        {
            if (_firstInput is UIElement { IsVisible: true, IsEnabled: true })
                Keyboard.Focus(_firstInput);
            else if (_primary.IsEnabled && !destructive)
                Keyboard.Focus(_primary);
            else if (_cancel.IsVisible)
                Keyboard.Focus(_cancel);
        };
    }

    internal StackPanel Body { get; }
    internal Func<Task<bool>>? AcceptAsync { get; set; }
    internal Func<bool>? CanSubmit { get; set; }
    private bool _expired;
    private bool _closed;
    internal bool AcceptEnabled { get => _primary.IsEnabled; set => _primary.IsEnabled = value; }

    internal static TabControl Tabs()
    {
        var tabs = new TabControl();
        tabs.SetResourceReference(StyleProperty, "DialogTabs");
        tabs.SetResourceReference(ItemsControl.ItemContainerStyleProperty, "DialogTab");
        return tabs;
    }

    internal static Button MakeButton(string text, string style = "DialogSecondaryButton")
    {
        var button = new Button { Content = text };
        button.SetResourceReference(StyleProperty, style);
        return button;
    }

    internal static TextBlock Note(string text)
    {
        var note = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 0, 6), FontSize = 13 };
        note.SetResourceReference(ForegroundProperty, "MutedBrush");
        return note;
    }

    internal static void AddField(Panel target, string label, Control input, FrameworkElement? field = null)
    {
        var caption = new Label { Content = label, Target = input, FontWeight = FontWeights.SemiBold, Padding = new Thickness(0), Margin = new Thickness(0, 3, 0, 4) };
        AutomationProperties.SetLabeledBy(input, caption);
        target.Children.Add(caption);
        var element = field ?? input;
        element.Margin = new Thickness(0, 0, 0, 7);
        target.Children.Add(element);
    }

    internal TextBox TextField(string label, string value = "", bool readOnly = false, Panel? panel = null)
    {
        var input = new TextBox { Text = value, IsReadOnly = readOnly };
        input.SetResourceReference(StyleProperty, "DialogTextBox");
        AddField(panel ?? Body, label, input);
        if (!readOnly) _firstInput ??= input;
        return input;
    }

    internal TextBox PathField(string label, string value, Func<string, string?> browse, Panel? panel = null)
    {
        var input = new TextBox { Text = value };
        input.SetResourceReference(StyleProperty, "DialogTextBox");
        var row = new DockPanel();
        var button = MakeButton(T("Browse"));
        button.Margin = new Thickness(8, 0, 0, 0);
        AutomationProperties.SetName(button, T("BrowseField", label));
        DockPanel.SetDock(button, Dock.Right);
        button.Click += async (_, _) => await TryAsync(() =>
        {
            if (browse(input.Text) is string path) input.Text = path;
            return Task.CompletedTask;
        });
        row.Children.Add(button);
        row.Children.Add(input);
        AddField(panel ?? Body, label, input, row);
        _firstInput ??= input;
        return input;
    }

    internal PasswordField Password(string label, Panel? panel = null)
    {
        var password = new PasswordField(label);
        Closed += (_, _) => password.Clear();
        AddField(panel ?? Body, label, password.Input, password);
        _firstInput ??= password.Input;
        return password;
    }

    internal ComboBox Choice(string label, IEnumerable<string> values, int index = 0, Panel? panel = null)
    {
        var combo = new ComboBox { ItemsSource = values, SelectedIndex = index };
        combo.SetResourceReference(StyleProperty, "DialogComboBox");
        combo.DropDownOpened += (_, _) => _openChoice = combo;
        combo.DropDownClosed += (_, _) => { if (_openChoice == combo) _openChoice = null; };
        AddField(panel ?? Body, label, combo);
        _firstInput ??= combo;
        return combo;
    }

    internal static CheckBox Check(Panel panel, string label, bool enabled = false)
    {
        var check = new CheckBox
        {
            Content = new TextBlock { Text = label, TextWrapping = TextWrapping.Wrap },
            IsChecked = enabled,
            Margin = new Thickness(0, 5, 0, 5),
            VerticalContentAlignment = VerticalAlignment.Center
        };
        AutomationProperties.SetName(check, label);
        panel.Children.Add(check);
        return check;
    }

    internal Button Action(Panel panel, string text, Func<Task> work)
    {
        var button = MakeButton(text);
        button.HorizontalAlignment = HorizontalAlignment.Left;
        button.Margin = new Thickness(0, 3, 6, 3);
        button.Click += async (_, _) => await TryAsync(work);
        panel.Children.Add(button);
        return button;
    }

    internal void SetBusyText(string text) => _busyText.Text = text;

    internal async Task RunAsync(string title, Func<CancellationToken, Task> work, bool canCancel = true, string? cancelText = null)
    {
        using CancellationTokenSource cancellation = new();
        _busy = cancellation;
        _canCancel = canCancel;
        bool acceptEnabled = _primary.IsEnabled;
        Visibility cancelVisibility = _cancel.Visibility;
        object cancelLabel = _cancel.Content;
        _busyText.Text = title;
        _progress.Visibility = Visibility.Visible;
        Body.IsEnabled = _primary.IsEnabled = false;
        _cancel.Visibility = canCancel ? Visibility.Visible : Visibility.Collapsed;
        _cancel.Content = cancelText ?? T("CancelOperation");
        _close.IsEnabled = canCancel;
        try { await work(cancellation.Token); }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
            throw new OperationCanceledException(T("CanceledDetailed"), cancellation.Token);
        }
        finally
        {
            _busy = null;
            _progress.Visibility = Visibility.Collapsed;
            Body.IsEnabled = _close.IsEnabled = true;
            _primary.IsEnabled = acceptEnabled;
            _cancel.Content = cancelLabel;
            _cancel.Visibility = cancelVisibility;
            if (_expired)
                Close();
        }
    }

    internal void Expire()
    {
        if (_expired || _closed)
            return;

        _expired = true;
        Content = null;
        if (_busy is null)
            Close();
        else if (_canCancel)
            _busy.Cancel();
    }

    private void SetError(string? error)
    {
        _error.Text = error ?? "";
        _errorContainer.Visibility = _error.Visibility = string.IsNullOrEmpty(error) ? Visibility.Collapsed : Visibility.Visible;
        if (_error.IsVisible)
        {
            _errorContainer.ScrollToTop();
            UIElementAutomationPeer.CreatePeerForElement(_error)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
        }
    }

    internal async Task SubmitAsync() => await TryAsync(async () =>
    {
        if (!_primary.IsEnabled)
            return;
        if ((AcceptAsync is null || await AcceptAsync()) && !_expired && (CanSubmit?.Invoke() ?? true))
            DialogResult = true;
    });

    private async Task TryAsync(Func<Task> work)
    {
        if (_expired || CanSubmit?.Invoke() == false)
            return;
        SetError(null);
        try { await work(); }
        catch (Exception ex) { if (!_expired) SetError(DescribeError(ex)); }
    }

    internal static string DescribeError(Exception ex)
    {
        for (Exception? cause = ex; cause is not null; cause = cause.InnerException)
            if (cause is KeyPasswordException keyError)
                return keyError.KeyPath is null ? T("AuthenticationFailed") : T("KeyPasswordMismatch", keyError.KeyPath);
        for (Exception? cause = ex; cause is not null; cause = cause.InnerException)
            if (cause is AuthenticationTagMismatchException ||
                cause.Message.StartsWith("Vault metadata integrity check failed", StringComparison.Ordinal))
                return T("AuthenticationFailed");
        if (ex is VaultFileConflictException conflict)
            return T(conflict.Creating ? "FileAlreadyExists" : "EditorFileChanged", conflict.VaultPath);

        string? summary = ex switch
        {
            UnauthorizedAccessException => T("AccessDenied"),
            FileNotFoundException => T("FileNotFound"),
            DirectoryNotFoundException => T("DirectoryNotFound"),
            _ => null
        };
        return summary is null || ex.Message == summary ? ex.Message
            : $"{summary}{Environment.NewLine}{Environment.NewLine}{T("DiagnosticDetails")}{Environment.NewLine}{ex.Message}";
    }

    private void CancelOrClose()
    {
        if (_busy is null) DialogResult = false;
        else if (_canCancel) _busy.Cancel();
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (_busy is not null)
        {
            e.Cancel = true;
            if (_canCancel) _busy.Cancel();
        }
        base.OnClosing(e);
    }

    protected override void OnClosed(EventArgs e)
    {
        _closed = true;
        base.OnClosed(e);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        if (WindowState == WindowState.Normal && double.IsPositiveInfinity(availableSize.Height))
            availableSize.Height = _autoSizeHeightLimit;
        return base.MeasureOverride(availableSize);
    }

    internal static bool Show(Window owner, ExplorerDialog dialog, bool allowLocked = false)
    {
        dialog.Owner = owner;
        var dpi = VisualTreeHelper.GetDpi(owner);
        var monitor = WindowMonitor.GetBounds(new WindowInteropHelper(owner).EnsureHandle());
        double workWidth = monitor is { } display ? display.WorkArea.Width / dpi.DpiScaleX : SystemParameters.WorkArea.Width;
        double workHeight = monitor is { } screen ? screen.WorkArea.Height / dpi.DpiScaleY : SystemParameters.WorkArea.Height;
        dialog.Width = Math.Min(dialog.Width, workWidth);
        dialog._autoSizeHeightLimit = workHeight * .92;
        for (Window? window = owner; window is not null; window = window.Owner)
        {
            if (window is MainWindow explorer)
                return explorer.ShowDialog(dialog, allowLocked);
        }
        return dialog.ShowDialog() == true;
    }

    internal static bool Message(Window owner, string title, string message, string? action = null,
        bool warning = false, bool error = false, bool allowLocked = false)
    {
        var dialog = new ExplorerDialog(title, warning || error ? "Info" : "Shield", action ?? T("Close"),
            width: 525, cancel: action is null ? null : T("Cancel"), destructive: warning);
        var text = new TextBox { Text = message, IsReadOnly = true, TextWrapping = TextWrapping.Wrap,
            BorderThickness = new Thickness(0), Background = Brushes.Transparent, MaxHeight = 260,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(0, 4, 0, 4) };
        if (error) text.SetResourceReference(ForegroundProperty, "DangerBrush");
        dialog.Body.Children.Add(text);
        return Show(owner, dialog, allowLocked);
    }

    internal static string? PickFolder(Window owner, string title, string value)
    {
        var picker = new OpenFolderDialog { Title = title };
        if (Directory.Exists(value)) picker.InitialDirectory = value;
        return picker.ShowDialog(owner) == true ? picker.FolderName : null;
    }

    internal static string? PickFile(Window owner, string title, string filter, string value, bool save = false)
    {
        FileDialog picker = save ? new SaveFileDialog { OverwritePrompt = false } : new OpenFileDialog();
        picker.Title = title;
        picker.Filter = filter;
        picker.FileName = value;
        return picker.ShowDialog(owner) == true ? picker.FileName : null;
    }

    internal static string Require(string value, string error) =>
        string.IsNullOrWhiteSpace(value) ? throw new ArgumentException(error) : value;

    internal static string? Optional(string value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

internal sealed class PasswordField : Grid
{
    private readonly TextBox _revealed = new() { Visibility = Visibility.Collapsed, IsUndoEnabled = false };

    internal PasswordField(string label)
    {
        ColumnDefinitions.Add(new ColumnDefinition());
        ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Input.SetResourceReference(StyleProperty, "DialogPasswordBox");
        _revealed.SetResourceReference(StyleProperty, "DialogTextBox");
        AutomationProperties.SetName(_revealed, label);
        Children.Add(Input);
        Children.Add(_revealed);
        var reveal = ExplorerDialog.MakeButton(T("Show"));
        reveal.Margin = new Thickness(8, 0, 0, 0);
        AutomationProperties.SetName(reveal, T("TogglePassword", label));
        SetColumn(reveal, 1);
        Children.Add(reveal);
        reveal.Click += (_, _) =>
        {
            bool show = Input.Visibility == Visibility.Visible;
            if (show) _revealed.Text = Input.Password;
            else
            {
                Input.Password = _revealed.Text;
                _revealed.Clear();
            }
            Input.Visibility = show ? Visibility.Collapsed : Visibility.Visible;
            _revealed.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
            reveal.Content = show ? T("Hide") : T("Show");
            if (show) _revealed.Focus(); else Input.Focus();
        };
    }

    internal PasswordBox Input { get; } = new();
    internal string Value => _revealed.Visibility == Visibility.Visible ? _revealed.Text : Input.Password;

    internal void Clear()
    {
        Input.Clear();
        _revealed.Clear();
    }
}
