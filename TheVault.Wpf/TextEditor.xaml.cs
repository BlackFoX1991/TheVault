using System.Globalization;
using System.Text;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Documents;
using ICSharpCode.AvalonEdit.Editing;
using ICSharpCode.AvalonEdit.Highlighting;
using TheVault.Text;

namespace TheVault.Wpf;

internal sealed partial class TextEditor : UserControl
{
    private int _fontSize = 15;
    private int _characters;

    internal TextEditor(string text, bool editable)
    {
        InitializeComponent();
        Document.Options.EnableHyperlinks = false;
        Document.Options.EnableEmailHyperlinks = false;
        Document.Options.CutCopyWholeLine = false;
        Document.Text = TextEncodingService.NormalizeNewlines(text, "\r\n");
        Document.IsReadOnly = !editable;
        Document.IsModified = false;
        Document.TextArea.SetResourceReference(TextArea.SelectionBrushProperty, "AccentWash");
        Document.TextArea.SetResourceReference(TextArea.SelectionForegroundProperty, "TextBrush");
        Document.Document.UndoStack.SizeLimit = 100;
        Document.Document.UndoStack.PropertyChanged += (_, _) => Changed?.Invoke(this, EventArgs.Empty);
        Document.TextChanged += (_, _) => CountCharacters();
        Document.TextArea.Caret.PositionChanged += (_, _) => Changed?.Invoke(this, EventArgs.Empty);
        Document.PreviewMouseWheel += (_, e) =>
        {
            if (Keyboard.Modifiers != ModifierKeys.Control)
                return;
            SetZoom(Zoom + Math.Sign(e.Delta) * 10);
            e.Handled = true;
        };
        Query.TextChanged += (_, _) => SetSearchFeedback(null);
        CountCharacters();
        UpdateFontSize();

        var context = new ContextMenu();
        context.SetResourceReference(StyleProperty, "ExplorerContextMenu");
        foreach (var (command, label, icon, key) in new (ICommand? Command, string Label, string Icon, string Key)[]
        {
            (ApplicationCommands.Undo, "EditorUndo", "Undo", "Z"),
            (ApplicationCommands.Redo, "EditorRedo", "Redo", "Y"),
            (null, "", "", ""),
            (ApplicationCommands.Cut, "Cut", "Cut", "X"),
            (ApplicationCommands.Copy, "Copy", "Copy", "C"),
            (ApplicationCommands.Paste, "Paste", "Paste", "V"),
            (EditingCommands.Delete, "Delete", "Delete", T("EditorDeleteKey")),
            (null, "", "", ""),
            (ApplicationCommands.SelectAll, "EditorSelectAll", "Selection", "A")
        })
        {
            if (command is null)
                context.Items.Add(EditorWindow.MenuSeparator());
            else
                context.Items.Add(EditorWindow.MenuAction(label, icon, label == "Delete" ? key : EditorWindow.Shortcut(key), command, Document.TextArea, context: true));
        }
        context.Items.Add(EditorWindow.MenuSeparator());
        var find = EditorWindow.MenuAction("EditorFind", "Search", EditorWindow.Shortcut("F"), context: true);
        find.Click += (_, _) => OpenSearch(replace: false);
        context.Items.Add(find);
        Document.ContextMenu = context;
    }

    internal event EventHandler? Changed;
    internal string Text => Document.Text;
    internal bool IsModified => !Document.Document.UndoStack.IsOriginalFile;
    internal int Zoom { get; private set; } = 100;
    internal int BaseFontSize => _fontSize;
    internal IInputElement EditTarget => Document.TextArea;
    internal bool WordWrap { get => Document.WordWrap; set => Document.WordWrap = value; }
    internal bool LineNumbers { get => Document.ShowLineNumbers; set => Document.ShowLineNumbers = value; }
    internal int TabWidth { get => Document.Options.IndentationSize; set => Document.Options.IndentationSize = value; }
    internal bool UseSpaces { get => Document.Options.ConvertTabsToSpaces; set => Document.Options.ConvertTabsToSpaces = value; }
    internal bool ShowWhitespace
    {
        get => Document.Options.ShowSpaces;
        set => Document.Options.ShowSpaces = Document.Options.ShowTabs = value;
    }

    internal string Position
    {
        get
        {
            int offset = Document.CaretOffset;
            var line = Document.Document.GetLineByOffset(offset);
            int column = 1;
            foreach (Rune _ in Document.Document.GetText(line.Offset, offset - line.Offset).EnumerateRunes())
                column++;
            return T("EditorPosition", line.LineNumber, column, _characters);
        }
    }

    internal void FocusDocument() => Document.TextArea.Focus();
    internal void MarkSaved() => Document.Document.UndoStack.MarkAsOriginalFile();

    internal void SetFontSize(int size)
    {
        _fontSize = size;
        UpdateFontSize();
    }

    internal void SetZoom(int value)
    {
        Zoom = Math.Clamp(value, 50, 200);
        UpdateFontSize();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    internal void SetHighlighting(IHighlightingDefinition? definition) => Document.SyntaxHighlighting = definition;

    internal void Clear()
    {
        Document.ContextMenu.IsOpen = false;
        Document.Document.UndoStack.SizeLimit = 0;
        Document.Clear();
        Document.Document.UndoStack.ClearAll();
        Query.Clear();
        Replacement.Clear();
        LineInput.Clear();
    }

    private void UpdateFontSize() => Document.FontSize = _fontSize * Zoom / 100.0;

    private void CountCharacters()
    {
        string text = Document.Text;
        _characters = text.Length;
        for (int i = 1; i < text.Length; i++)
            if ((text[i - 1] == '\r' && text[i] == '\n') || char.IsSurrogatePair(text[i - 1], text[i]))
                _characters--;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    internal void OpenSearch(bool replace)
    {
        GoToBar.Visibility = Visibility.Collapsed;
        SearchBar.Visibility = Visibility.Visible;
        ReplaceBar.Visibility = replace ? Visibility.Visible : Visibility.Collapsed;
        string selection = Document.SelectedText;
        if (Document.SelectionLength > 0 && selection.IndexOfAny(['\r', '\n']) < 0)
            Query.Text = selection;
        SetSearchFeedback(null);
        Query.Focus();
        Query.SelectAll();
    }

    internal void OpenGoTo()
    {
        SearchBar.Visibility = Visibility.Collapsed;
        GoToBar.Visibility = Visibility.Visible;
        LineFeedback.Text = T("EditorLineRange", Document.LineCount);
        LineInput.Text = (Document.TextArea.Caret.Line).ToString(Culture);
        LineInput.Focus();
        LineInput.SelectAll();
    }

    internal bool DismissOverlay()
    {
        if (Document.ContextMenu.IsOpen)
        {
            Document.ContextMenu.IsOpen = false;
            return true;
        }
        if (SearchBar.Visibility == Visibility.Collapsed && GoToBar.Visibility == Visibility.Collapsed)
            return false;
        SearchBar.Visibility = GoToBar.Visibility = Visibility.Collapsed;
        FocusDocument();
        return true;
    }

    internal void RepeatFind(bool backward)
    {
        if (Query.Text.Length == 0)
            OpenSearch(replace: false);
        else
        {
            if (SearchBar.Visibility == Visibility.Collapsed)
            {
                GoToBar.Visibility = Visibility.Collapsed;
                SearchBar.Visibility = Visibility.Visible;
            }
            Find(backward);
        }
    }

    private void Find(bool backward)
    {
        string query = Query.Text;
        if (query.Length == 0)
        {
            Query.Focus();
            return;
        }
        string text = Document.Text;
        int index = backward
            ? text.AsSpan(0, Document.SelectionStart).LastIndexOf(query.AsSpan(), StringComparison.OrdinalIgnoreCase)
            : text.IndexOf(query, Document.SelectionStart + Document.SelectionLength, StringComparison.OrdinalIgnoreCase);
        if (index < 0)
        {
            index = backward ? text.LastIndexOf(query, StringComparison.OrdinalIgnoreCase)
                : text.IndexOf(query, StringComparison.OrdinalIgnoreCase);
        }
        SetSearchFeedback(index < 0 ? T("EditorNoMatch") : null);
        if (index >= 0)
            SelectAndReveal(index, query.Length);
    }

    private void Replace_Click(object sender, RoutedEventArgs e)
    {
        if (Document.IsReadOnly || Query.Text.Length == 0)
            return;
        if (string.Equals(Document.SelectedText, Query.Text, StringComparison.OrdinalIgnoreCase))
        {
            int end = Document.SelectionStart + Replacement.Text.Length;
            Document.SelectedText = Replacement.Text;
            Document.Select(end, 0);
        }
        Find(backward: false);
    }

    private void ReplaceAll_Click(object sender, RoutedEventArgs e)
    {
        string query = Query.Text;
        if (Document.IsReadOnly || query.Length == 0)
            return;
        string text = Document.Text;
        int count = 0;
        int end = 0;
        var output = new StringBuilder(text.Length);
        for (int match = text.IndexOf(query, StringComparison.OrdinalIgnoreCase); match >= 0;
             match = text.IndexOf(query, end, StringComparison.OrdinalIgnoreCase))
        {
            output.Append(text, end, match - end);
            output.Append(Replacement.Text);
            end = match + query.Length;
            count++;
        }
        if (count > 0)
        {
            output.Append(text, end, text.Length - end);
            int caret = Document.CaretOffset;
            Document.Document.Replace(0, text.Length, output.ToString());
            SelectAndReveal(Math.Min(caret, Document.Text.Length), 0);
        }
        SetSearchFeedback(count == 0 ? T("EditorNoMatch") : T("EditorReplaced", count));
    }

    private void GoToLine()
    {
        if (!int.TryParse(LineInput.Text, NumberStyles.Integer, Culture, out int line) || line < 1 || line > Document.LineCount)
        {
            LineFeedback.Text = T("EditorInvalidLine", Document.LineCount);
            return;
        }
        DismissOverlay();
        SelectAndReveal(Document.Document.GetLineByNumber(line).Offset, 0);
    }

    private void SelectAndReveal(int start, int length)
    {
        Document.Select(start, length);
        var location = Document.Document.GetLocation(start);
        Document.ScrollTo(location.Line, location.Column);
    }

    private void SetSearchFeedback(string? text)
    {
        SearchFeedback.Text = text ?? "";
        SearchFeedback.Visibility = text is null ? Visibility.Collapsed : Visibility.Visible;
        if (text is not null)
            UIElementAutomationPeer.CreatePeerForElement(SearchFeedback)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
    }

    private void FindNext_Click(object sender, RoutedEventArgs e) => Find(backward: false);
    private void FindPrevious_Click(object sender, RoutedEventArgs e) => Find(backward: true);
    private void CloseSearch_Click(object sender, RoutedEventArgs e) => DismissOverlay();
    private void GoTo_Click(object sender, RoutedEventArgs e) => GoToLine();

    private void Query_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        Find(Keyboard.Modifiers == ModifierKeys.Shift);
        e.Handled = true;
    }

    private void LineInput_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        GoToLine();
        e.Handled = true;
    }

}

