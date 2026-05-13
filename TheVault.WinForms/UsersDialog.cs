namespace TheVault.WinForms;

public partial class UsersDialog : Form
{
    public UsersDialog(IReadOnlyList<VaultUserView> users)
    {
        InitializeComponent();
        PopulateUsers(users);
    }

    private void PopulateUsers(IReadOnlyList<VaultUserView> users)
    {
        usersListView.BeginUpdate();
        usersListView.Items.Clear();

        foreach (VaultUserView user in users.OrderBy(user => user.Name, StringComparer.OrdinalIgnoreCase))
        {
            ListViewItem item = new ListViewItem(user.Name);
            item.SubItems.Add(user.Id);
            usersListView.Items.Add(item);
        }

        usersListView.EndUpdate();
        countLabel.Text = $"Known users: {users.Count}";
    }
}
