namespace TheVault.WinForms;

public partial class GenerateKeyDialog : Form
{
    public GenerateKeyDialog() : this(VaultCryptoProfile.Rsa)
    {
    }

    public GenerateKeyDialog(VaultCryptoProfile profile)
    {
        InitializeComponent();
        bitsComboBox.SelectedIndex = 1;
        cryptoProfileComboBox.SelectedIndexChanged += (_, _) =>
        {
            bitsComboBox.Enabled = SelectedProfile == VaultCryptoProfile.Rsa;
            bitsLabel.Enabled = bitsComboBox.Enabled;
        };
        cryptoProfileComboBox.SelectedIndex = profile == VaultCryptoProfile.PostQuantum ? 1 : 0;
    }

    private VaultCryptoProfile SelectedProfile =>
        cryptoProfileComboBox.SelectedIndex == 1 ? VaultCryptoProfile.PostQuantum : VaultCryptoProfile.Rsa;

    public KeyGenerationRequest? Request { get; private set; }

    private void BrowseOutputButton_Click(object? sender, EventArgs e)
    {
        using SaveFileDialog dialog = new SaveFileDialog
        {
            Title = "Generate Key Container",
            Filter = "Key container (*.json)|*.json|All files (*.*)|*.*",
            FileName = "new-user.key.json",
            OverwritePrompt = true
        };

        if (dialog.ShowDialog(this) == DialogResult.OK)
        {
            outputPathTextBox.Text = dialog.FileName;
        }
    }

    private void OkButton_Click(object? sender, EventArgs e)
    {
        if (string.IsNullOrWhiteSpace(outputPathTextBox.Text))
        {
            MessageBox.Show(this, "Select the output key path.", "Missing Output Path", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            outputPathTextBox.Focus();
            return;
        }

        if (string.IsNullOrWhiteSpace(passwordTextBox.Text))
        {
            MessageBox.Show(this, "Enter the password that should protect the generated key.", "Missing Password", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            passwordTextBox.Focus();
            return;
        }

        Request = new KeyGenerationRequest(outputPathTextBox.Text.Trim(), passwordTextBox.Text, int.Parse(bitsComboBox.Text, System.Globalization.CultureInfo.InvariantCulture))
        {
            Profile = SelectedProfile
        };
        DialogResult = DialogResult.OK;
        Close();
    }
}
