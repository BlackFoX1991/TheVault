namespace TheVault.WinForms;

public partial class ExportPublicKeyDialog : Form
{
    public ExportPublicKeyDialog(string? initialKeyPath = null)
    {
        InitializeComponent();
        keyPathTextBox.Text = initialKeyPath ?? string.Empty;
    }

    public PublicKeyExportRequest? Request { get; private set; }

    private void BrowseKeyButton_Click(object? sender, EventArgs e)
    {
        using OpenFileDialog dialog = new OpenFileDialog
        {
            Title = "Select Key Container",
            Filter = "Key container (*.json)|*.json|All files (*.*)|*.*",
            CheckFileExists = true,
            Multiselect = false
        };

        if (dialog.ShowDialog(this) == DialogResult.OK)
        {
            keyPathTextBox.Text = dialog.FileName;
        }
    }

    private void BrowseOutputButton_Click(object? sender, EventArgs e)
    {
        using SaveFileDialog dialog = new SaveFileDialog
        {
            Title = "Export Public Key",
            Filter = "PEM files (*.pem)|*.pem|All files (*.*)|*.*",
            FileName = "public-key.pem",
            OverwritePrompt = true
        };

        if (dialog.ShowDialog(this) == DialogResult.OK)
        {
            outputPathTextBox.Text = dialog.FileName;
        }
    }

    private void OkButton_Click(object? sender, EventArgs e)
    {
        if (string.IsNullOrWhiteSpace(keyPathTextBox.Text))
        {
            MessageBox.Show(this, "Select the key container that should be used.", "Missing Key Path", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            keyPathTextBox.Focus();
            return;
        }

        if (string.IsNullOrWhiteSpace(passwordTextBox.Text))
        {
            MessageBox.Show(this, "Enter the key password.", "Missing Password", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            passwordTextBox.Focus();
            return;
        }

        Request = new PublicKeyExportRequest(keyPathTextBox.Text.Trim(), passwordTextBox.Text, string.IsNullOrWhiteSpace(outputPathTextBox.Text) ? null : outputPathTextBox.Text.Trim());
        DialogResult = DialogResult.OK;
        Close();
    }
}
