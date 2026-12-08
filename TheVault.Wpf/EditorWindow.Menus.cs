using System.Windows.Automation;
using System.Windows.Documents;
using ICSharpCode.AvalonEdit.Highlighting;
using TheVault.Text;

namespace TheVault.Wpf;

internal sealed partial class EditorWindow
{
    private static readonly int[] EditorFontSizes = [11, 13, 15, 17, 20, 24];
    private static readonly int[] EditorTabWidths = [2, 4, 8];

    private void BuildMenus()
    {
        var file = TopMenu("EditorFileMenu");
        Add(file, "EditorNew", "FileAdd", _new, Key.N);
        var save = new ExplorerCommand(_ => Active is { } document ? SaveDocumentsAsync([document]) : Task.CompletedTask,
            _ => CanSave(Active));
        Add(file, "Save", "Save", save, Key.S);
        var saveAll = new ExplorerCommand(_ => SaveDocumentsAsync(_documents), _ => _documents.Any(CanSave));
        Add(file, "EditorSaveAll", "Save", saveAll, Key.S, ModifierKeys.Control | ModifierKeys.Shift);
        file.Items.Add(new Separator());
        Add(file, "EditorCloseTab", "Cancel", Command(() => CloseDocuments([Active!]), () => !_saving && Active is not null), Key.W);
        AddTool("EditorNew", "FileAdd", _new, Shortcut("N"));
        AddTool("Save", "Save", save, Shortcut("S"));
        ToolSeparator();

        var edit = TopMenu("EditorEditMenu");
        ICommand undo = AddEdit(edit, "EditorUndo", "Undo", "Z", ApplicationCommands.Undo);
        ICommand redo = AddEdit(edit, "EditorRedo", "Redo", "Y", ApplicationCommands.Redo);
        edit.Items.Add(new Separator());
        AddEdit(edit, "Cut", "Cut", "X", ApplicationCommands.Cut);
        AddEdit(edit, "Copy", "Copy", "C", ApplicationCommands.Copy);
        AddEdit(edit, "Paste", "Paste", "V", ApplicationCommands.Paste);
        AddEdit(edit, "Delete", "Delete", T("EditorDeleteKey"), EditingCommands.Delete, controlKey: false);
        edit.Items.Add(new Separator());
        AddEdit(edit, "EditorSelectAll", "Selection", "A", ApplicationCommands.SelectAll);
        AddTool("EditorUndo", "Undo", undo, Shortcut("Z"));
        AddTool("EditorRedo", "Redo", redo, Shortcut("Y"));
        ToolSeparator();

        var view = TopMenu("EditorViewMenu");
        AddToggle(view, "EditorLineNumbers", "Details", () => ActiveView?.LineNumbers == true,
            () => ActiveView!.LineNumbers = !ActiveView.LineNumbers);
        ICommand wrap = AddToggle(view, "EditorWordWrap", "WordWrap", () => ActiveView?.WordWrap == true,
            () => ActiveView!.WordWrap = !ActiveView.WordWrap);
        var zoom = Submenu(view, "EditorZoom", "ZoomIn", () => ActiveView is not null);
        var zoomIn = Command(() => ActiveView!.SetZoom(ActiveView.Zoom + 10), HasText);
        var zoomOut = Command(() => ActiveView!.SetZoom(ActiveView.Zoom - 10), HasText);
        var zoomReset = Command(() => ActiveView!.SetZoom(100), HasText);
        Add(zoom, "EditorZoomIn", "ZoomIn", zoomIn, Key.OemPlus, shortcutKey: "+");
        Add(zoom, "EditorZoomOut", "ZoomOut", zoomOut, Key.OemMinus, shortcutKey: "-");
        Add(zoom, "EditorZoomReset", "Refresh", zoomReset, Key.D0, shortcutKey: "0");
        InputBindings.Add(new KeyBinding(zoomIn, Key.Add, ModifierKeys.Control));
        InputBindings.Add(new KeyBinding(zoomIn, Key.OemPlus, ModifierKeys.Control | ModifierKeys.Shift));
        InputBindings.Add(new KeyBinding(zoomOut, Key.Subtract, ModifierKeys.Control));
        InputBindings.Add(new KeyBinding(zoomReset, Key.NumPad0, ModifierKeys.Control));
        var zoomLevel = Submenu(zoom, "EditorZoomLevel", null, HasText);
        foreach (int value in new[] { 50, 75, 100, 125, 150, 200 })
            AddChoice(zoomLevel, FormatZoom(value), () => ActiveView?.Zoom == value, () => ActiveView!.SetZoom(value));
        var font = Submenu(view, "EditorFontSize", null, HasText);
        foreach (int value in EditorFontSizes)
            AddChoice(font, T("EditorFontSizeValue", value), () => ActiveView?.BaseFontSize == value, () => ActiveView!.SetFontSize(value));

        var search = TopMenu("EditorSearchMenu");
        var find = Command(() => ActiveView!.OpenSearch(replace: false), HasText);
        var replace = Command(() => ActiveView!.OpenSearch(replace: true), () => !_saving && Active?.CanSave == true);
        Add(search, "EditorFind", "Search", find, Key.F);
        Add(search, "EditorReplace", "Replace", replace, Key.H);
        Add(search, "EditorGoTo", "GoToLine", Command(() => ActiveView!.OpenGoTo(), HasText), Key.G);
        InputBindings.Add(new KeyBinding(Command(() => ActiveView!.RepeatFind(false), HasText), Key.F3, ModifierKeys.None));
        InputBindings.Add(new KeyBinding(Command(() => ActiveView!.RepeatFind(true), HasText), Key.F3, ModifierKeys.Shift));
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape && ActiveView?.DismissOverlay() == true)
                e.Handled = true;
        };
        AddTool("EditorFind", "Search", find, Shortcut("F"));
        AddTool("EditorReplace", "Replace", replace, Shortcut("H"));
        ToolSeparator();
        AddTool("EditorWordWrap", "WordWrap", wrap);
        BuildTools();
    }

    private void BuildTools()
    {
        var tools = TopMenu("EditorToolsMenu");
        bool CanFormat() => !_saving && Active?.CanSave == true;
        var encoding = Submenu(tools, "TextEncoding", "File", CanFormat, () => Active?.View is not null ? Active.EncodingName : null);
        foreach (TextEncodingOption option in TextEncodingService.CommonOptions)
            AddEncoding(encoding, option);
        encoding.Items.Add(new Separator());
        var all = Submenu(encoding, "EditorAllEncodings", null, CanFormat);
        foreach (TextEncodingOption option in TextEncodingService.AllOptions.Where(option => !TextEncodingService.CommonOptions.Contains(option)))
            AddEncoding(all, option);

        var endings = Submenu(tools, "LineEndings", "Refresh", CanFormat, () => Active?.View is not null ? Active.NewlineName : null);
        foreach ((string ending, string label) in new[] { ("\r\n", "CRLF · Windows"), ("\n", "LF · Unix"), ("\r", "CR") })
            AddChoice(endings, label, () => Active?.Newline == ending, () => Active!.SetNewline(ending));
        tools.Items.Add(new Separator());
        var width = Submenu(tools, "EditorTabWidth", "Move", HasText, () => ActiveView?.TabWidth.ToString(Culture));
        foreach (int size in EditorTabWidths)
            AddChoice(width, size.ToString(Culture), () => ActiveView?.TabWidth == size, () => ActiveView!.TabWidth = size);
        var indentation = Submenu(tools, "EditorIndentation", "List", HasText);
        AddChoice(indentation, T("EditorIndentTabs"), () => ActiveView?.UseSpaces == false, () => ActiveView!.UseSpaces = false);
        AddChoice(indentation, T("EditorIndentSpaces"), () => ActiveView?.UseSpaces == true, () => ActiveView!.UseSpaces = true);
        AddToggle(tools, "EditorShowWhitespace", "Selection", () => ActiveView?.ShowWhitespace == true,
            () => ActiveView!.ShowWhitespace = !ActiveView.ShowWhitespace);
        var syntax = Submenu(tools, "EditorSyntax", "Edit", HasText);
        AddChoice(syntax, T("EditorSyntaxAuto"), () => Active?.Highlighting is null, () => Active!.SetHighlighting(null));
        AddChoice(syntax, T("EditorSyntaxPlain"), () => Active?.Highlighting == "", () => Active!.SetHighlighting(""));
        syntax.Items.Add(new Separator());
        foreach (IHighlightingDefinition definition in HighlightingManager.Instance.HighlightingDefinitions.OrderBy(item => item.Name, StringComparer.CurrentCultureIgnoreCase))
            AddChoice(syntax, definition.Name, () => Active?.Highlighting == definition.Name, () => Active!.SetHighlighting(definition.Name));
        tools.Items.Add(new Separator());
        tools.Items.Add(MenuAction("EditorSettings", "Settings", command: Command(ShowEditorSettings, HasText)));

        void AddEncoding(MenuItem menu, TextEncodingOption option) =>
            AddChoice(menu, option.Id == "utf-8-bom" ? T("Utf8WithBom") : option.DisplayName,
                () => Active?.Encoding.Id == option.Id, () => Active!.SetEncoding(option));
    }

    private void ShowEditorSettings()
    {
        if (Active is not { View: { } view } document)
            return;
        var dialog = new ExplorerDialog(T("EditorSettingsTitle"), "Settings", T("Save"), document.DisplayPath);
        var font = dialog.Choice(T("EditorFontSize"), EditorFontSizes.Select(size => T("EditorFontSizeValue", size)),
            Array.IndexOf(EditorFontSizes, view.BaseFontSize));
        var width = dialog.Choice(T("EditorTabWidth"), EditorTabWidths.Select(size => size.ToString(Culture)),
            Array.IndexOf(EditorTabWidths, view.TabWidth));
        var indentation = dialog.Choice(T("EditorIndentation"), [T("EditorIndentTabs"), T("EditorIndentSpaces")], view.UseSpaces ? 1 : 0);
        var numbers = ExplorerDialog.Check(dialog.Body, T("EditorLineNumbers"), view.LineNumbers);
        var wrap = ExplorerDialog.Check(dialog.Body, T("EditorWordWrap"), view.WordWrap);
        var whitespace = ExplorerDialog.Check(dialog.Body, T("EditorShowWhitespace"), view.ShowWhitespace);
        dialog.AcceptAsync = () =>
        {
            view.SetFontSize(EditorFontSizes[font.SelectedIndex]);
            view.TabWidth = EditorTabWidths[width.SelectedIndex];
            view.UseSpaces = indentation.SelectedIndex == 1;
            view.LineNumbers = numbers.IsChecked == true;
            view.WordWrap = wrap.IsChecked == true;
            view.ShowWhitespace = whitespace.IsChecked == true;
            return Task.FromResult(true);
        };
        ExplorerDialog.Show(this, dialog);
    }

    private bool HasText() => !_saving && ActiveView is not null;

    private static ExplorerCommand Command(Action execute, Func<bool> enabled) =>
        new(_ => { execute(); return Task.CompletedTask; }, _ => enabled());

    private MenuItem TopMenu(string label)
    {
        var menu = new MenuItem { Header = T(label), Padding = new Thickness(10, 4, 10, 4) };
        EditorMenu.Items.Add(menu);
        return menu;
    }

    private void Add(MenuItem menu, string label, string icon, ICommand command, Key key,
        ModifierKeys modifiers = ModifierKeys.Control, string? shortcutKey = null)
    {
        string shortcut = modifiers.HasFlag(ModifierKeys.Shift)
            ? $"{T("EditorControlKey")}+{T("EditorShiftKey")}+{shortcutKey ?? key.ToString()}"
            : Shortcut(shortcutKey ?? key.ToString());
        menu.Items.Add(MenuAction(label, icon, shortcut, command));
        InputBindings.Add(new KeyBinding(command, key, modifiers));
    }

    private ICommand AddEdit(MenuItem menu, string label, string icon, string key, RoutedCommand routed, bool controlKey = true)
    {
        var command = Command(() => routed.Execute(null, ActiveView!.EditTarget),
            () => HasText() && routed.CanExecute(null, ActiveView!.EditTarget));
        menu.Items.Add(MenuAction(label, icon, controlKey ? Shortcut(key) : key, command));
        return command;
    }

    private ICommand AddToggle(MenuItem parent, string label, string icon, Func<bool> isChecked, Action toggle)
    {
        var command = Command(toggle, HasText);
        var option = MenuAction(label, icon, command: command);
        option.IsCheckable = true;
        parent.Items.Add(option);
        parent.SubmenuOpened += (_, _) => option.IsChecked = isChecked();
        return command;
    }

    private static MenuItem Submenu(MenuItem parent, string label, string? icon, Func<bool> enabled, Func<string?>? value = null)
    {
        var menu = MenuAction(label, icon);
        parent.Items.Add(menu);
        parent.SubmenuOpened += (_, _) =>
        {
            menu.IsEnabled = enabled();
            string? detail = value?.Invoke();
            menu.Header = detail is null ? T(label) : $"{T(label)}     {detail}";
        };
        return menu;
    }

    private static void AddChoice(MenuItem parent, string label, Func<bool> isChecked, Action select)
    {
        var item = new MenuItem { Header = label, IsCheckable = true };
        item.Click += (_, _) => select();
        parent.SubmenuOpened += (_, _) => item.IsChecked = isChecked();
        parent.Items.Add(item);
    }

    internal static MenuItem MenuAction(string label, string? icon, string shortcut = "", ICommand? command = null,
        IInputElement? target = null, bool context = false)
    {
        var item = new MenuItem
        {
            Header = T(label), Icon = icon is null ? null : MenuIcon(icon), InputGestureText = shortcut,
            Command = command, CommandTarget = target
        };
        if (context)
            item.SetResourceReference(StyleProperty, "ExplorerMenuItem");
        return item;
    }

    internal static Separator MenuSeparator()
    {
        var separator = new Separator();
        separator.SetResourceReference(StyleProperty, "ExplorerMenuSeparator");
        return separator;
    }

    internal static string Shortcut(string key) => $"{T("EditorControlKey")}+{key}";

    private static string FormatZoom(int value) => (value / 100.0).ToString("P0", Culture);

    private void AddTool(string label, string icon, ICommand command, string shortcut = "")
    {
        string name = T(label);
        var button = new Button { Command = command, Content = MenuIcon(icon), ToolTip = shortcut.Length == 0 ? name : $"{name} ({shortcut})" };
        button.SetResourceReference(StyleProperty, "EditorToolbarButton");
        AutomationProperties.SetName(button, name);
        Toolbar.Children.Add(button);
    }

    private void ToolSeparator()
    {
        var separator = new Border { Width = 1, Margin = new Thickness(5, 5, 5, 5) };
        separator.SetResourceReference(Border.BackgroundProperty, "BorderBrush");
        Toolbar.Children.Add(separator);
    }

    private static Image MenuIcon(string key)
    {
        var image = new Image { Width = 18, Height = 18 };
        image.SetResourceReference(Image.SourceProperty, key + "Icon");
        return image;
    }
}
