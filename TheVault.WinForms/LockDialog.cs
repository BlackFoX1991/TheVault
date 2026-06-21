namespace TheVault.WinForms;

/// <summary>
/// Modal lock screen shown by the auto-lock timer. Collects the vault password so the caller can
/// re-verify it; <see cref="DialogResult.OK"/> means "try to unlock", anything else means "exit".
/// </summary>
public partial class LockDialog : Form
{
    public LockDialog(string vaultPath)
    {
        InitializeComponent();
        if (!string.IsNullOrWhiteSpace(vaultPath))
        {
            vaultLabel.Text = $"Enter the vault password to continue.{Environment.NewLine}{vaultPath}";
        }
    }

    public string Password { get; private set; } = string.Empty;

    private void UnlockButton_Click(object? sender, EventArgs e)
    {
        if (passwordTextBox.Text.Length == 0)
        {
            passwordTextBox.Focus();
            return;
        }

        Password = passwordTextBox.Text;
        DialogResult = DialogResult.OK;
        Close();
    }

    private void ExitButton_Click(object? sender, EventArgs e)
    {
        DialogResult = DialogResult.Cancel;
        Close();
    }
}
