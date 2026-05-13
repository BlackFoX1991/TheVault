namespace TheVault.WinForms;

public partial class GrantPermissionsDialog : Form
{
    private static readonly (string Value, string Label)[] AvailableRights =
    {
        ("read", "Read"),
        ("list", "List"),
        ("write", "Write"),
        ("create", "Create"),
        ("delete", "Delete"),
        ("admin", "Admin"),
        ("owner", "Owner")
    };

    public GrantPermissionsDialog(string targetPath)
    {
        InitializeComponent();
        targetPathTextBox.Text = VaultPathUtility.GetDisplayPath(targetPath);

        foreach ((string value, string label) in AvailableRights)
        {
            int index = rightsCheckedListBox.Items.Add(new RightItem(value, label));
            rightsCheckedListBox.SetItemChecked(index, value == "read");
        }
    }

    public GrantPermissionRequest? PermissionRequest { get; private set; }

    private void BrowsePublicKeyButton_Click(object? sender, EventArgs e)
    {
        using OpenFileDialog dialog = new OpenFileDialog
        {
            Title = "Select Public Key",
            Filter = "Public key files (*.pem;*.pub)|*.pem;*.pub|All files (*.*)|*.*",
            CheckFileExists = true,
            Multiselect = false
        };

        if (dialog.ShowDialog(this) == DialogResult.OK)
        {
            publicKeyTextBox.Text = dialog.FileName;
        }
    }

    private void OkButton_Click(object? sender, EventArgs e)
    {
        string publicKeyPath = publicKeyTextBox.Text.Trim();
        if (publicKeyPath.Length == 0)
        {
            MessageBox.Show(this, "Select the public key file that should receive access.", "Missing Public Key", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            publicKeyTextBox.Focus();
            return;
        }

        if (!File.Exists(publicKeyPath))
        {
            MessageBox.Show(this, "The selected public key file does not exist.", "Invalid Public Key", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            publicKeyTextBox.Focus();
            return;
        }

        List<string> rights = rightsCheckedListBox.CheckedItems
            .OfType<RightItem>()
            .Select(item => item.Value)
            .ToList();

        if (rights.Count == 0)
        {
            MessageBox.Show(this, "Select at least one permission to grant.", "No Permissions Selected", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            rightsCheckedListBox.Focus();
            return;
        }

        PermissionRequest = new GrantPermissionRequest(publicKeyPath, displayNameTextBox.Text, rights);
        DialogResult = DialogResult.OK;
        Close();
    }

    private sealed class RightItem
    {
        public RightItem(string value, string label)
        {
            Value = value;
            Label = label;
        }

        public string Value { get; }

        public string Label { get; }

        public override string ToString()
        {
            return Label;
        }
    }
}
