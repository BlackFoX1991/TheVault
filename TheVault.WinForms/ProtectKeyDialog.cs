namespace TheVault.WinForms;

public partial class ProtectKeyDialog : Form
{
    public ProtectKeyDialog()
    {
        InitializeComponent();
    }

    public ProtectKeyRequest? Request { get; private set; }

    private void BrowseSourceButton_Click(object? sender, EventArgs e)
    {
        using OpenFileDialog dialog = new OpenFileDialog
        {
            Title = "Select Source Private Key",
            Filter = "PEM files (*.pem)|*.pem|All files (*.*)|*.*",
            CheckFileExists = true,
            Multiselect = false
        };

        if (dialog.ShowDialog(this) == DialogResult.OK)
        {
            sourcePathTextBox.Text = dialog.FileName;
        }
    }

    private void BrowseOutputButton_Click(object? sender, EventArgs e)
    {
        using SaveFileDialog dialog = new SaveFileDialog
        {
            Title = "Protected Key Container",
            Filter = "Key container (*.json)|*.json|All files (*.*)|*.*",
            OverwritePrompt = true
        };

        if (dialog.ShowDialog(this) == DialogResult.OK)
        {
            outputPathTextBox.Text = dialog.FileName;
        }
    }

    private void OkButton_Click(object? sender, EventArgs e)
    {
        if (string.IsNullOrWhiteSpace(sourcePathTextBox.Text))
        {
            MessageBox.Show(this, "Select the source private key file.", "Missing Source Key", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            sourcePathTextBox.Focus();
            return;
        }

        if (string.IsNullOrWhiteSpace(outputPathTextBox.Text))
        {
            MessageBox.Show(this, "Select the output key container path.", "Missing Output Path", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            outputPathTextBox.Focus();
            return;
        }

        if (string.IsNullOrWhiteSpace(passwordTextBox.Text))
        {
            MessageBox.Show(this, "Enter the password that should protect the generated container.", "Missing Password", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            passwordTextBox.Focus();
            return;
        }

        Request = new ProtectKeyRequest(sourcePathTextBox.Text.Trim(), outputPathTextBox.Text.Trim(), passwordTextBox.Text);
        DialogResult = DialogResult.OK;
        Close();
    }
}
