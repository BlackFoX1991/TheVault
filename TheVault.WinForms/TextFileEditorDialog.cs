namespace TheVault.WinForms;

public partial class TextFileEditorDialog : Form
{
    private readonly bool _allowPathEdit;
    private readonly bool _allowSave;
    private readonly bool _isText;

    public TextFileEditorDialog(
        string title,
        string description,
        string path,
        string content,
        bool allowPathEdit,
        bool allowSave,
        bool isText)
    {
        _allowPathEdit = allowPathEdit;
        _allowSave = allowSave;
        _isText = isText;

        InitializeComponent();
        Text = title;
        descriptionLabel.Text = description;
        pathTextBox.Text = path;
        contentTextBox.Text = content;
        contentTextBox.ReadOnly = !allowSave || !isText;
        saveButton.Enabled = allowSave && isText;
        pathTextBox.ReadOnly = !allowPathEdit;

        if (!isText)
        {
            statusLabel.Text = "This file is not text content. The content is shown in read-only mode.";
        }
        else if (!allowSave)
        {
            statusLabel.Text = "You can review the text content, but the current session cannot overwrite this file.";
        }
        else
        {
            statusLabel.Text = "Edit the content below and save it back into the vault.";
        }
    }

    public string VaultPath => VaultPathUtility.Normalize(pathTextBox.Text);

    public string ContentText => contentTextBox.Text;

    private void SaveButton_Click(object? sender, EventArgs e)
    {
        if (_allowPathEdit && string.IsNullOrWhiteSpace(pathTextBox.Text))
        {
            MessageBox.Show(this, "Enter the destination vault path.", "Missing Path", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            pathTextBox.Focus();
            return;
        }

        if (!_isText)
        {
            MessageBox.Show(this, "Only text files can be saved with this dialog.", "Unsupported Content", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        DialogResult = DialogResult.OK;
        Close();
    }
}
