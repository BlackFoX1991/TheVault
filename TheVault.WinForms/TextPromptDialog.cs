namespace TheVault.WinForms;

public partial class TextPromptDialog : Form
{
    public TextPromptDialog(string title, string message, string initialValue = "")
    {
        InitializeComponent();
        Text = title;
        messageLabel.Text = message;
        valueTextBox.Text = initialValue;
    }

    public string PromptText => valueTextBox.Text.Trim();

    public static string? Prompt(IWin32Window owner, string title, string message, string initialValue = "")
    {
        using TextPromptDialog dialog = new TextPromptDialog(title, message, initialValue);
        return dialog.ShowDialog(owner) == DialogResult.OK ? dialog.PromptText : null;
    }

    private void TextPromptDialog_Shown(object? sender, EventArgs e)
    {
        valueTextBox.Focus();
        valueTextBox.SelectAll();
    }
}
