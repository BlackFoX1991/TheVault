using System.Windows.Automation;

namespace TheVault.Wpf;

internal static partial class VaultDialogs
{
    private static string KeyFiles => T("KeyContainerFilter");
    private static string PublicKeys => T("PublicKeyFilter");

    internal static VaultSessionContext? Connect(Window owner, IVaultToolkit toolkit, bool create, RecentVaultEntry? recent = null)
    {
        string title = create ? T("NewVault") : T("OpenVault");
        var dialog = new ExplorerDialog(title, create ? "FolderAdd" : "Unlock", create ? T("Create") : T("Open"),
            width: create ? 640 : 560);
        var path = dialog.PathField(T("VaultFolder"), recent?.VaultPath ?? "", value => ExplorerDialog.PickFolder(dialog, T("SelectVaultFolder"), value));
        var name = create ? dialog.TextField(T("VaultNameOptional")) : null;
        var password = dialog.Password(T("VaultPassword"));
        var key = dialog.PathField(T("KeyFileOptional"), recent?.KeyPath ?? "",
            value => ExplorerDialog.PickFile(dialog, T("SelectKeyContainer"), KeyFiles, value));
        var keyPassword = dialog.Password(T("KeyPasswordOptional"));
        ComboBox? profile = null;
        ComboBox? strength = null;
        CheckBox? compression = null;
        CheckBox? overwrite = null;
        if (create)
        {
            var securityChoices = new Grid();
            securityChoices.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(55, GridUnitType.Star) });
            securityChoices.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(45, GridUnitType.Star) });
            var profileColumn = new StackPanel { Margin = new Thickness(0, 0, 10, 0) };
            var passwordColumn = new StackPanel();
            Grid.SetColumn(passwordColumn, 1);
            securityChoices.Children.Add(profileColumn);
            securityChoices.Children.Add(passwordColumn);
            dialog.Body.Children.Add(securityChoices);
            profile = dialog.Choice(T("CryptoProfile"), ["RSA", T("ProfilePostQuantum")], panel: profileColumn);
            strength = dialog.Choice(T("PasswordProtection"), [T("PasswordStandard"), T("PasswordHigh"), T("PasswordVeryHigh")], panel: passwordColumn);
            compression = ExplorerDialog.Check(dialog.Body, T("CompressBeforeEncryption"), UiStateStore.Instance.DefaultCompressContent);
            overwrite = ExplorerDialog.Check(dialog.Body, T("RecreateExistingVault"));
        }
        bool defaultExternal = UiStateStore.Instance.DefaultPreferExternalKey;
        var external = ExplorerDialog.Check(dialog.Body, T("UseExternalKey"), recent?.PreferExternalKey ?? defaultExternal);
        RecentVaultEntry? selected = recent;
        dialog.Action(dialog.Body, T("RecentVaultsAction"), () =>
        {
            if (ChooseRecent(dialog, path.Text) is { } entry)
            {
                path.Text = entry.VaultPath;
                if (!create)
                {
                    key.Text = entry.KeyPath ?? "";
                    external.IsChecked = entry.PreferExternalKey;
                    selected = entry;
                }
            }
            return Task.CompletedTask;
        });

        VaultSessionContext? session = null;
        dialog.AcceptAsync = async () =>
        {
            string vaultPath = Path.GetFullPath(Environment.ExpandEnvironmentVariables(
                ExplorerDialog.Require(path.Text.Trim(), T("SelectVaultFolderRequired"))));
            string vaultPassword = ExplorerDialog.Require(password.Value, T("VaultPasswordRequired"));
            string? privatePassword = EmptyPassword(keyPassword);
            string? label = ExplorerDialog.Optional(name?.Text ?? "");
            string? keyPath = ExplorerDialog.Optional(key.Text);
            bool useExternal = external.IsChecked == true;
            bool force = overwrite?.IsChecked == true && File.Exists(Path.Combine(vaultPath, "vault.json"));
            VaultCryptoProfile selectedProfile = profile?.SelectedIndex == 1 ? VaultCryptoProfile.PostQuantum : VaultCryptoProfile.Rsa;
            if (force &&
                !ExplorerDialog.Message(dialog, T("RecreateVault"), T("OverwriteVaultMessage", vaultPath),
                    T("OverwriteVault"), warning: true))
                return false;

            var (memory, rounds, lanes) = strength?.SelectedIndex switch
            {
                1 => ((int?)262144, (int?)4, (int?)1),
                2 => ((int?)1048576, (int?)5, (int?)2),
                _ => ((int?)null, (int?)null, (int?)null)
            };
            string? savedName = selected is not null && string.Equals(vaultPath,
                Path.GetFullPath(selected.VaultPath), StringComparison.OrdinalIgnoreCase) ? selected.Name : null;
            bool compress = compression?.IsChecked == true;
            await dialog.RunAsync(create ? T("CreatingVault") : T("OpeningVaultBusy"), async token =>
            {
                keyPath = await Task.Run(() => ResolveKey(vaultPath, keyPath, create ? label : savedName, useExternal, create), token);
                var connection = new VaultConnectionOptions(vaultPath, vaultPassword, keyPath, privatePassword);
                if (create)
                {
                    var request = new InitializeVaultRequest(vaultPath, vaultPassword, keyPath, privatePassword,
                        Force: force, Compress: compress, Name: label, ArgonMemoryKiB: memory, ArgonIterations: rounds, ArgonParallelism: lanes)
                    {
                        Profile = selectedProfile
                    };
                    await Task.Run(() => toolkit.InitializeVaultAsync(request, token), token);
                    session = await LoadSessionAsync(toolkit, connection, token);
                }
                else
                    session = await OpenWithRecoveryAsync(dialog, toolkit, connection, token);
            }, canCancel: !force);

            if (session is null)
                return false;

            UiStateStore.Instance.RememberRecentVault(session.Connection.VaultPath, session.Connection.KeyPath,
                label ?? session.Overview.Name, useExternal);
            return true;
        };
        return ExplorerDialog.Show(owner, dialog) ? session : null;
    }

    internal static RecentVaultEntry? ChooseRecent(Window owner, string? currentPath)
    {
        var dialog = new ExplorerDialog(T("RecentVaults"), "FolderOpen", T("Apply"),
            T("ChooseRecentOrBrowse"), 650);
        var entries = UiStateStore.Instance.GetRecentVaults();
        var list = new ListBox { Height = 173, ItemsSource = entries.Select(entry => new RecentDisplay(entry)).ToList(),
            DisplayMemberPath = nameof(RecentDisplay.Label) };
        AutomationProperties.SetName(list, T("RecentVaults"));
        dialog.Body.Children.Add(list);
        dialog.AcceptEnabled = false;
        list.SelectionChanged += (_, _) => dialog.AcceptEnabled = list.SelectedItem is RecentDisplay;
        list.SelectedItem = list.Items.OfType<RecentDisplay>().FirstOrDefault(item =>
            string.Equals(item.Entry.VaultPath, currentPath, StringComparison.OrdinalIgnoreCase));
        if (list.SelectedIndex < 0 && list.Items.Count != 0) list.SelectedIndex = 0;
        if (entries.Count == 0) dialog.Body.Children.Add(ExplorerDialog.Note(T("NoRecentVaults")));
        RecentVaultEntry? choice = null;
        dialog.AcceptAsync = () =>
        {
            choice = (list.SelectedItem as RecentDisplay)?.Entry;
            return Task.FromResult(choice is not null);
        };
        list.MouseDoubleClick += (_, _) =>
        {
            if (list.SelectedItem is RecentDisplay item)
            {
                choice = item.Entry;
                dialog.DialogResult = true;
            }
        };
        dialog.Action(dialog.Body, T("BrowseOtherFolder"), () =>
        {
            if (ExplorerDialog.PickFolder(dialog, T("SelectVaultFolder"), currentPath ?? "") is string path)
            {
                choice = UiStateStore.Instance.FindVault(path) ?? new RecentVaultEntry { VaultPath = path };
                dialog.DialogResult = true;
            }
            return Task.CompletedTask;
        });
        return ExplorerDialog.Show(owner, dialog) ? choice : null;
    }

    private sealed record RecentDisplay(RecentVaultEntry Entry)
    {
        public string Label => string.IsNullOrWhiteSpace(Entry.Name) ? Entry.VaultPath : $"{Entry.Name} · {Entry.VaultPath}";
        public string LastOpened => Entry.LastOpenedUtc.ToLocalTime().ToString("g", Culture);
    }

    internal static Task<VaultSessionContext> LoadSessionAsync(IVaultToolkit toolkit, VaultConnectionOptions connection, CancellationToken token) =>
        Task.Run(async () =>
        {
            IVaultClient client = toolkit.CreateClient(connection);
            try
            {
                VaultOverview overview = await client.GetOverviewAsync(token);
                VaultSessionInfo sessionInfo = await client.GetSessionInfoAsync(token);
                return new VaultSessionContext(toolkit, client, connection, overview, sessionInfo);
            }
            catch
            {
                client.Dispose();
                throw;
            }
        }, token);

    private static async Task<VaultSessionContext?> OpenWithRecoveryAsync(ExplorerDialog dialog, IVaultToolkit toolkit, VaultConnectionOptions connection, CancellationToken token)
    {
        try { return await LoadSessionAsync(toolkit, connection, token); }
        catch (Exception ex) when (IsManifestError(ex))
        {
            if (!ConfirmRepair(dialog, ex.Message)) return null;
            await Task.Run(() => toolkit.RepairVaultAsync(connection, token), token);
        }
        catch (Exception ex) when (ex.Message.Contains("Rollback", StringComparison.OrdinalIgnoreCase))
        {
            if (!ConfirmReset(dialog, ex.Message)) return null;
            await Task.Run(() => toolkit.ResetRollbackAnchorAsync(connection, token), token);
        }
        catch (Exception ex) when (IsDamageError(ex))
        {
            ShowDamage(dialog, ex.Message);
            return null;
        }
        return await LoadSessionAsync(toolkit, connection, token);
    }

    /// <summary>A manifest mismatch of a v0.8 (layout 1) vault, which a crash can cause and the repair
    /// resolves. Current vaults never report this: their mismatches are <see cref="IsDamageError"/>.</summary>
    internal static bool IsManifestError(Exception ex) => ex.Message.Contains("verify --repair", StringComparison.OrdinalIgnoreCase);

    /// <summary>A layout-2 state file that does not match the manifest: tampering or a damaged medium,
    /// never a crash, so no repair is offered.</summary>
    internal static bool IsDamageError(Exception ex) => ex.Message.Contains("its storage is damaged", StringComparison.OrdinalIgnoreCase);

    internal static void ShowDamage(Window owner, string details) =>
        ExplorerDialog.Message(owner, T("VaultDamaged"), T("VaultDamagedText") + Environment.NewLine + Environment.NewLine + details, error: true);

    internal static bool ConfirmRepair(Window owner, string? details = null) =>
        ExplorerDialog.Message(owner, T("RepairManifest"),
            T("RepairManifestWarning") +
            (details is null ? "" : Environment.NewLine + Environment.NewLine + details), T("RepairManifestConfirm"), warning: true);

    internal static bool ConfirmReset(Window owner, string? details = null) =>
        ExplorerDialog.Message(owner, T("ResetRollback"),
            T("ResetRollbackWarning") +
            (details is null ? "" : Environment.NewLine + Environment.NewLine + details), T("ResetAnchor"), warning: true);

    private static string? ResolveKey(string vaultPath, string? key, string? name, bool useExternal, bool create)
    {
        if (!useExternal) return key;
        if (create)
        {
            if (key is null && !WindowsNameValidator.TryValidateName(name, out _))
                throw new ArgumentException(T("ExternalKeyVaultNameRequired"));
            return key ?? ExternalKeyLocator.ResolveCreationKeyPath(name)
                ?? throw new InvalidOperationException(T("ExternalKeyUnavailable"));
        }
        // A key file the user names always wins: another user's key must not be replaced by the owner key
        // the search finds under VAULT_KEYS\<vault>. The search only fills an empty key field, or finds a
        // remembered external key again when its drive letter changed (looking for the same file name).
        if (key is not null && (File.Exists(key) || !ExternalKeyLocator.IsExternalKeyPath(key)))
            return key;
        name ??= Path.GetFileName(Path.TrimEndingDirectorySeparator(vaultPath));
        string? preferredFile = key is null ? null : Path.GetFileName(key);
        return (WindowsNameValidator.TryValidateName(name, out _) ? ExternalKeyLocator.Locate(name, preferredFile) : null)
            ?? (key is null ? ExternalKeyLocator.LocateSingleCandidate() : null)
            ?? key;
    }

    private static string? EmptyPassword(PasswordField field) => field.Value.Length == 0 ? null : field.Value;

    internal static VaultSessionContext? Unlock(Window owner, IVaultToolkit toolkit, MainWindow.LockedVault locked)
    {
        var dialog = new ExplorerDialog(T("UnlockVault"), "Unlock", T("Unlock"), T("VaultPasswordRequired"));
        dialog.Body.Children.Add(ExplorerDialog.Note(locked.Path));
        var password = dialog.Password(T("VaultPassword"));
        var keyPassword = dialog.Password(T("KeyPasswordOptional"));
        VaultSessionContext? result = null;
        dialog.AcceptAsync = async () =>
        {
            var connection = new VaultConnectionOptions(locked.Path, ExplorerDialog.Require(password.Value, T("VaultPasswordRequired")),
                locked.KeyPath, EmptyPassword(keyPassword), locked.AllowUnencryptedKey);
            await dialog.RunAsync(T("CheckingPassword"), async token =>
            {
                VaultSessionContext session = await LoadSessionAsync(toolkit, connection, token);
                if (session.Overview.VaultId != locked.Id || session.SessionInfo.ActorId != locked.ActorId)
                    throw new UnauthorizedAccessException(T("SessionIdentityMismatch"));
                result = session;
            });
            return true;
        };
        return ExplorerDialog.Show(owner, dialog, allowLocked: true) ? result : null;
    }
}
