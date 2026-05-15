namespace TheVault.WinForms;

public partial class NodePropertiesDialog : Form
{
    private readonly IVaultClient _client;
    private readonly string _path;

    public NodePropertiesDialog(IVaultClient client, string path, bool openPermissionsTab = false)
    {
        _client = client ?? throw new ArgumentNullException(nameof(client));
        _path = VaultPathUtility.Normalize(path);

        InitializeComponent();
        if (openPermissionsTab)
        {
            detailsTabControl.SelectedTab = permissionsTabPage;
        }
    }

    public bool PermissionsChanged { get; private set; }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        LoadDetails();
    }

    private void RefreshButton_Click(object? sender, EventArgs e)
    {
        LoadDetails();
    }

    private void GrantButton_Click(object? sender, EventArgs e)
    {
        using GrantPermissionsDialog dialog = new GrantPermissionsDialog(_path);
        if (dialog.ShowDialog(this) != DialogResult.OK || dialog.PermissionRequest is null)
        {
            return;
        }

        try
        {
            ProgressDialog.Execute(
                this,
                "Granting Permissions",
                "Applying permissions to the selected vault path...",
                _ => _client.GrantAsync(_path, dialog.PermissionRequest.PublicKeyPath, dialog.PermissionRequest.RightsText, dialog.PermissionRequest.DisplayName));

            PermissionsChanged = true;
            LoadDetails();
        }
        catch (Exception ex)
        {
            ShowError("Grant Permissions", ex);
        }
    }

    private void LoadDetails()
    {
        try
        {
            VaultNodeDetails details = ProgressDialog.Execute(
                this,
                "Loading Properties",
                "Reading node details and permissions...",
                _ => _client.GetNodeDetailsAsync(_path));

            PopulateDetails(details);
        }
        catch (Exception ex)
        {
            ShowError("Node Properties", ex);
            DialogResult = DialogResult.Abort;
            Close();
        }
    }

    private void PopulateDetails(VaultNodeDetails details)
    {
        pathTextBox.Text = details.Path;
        nameTextBox.Text = details.Name;
        typeTextBox.Text = details.Type;
        parentPathTextBox.Text = details.ParentPath;
        sizeTextBox.Text = details.Size.ToString("N0");
        createdTextBox.Text = details.CreatedUtc;
        modifiedTextBox.Text = details.ModifiedUtc;
        capabilitiesTextBox.Text = BuildCapabilitiesText(details);

        permissionsListView.BeginUpdate();
        permissionsListView.Items.Clear();

        foreach (VaultPermissionView permission in details.DirectPermissions.OrderBy(permission => permission.UserName, StringComparer.OrdinalIgnoreCase))
        {
            permissionsListView.Items.Add(CreatePermissionItem(permission, "Direct"));
        }

        foreach (VaultPermissionView permission in details.InheritedPermissions.OrderBy(permission => permission.UserName, StringComparer.OrdinalIgnoreCase))
        {
            permissionsListView.Items.Add(CreatePermissionItem(permission, string.IsNullOrWhiteSpace(permission.Source) ? "Inherited" : permission.Source));
        }

        permissionsListView.EndUpdate();
        grantButton.Enabled = details.CanGrant;
    }

    private static ListViewItem CreatePermissionItem(VaultPermissionView permission, string source)
    {
        return new ListViewItem(permission.UserName)
        {
            SubItems =
            {
                permission.UserId,
                string.Join(", ", permission.Rights),
                source
            }
        };
    }

    private static string BuildCapabilitiesText(VaultNodeDetails details)
    {
        List<string> capabilities = new();
        if (details.CanRead)
        {
            capabilities.Add("Read");
        }

        if (details.CanWrite)
        {
            capabilities.Add("Write");
        }

        if (details.CanList)
        {
            capabilities.Add("List");
        }

        if (details.CanGrant)
        {
            capabilities.Add("Grant");
        }

        if (details.CanDelete)
        {
            capabilities.Add("Delete");
        }

        return capabilities.Count == 0 ? "None" : string.Join(", ", capabilities);
    }

    private void ShowError(string title, Exception ex)
    {
        MessageBox.Show(this, ex.Message, title, MessageBoxButtons.OK, MessageBoxIcon.Error);
    }
}
