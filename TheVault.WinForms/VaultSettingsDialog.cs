namespace TheVault.WinForms;

/// <summary>
/// Settings for the currently open vault: edit the (MAC-protected) vault name and the per-machine
/// external-key flag, rotate the vault and key passwords, and run verify/repair. All vault work goes
/// through the toolkit; this code-behind owns the behaviour while the Designer stays purely visual.
/// </summary>
public partial class VaultSettingsDialog : Form
{
    private readonly IVaultToolkit _toolkit;
    private VaultConnectionOptions _connection;
    private VaultOverview _overview;
    private VaultSessionInfo _sessionInfo;
    private readonly string _initialName;
    private readonly bool _initialPreferExternalKey;
    private bool _credentialsChanged;
    private bool _metadataChanged;

    public VaultSettingsDialog(VaultSessionContext session)
    {
        ArgumentNullException.ThrowIfNull(session);
        _toolkit = session.Toolkit;
        _connection = session.Connection;
        _overview = session.Overview;
        _sessionInfo = session.SessionInfo;

        InitializeComponent();

        RecentVaultEntry? known = UiStateStore.Instance.FindVault(_connection.VaultPath);
        _initialName = _overview.Name ?? known?.Name ?? string.Empty;
        _initialPreferExternalKey = known?.PreferExternalKey ?? false;

        nameTextBox.Text = _initialName;
        preferExternalKeyCheckBox.Checked = _initialPreferExternalKey;
        RefreshInfo();
    }

    /// <summary>The updated connection when the vault/key password changed and the caller must reopen
    /// the session with it; otherwise <c>null</c>.</summary>
    public VaultConnectionOptions? UpdatedConnection => _credentialsChanged ? _connection : null;

    /// <summary>True when something changed that the main window should refresh for.</summary>
    public bool NeedsReload => _credentialsChanged || _metadataChanged;

    private void ChangeVaultPasswordButton_Click(object? sender, EventArgs e)
    {
        using ChangePasswordDialog dialog = new ChangePasswordDialog(
            "Change Vault Password",
            "This re-encrypts the index, node segments and journal under a key derived from the new password.");
        if (dialog.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        VaultConnectionOptions withCurrent = _connection with { VaultPassword = dialog.CurrentPassword };
        try
        {
            ProgressDialog.Execute(
                this,
                "Change Vault Password",
                "Re-encrypting the vault under the new password...",
                options => _toolkit.ChangeVaultPasswordAsync(withCurrent, dialog.NewPassword, options.CancellationToken));
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Change Vault Password Failed", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }

        _connection = _connection with { VaultPassword = dialog.NewPassword };
        _credentialsChanged = true;
        RefreshInfo();
        MessageBox.Show(this, "The vault password was changed.", "Vault Password Changed", MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    private void ChangeKeyPasswordButton_Click(object? sender, EventArgs e)
    {
        string keyPath = _sessionInfo.KeyPath;
        if (string.IsNullOrWhiteSpace(keyPath) || !File.Exists(keyPath))
        {
            MessageBox.Show(this, "The private key file for this session could not be located.", "Change Key Password", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        using ChangePasswordDialog dialog = new ChangePasswordDialog(
            "Change Key Password",
            $"Re-wraps the private key file:{Environment.NewLine}{keyPath}");
        if (dialog.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        try
        {
            ProgressDialog.Execute(
                this,
                "Change Key Password",
                "Re-wrapping the private key with the new password...",
                options => _toolkit.ChangeKeyPasswordAsync(keyPath, dialog.CurrentPassword, dialog.NewPassword, options.CancellationToken));
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Change Key Password Failed", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }

        _connection = _connection with { KeyPassword = dialog.NewPassword };
        _credentialsChanged = true;
        MessageBox.Show(this, "The key password was changed.", "Key Password Changed", MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    private void VerifyButton_Click(object? sender, EventArgs e)
    {
        try
        {
            IReadOnlyList<string> messages = ProgressDialog.Execute(
                this,
                "Verify Integrity",
                "Checking the journal, vault state, and file contents...",
                options => _toolkit.CreateClient(_connection).VerifyAsync(options.CancellationToken, options.MaxDegreeOfParallelism));
            MessageBox.Show(this, string.Join(Environment.NewLine, messages), "Integrity Verified", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            // Only a freshness-manifest mismatch is repairable; offer it then.
            if (ex.Message.Contains("freshness manifest", StringComparison.Ordinal)
                && MessageBox.Show(this,
                    $"Integrity check failed:{Environment.NewLine}{ex.Message}{Environment.NewLine}{Environment.NewLine}If this followed a crash (not tampering), the freshness manifest can be rebuilt. Repair now?",
                    "Integrity Check Failed", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) == DialogResult.Yes)
            {
                RunRepair();
                return;
            }

            MessageBox.Show(this, ex.Message, "Integrity Check Failed", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void RepairButton_Click(object? sender, EventArgs e)
    {
        DialogResult choice = MessageBox.Show(
            this,
            "Repair re-blesses the current on-disk state as authentic. Only do this after a crash, never when tampering is suspected. Continue?",
            "Repair Vault",
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Warning);
        if (choice == DialogResult.Yes)
        {
            RunRepair();
        }
    }

    private void RunRepair()
    {
        try
        {
            IReadOnlyList<string> messages = ProgressDialog.Execute(
                this,
                "Repair Vault",
                "Rebuilding the freshness manifest from the current vault state...",
                options => _toolkit.RepairVaultAsync(_connection, options.CancellationToken));
            _metadataChanged = true;
            MessageBox.Show(this, string.Join(Environment.NewLine, messages), "Repair Complete", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Repair Failed", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void OkButton_Click(object? sender, EventArgs e)
    {
        string? newName = NormalizeOptional(nameTextBox.Text);
        bool nameChanged = !string.Equals(newName ?? string.Empty, _initialName, StringComparison.Ordinal);

        if (nameChanged)
        {
            try
            {
                ProgressDialog.Execute(
                    this,
                    "Update Vault Name",
                    "Writing the vault name to the metadata...",
                    options => _toolkit.SetVaultNameAsync(_connection, newName, options.CancellationToken));
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, "Update Vault Name Failed", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            _metadataChanged = true;
        }

        // Persist the per-machine label and external-key flag locally.
        UiStateStore.Instance.RememberRecentVault(
            _connection.VaultPath,
            _connection.KeyPath,
            newName,
            preferExternalKeyCheckBox.Checked);

        DialogResult = DialogResult.OK;
        Close();
    }

    private void RefreshInfo()
    {
        infoListView.BeginUpdate();
        infoListView.Items.Clear();
        AddInfo("Vault folder", _overview.VaultPath);
        AddInfo("Name", string.IsNullOrWhiteSpace(_overview.Name) ? "(none)" : _overview.Name!);
        AddInfo("Vault ID", _overview.VaultId);
        AddInfo("Format", $"{_overview.Format} v{_overview.Version}");
        AddInfo("Compression", _overview.ContentCompression);
        AddInfo("Owner ID", _overview.OwnerId);
        AddInfo("Key path", _sessionInfo.KeyPath);
        AddInfo("Created", _overview.CreatedUtc);
        AddInfo("Nodes / Users", $"{_overview.NodeCount} / {_overview.UserCount}");
        AddInfo("Journal entries", _overview.JournalCount.ToString());
        infoListView.EndUpdate();
    }

    private void AddInfo(string key, string value)
    {
        ListViewItem item = new ListViewItem(key);
        item.SubItems.Add(value ?? string.Empty);
        infoListView.Items.Add(item);
    }

    private static string? NormalizeOptional(string value)
    {
        return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }
}
