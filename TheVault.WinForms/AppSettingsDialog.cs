namespace TheVault.WinForms;

/// <summary>
/// Application-wide settings (stored in <see cref="UiStateStore"/>): startup-wizard toggle, window
/// layout memory, verify-on-open, auto-lock timeout, defaults for new vaults, and management of the
/// recent-vaults list. Pure UI here; persistence is delegated to the store.
/// </summary>
public partial class AppSettingsDialog : Form
{
    public AppSettingsDialog()
    {
        InitializeComponent();

        UiStateStore store = UiStateStore.Instance;
        rememberLayoutCheckBox.Checked = store.RememberWindowLayout;
        verifyOnOpenCheckBox.Checked = store.VerifyOnOpen;
        autoLockNumericUpDown.Value = Math.Clamp(store.AutoLockMinutes, (int)autoLockNumericUpDown.Minimum, (int)autoLockNumericUpDown.Maximum);
        defaultCompressCheckBox.Checked = store.DefaultCompressContent;
        defaultPreferExternalKeyCheckBox.Checked = store.DefaultPreferExternalKey;

        PopulateRecentVaults();
    }

    private void PopulateRecentVaults()
    {
        recentListView.BeginUpdate();
        recentListView.Items.Clear();
        foreach (RecentVaultEntry entry in UiStateStore.Instance.GetRecentVaults())
        {
            ListViewItem item = new ListViewItem(string.IsNullOrWhiteSpace(entry.Name) ? "(unnamed)" : entry.Name);
            item.SubItems.Add(entry.VaultPath);
            item.Tag = entry.VaultPath;
            recentListView.Items.Add(item);
        }

        recentListView.EndUpdate();
    }

    private void RemoveRecentButton_Click(object? sender, EventArgs e)
    {
        if (recentListView.SelectedItems.Count == 0 || recentListView.SelectedItems[0].Tag is not string vaultPath)
        {
            return;
        }

        UiStateStore.Instance.RemoveRecentVault(vaultPath);
        PopulateRecentVaults();
    }

    private void ClearRecentButton_Click(object? sender, EventArgs e)
    {
        if (recentListView.Items.Count == 0)
        {
            return;
        }

        DialogResult choice = MessageBox.Show(
            this,
            "Remove all entries from the recent-vaults list? This does not delete any vault.",
            "Clear Recent Vaults",
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Question);
        if (choice == DialogResult.Yes)
        {
            UiStateStore.Instance.ClearRecentVaults();
            PopulateRecentVaults();
        }
    }

    private void OkButton_Click(object? sender, EventArgs e)
    {
        UiStateStore store = UiStateStore.Instance;
        store.RememberWindowLayout = rememberLayoutCheckBox.Checked;
        store.VerifyOnOpen = verifyOnOpenCheckBox.Checked;
        store.AutoLockMinutes = (int)autoLockNumericUpDown.Value;
        store.DefaultCompressContent = defaultCompressCheckBox.Checked;
        store.DefaultPreferExternalKey = defaultPreferExternalKeyCheckBox.Checked;

        DialogResult = DialogResult.OK;
        Close();
    }
}
