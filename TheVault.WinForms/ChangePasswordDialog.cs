namespace TheVault.WinForms;

/// <summary>
/// Generic "change password" prompt (current + new + confirm). Pure dialog: it only collects and
/// validates input; the caller performs the actual rotation. Used for both the vault password and the
/// private-key password.
/// </summary>
public partial class ChangePasswordDialog : Form
{
    public ChangePasswordDialog(string title, string description)
    {
        InitializeComponent();
        Text = title;
        descriptionLabel.Text = description;
    }

    /// <summary>The current password the user entered (verified by the backend on use).</summary>
    public string CurrentPassword { get; private set; } = string.Empty;

    /// <summary>The chosen new password.</summary>
    public string NewPassword { get; private set; } = string.Empty;

    private void ShowPasswordsCheckBox_CheckedChanged(object? sender, EventArgs e)
    {
        bool reveal = showPasswordsCheckBox.Checked;
        currentTextBox.UseSystemPasswordChar = !reveal;
        newTextBox.UseSystemPasswordChar = !reveal;
        confirmTextBox.UseSystemPasswordChar = !reveal;
    }

    private void OkButton_Click(object? sender, EventArgs e)
    {
        if (currentTextBox.Text.Length == 0)
        {
            Warn("Enter the current password.", currentTextBox);
            return;
        }

        if (newTextBox.Text.Length == 0)
        {
            Warn("Enter the new password.", newTextBox);
            return;
        }

        if (!string.Equals(newTextBox.Text, confirmTextBox.Text, StringComparison.Ordinal))
        {
            Warn("The new password and its confirmation do not match.", confirmTextBox);
            return;
        }

        if (string.Equals(currentTextBox.Text, newTextBox.Text, StringComparison.Ordinal))
        {
            Warn("The new password must differ from the current password.", newTextBox);
            return;
        }

        CurrentPassword = currentTextBox.Text;
        NewPassword = newTextBox.Text;
        DialogResult = DialogResult.OK;
        Close();
    }

    private void Warn(string message, Control focus)
    {
        MessageBox.Show(this, message, "Change Password", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        focus.Focus();
    }
}
