using TheVault.Text;

namespace TheVault.WinForms;

public partial class TextFileEditorDialog : Form
{
    private readonly bool _allowPathEdit;
    private readonly bool _allowSave;
    private readonly bool _isText;

    private TextEncodingOption _encoding;
    private string _newline;

    /// <param name="content">The raw file bytes. The dialog detects the encoding itself (preserving BOM
    /// and line endings) so a text file keeps its original on-disk form unless the user changes it.</param>
    public TextFileEditorDialog(
        string title,
        string description,
        string path,
        byte[] content,
        bool allowPathEdit,
        bool allowSave)
    {
        ArgumentNullException.ThrowIfNull(content);

        _allowPathEdit = allowPathEdit;

        InitializeComponent();

        EncodingDetectionResult detection = TextEncodingService.Detect(content);
        _isText = detection.IsText;
        _encoding = detection.Encoding;
        _allowSave = allowSave && _isText;

        Text = title;
        descriptionLabel.Text = description;
        pathTextBox.Text = path;
        pathTextBox.ReadOnly = !allowPathEdit;

        // No length cap (the default multiline cap would silently truncate large files).
        contentTextBox.MaxLength = 0;
        contentTextBox.Text = _isText ? _encoding.Decode(content) : string.Empty;
        contentTextBox.ReadOnly = !_allowSave;
        _newline = TextEncodingService.DetectNewline(contentTextBox.Text);

        saveButton.Enabled = _allowSave;
        statusLabel.AutoEllipsis = true;

        if (_allowSave)
        {
            statusLabel.Cursor = Cursors.Hand;
            statusLabel.Click += StatusLabel_Click;
        }

        UpdateStatusLabel();
    }

    public string VaultPath => VaultPathUtility.Normalize(pathTextBox.Text);

    /// <summary>The bytes to write back, encoded with the selected encoding and the file's original line
    /// ending. For a binary file (read-only) this returns an empty array; the caller must not save.</summary>
    public byte[] ContentBytes => _isText
        ? _encoding.Encode(TextEncodingService.NormalizeNewlines(contentTextBox.Text, _newline))
        : Array.Empty<byte>();

    private void UpdateStatusLabel()
    {
        if (!_isText)
        {
            statusLabel.Text = "Binary content — shown read-only. Use Export to save the original bytes.";
            return;
        }

        string newlineName = _newline switch
        {
            "\r\n" => "CRLF",
            "\n" => "LF",
            "\r" => "CR",
            _ => "CRLF",
        };

        statusLabel.Text = _allowSave
            ? $"Encoding: {_encoding.DisplayName}   ·   {newlineName}   ·   click to change encoding"
            : $"Encoding: {_encoding.DisplayName}   ·   {newlineName}";
    }

    private void StatusLabel_Click(object? sender, EventArgs e)
    {
        BuildEncodingMenu().Show(statusLabel, new Point(0, statusLabel.Height));
    }

    private ContextMenuStrip BuildEncodingMenu()
    {
        ContextMenuStrip menu = new();

        foreach (TextEncodingOption option in TextEncodingService.CommonOptions)
        {
            menu.Items.Add(CreateEncodingItem(option));
        }

        menu.Items.Add(new ToolStripSeparator());

        ToolStripMenuItem more = new("All encodings");
        foreach (TextEncodingOption option in TextEncodingService.AllOptions)
        {
            more.DropDownItems.Add(CreateEncodingItem(option));
        }
        menu.Items.Add(more);

        return menu;
    }

    private ToolStripMenuItem CreateEncodingItem(TextEncodingOption option)
    {
        ToolStripMenuItem item = new(option.DisplayName)
        {
            Checked = string.Equals(option.Id, _encoding.Id, StringComparison.OrdinalIgnoreCase),
            Tag = option,
        };
        item.Click += (_, _) =>
        {
            _encoding = option;
            UpdateStatusLabel();
        };
        return item;
    }

    private void SaveButton_Click(object? sender, EventArgs e)
    {
        if (_allowPathEdit && string.IsNullOrWhiteSpace(pathTextBox.Text))
        {
            MessageBox.Show(this, "Enter the destination vault path.", "Missing Path", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            pathTextBox.Focus();
            return;
        }

        if (!_allowSave)
        {
            return;
        }

        DialogResult = DialogResult.OK;
        Close();
    }
}
