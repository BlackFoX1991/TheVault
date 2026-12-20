using System.Globalization;
using System.Windows.Data;
using System.Windows.Media.Imaging;

namespace TheVault.Wpf;

internal static partial class VaultDialogs
{
    internal sealed record SettingsResult(VaultConnectionOptions? UpdatedConnection, bool NeedsReload, bool PolicyChanged);

    internal static SettingsResult VaultSettings(Window owner, VaultSessionContext session, VaultSessionPolicyStatus sessionPolicy,
        VaultRetentionStatus retention)
    {
        var dialog = new ExplorerDialog(T("VaultSettings"), "Settings", T("Apply"), width: 660);
        var tabs = ExplorerDialog.Tabs();
        var general = new StackPanel { Margin = new Thickness(12) };
        var access = new StackPanel { Margin = new Thickness(12) };
        var integrity = new StackPanel { Margin = new Thickness(12) };
        var security = new StackPanel { Margin = new Thickness(12) };
        var keeping = new StackPanel { Margin = new Thickness(12) };
        tabs.Items.Add(new TabItem { Header = T("General"), Content = general });
        tabs.Items.Add(new TabItem { Header = T("Passwords"), Content = access });
        tabs.Items.Add(new TabItem { Header = T("Integrity"), Content = integrity });
        tabs.Items.Add(new TabItem { Header = T("Security"), Content = security });
        tabs.Items.Add(new TabItem { Header = T("History"), Content = keeping });
        dialog.Body.Children.Add(tabs);

        var store = UiStateStore.Instance;
        RecentVaultEntry? recent = store.FindVault(session.Connection.VaultPath);
        string original = session.Overview.Name ?? recent?.Name ?? "";
        var name = dialog.TextField(T("VaultName"), original, panel: general);
        var external = ExplorerDialog.Check(general, T("FindExternalKeyOnOpen"), recent?.PreferExternalKey == true);
        var metadata = Table(T("VaultInformation"), 208, (T("Property"), nameof(ExplorerInfo.Label), 1), (T("Value"), nameof(ExplorerInfo.Value), 3));
        metadata.ItemsSource = new ExplorerInfo[]
        {
            new(T("Location"), session.Overview.VaultPath), new(T("VaultId"), session.Overview.VaultId),
            new(T("Format"), $"{session.Overview.Format} v{session.Overview.Version}"), new(T("Compression"), FormatCompression(session.Overview.ContentCompression)),
            new(T("Owner"), session.Overview.OwnerId), new(T("KeyFile"), session.SessionInfo.KeyPath),
            new(T("Created"), ExplorerEntry.FormatTimestamp(session.Overview.CreatedUtc)), new(T("NodesUsers"), $"{session.Overview.NodeCount} / {session.Overview.UserCount}"),
            new(T("JournalEntries"), session.Overview.JournalCount.ToString(Culture))
        };
        general.Children.Add(metadata);

        IVaultToolkit toolkit = session.Toolkit;
        VaultConnectionOptions connection = session.Connection;
        bool credentialsChanged = false;
        bool needsReload = false;
        bool policyChanged = false;
        var idleLimit = dialog.TextField(T("SessionIdleMinutes"), sessionPolicy.Policy.IdleMinutes.ToString(Culture),
            readOnly: !sessionPolicy.CanChange, panel: security);
        var maximumLimit = dialog.TextField(T("SessionMaximumMinutes"), sessionPolicy.Policy.MaximumMinutes.ToString(Culture),
            readOnly: !sessionPolicy.CanChange, panel: security);
        security.Children.Add(ExplorerDialog.Note(T(sessionPolicy.CanChange ? "SessionPolicyHint" : "SessionPolicyReadOnly")));
        if (sessionPolicy.CanChange)
        {
            dialog.Action(security, T("SessionPolicySave"), () =>
            {
                if (!int.TryParse(idleLimit.Text, NumberStyles.Integer, Culture, out int idle)
                    || !int.TryParse(maximumLimit.Text, NumberStyles.Integer, Culture, out int maximum))
                    throw new ArgumentException(T("SessionPolicyInvalid"));
                var policy = new VaultSessionPolicy(idle, maximum);
                if (!policy.IsValid)
                    throw new ArgumentException(T("SessionPolicyInvalid"));
                if (policy != sessionPolicy.Policy && ConfirmSessionPolicy(dialog, toolkit, connection, policy))
                {
                    policyChanged = true;
                    dialog.DialogResult = true;
                }
                return Task.CompletedTask;
            });
        }
        // Signed rights and contents: on for new vaults; the owner turns them on for older ones, once.
        bool signed = session.SessionInfo.PermissionsSigned;
        bool isOwner = string.Equals(session.SessionInfo.ActorId, session.Overview.OwnerId, StringComparison.OrdinalIgnoreCase);
        TextBlock signedState = ExplorerDialog.Note(T("SignedRightsState", T(signed ? "SignedRightsOn" : "SignedRightsOff")));
        security.Children.Add(signedState);
        security.Children.Add(ExplorerDialog.Note(T(signed ? "SignedRightsOnHint" : isOwner ? "SignedRightsOffOwnerHint" : "SignedRightsOffHint")));
        if (!signed && isOwner)
        {
            Button? turnOn = null;
            turnOn = dialog.Action(security, T("SignPermissionsAction"), async () =>
            {
                if (!ExplorerDialog.Message(dialog, T("SignPermissionsAction"), T("SignPermissionsConfirm"), T("SignPermissionsAction"), warning: true))
                    return;
                VaultSignatureResult? result = null;
                await dialog.RunAsync(T("SigningPermissions"), async token =>
                    result = await Task.Run(() => session.Client.SignPermissionsAsync(new VaultExecutionOptions { CancellationToken = token }), token),
                    canCancel: false);
                if (result is null) return;
                needsReload = true;
                signedState.Text = T("SignedRightsState", T("SignedRightsOn"));
                if (turnOn is not null) turnOn.IsEnabled = false;
                ExplorerDialog.Message(dialog, T("SignPermissionsAction"), T("SignPermissionsDone", result.Grants, result.Contents, result.Versions)
                    + (result.Mismatches > 0 ? Environment.NewLine + T("ConfirmContentMismatch", result.Mismatches) : ""),
                    warning: result.Mismatches > 0);
            });
        }

        // Versions and trash: how much is kept. Owner only; signed by the owner, so every client honors it.
        var maxVersions = dialog.TextField(T("RetentionVersions"), retention.Policy.MaxVersions.ToString(Culture), readOnly: !retention.CanChange, panel: keeping);
        var interval = dialog.TextField(T("RetentionInterval"), retention.Policy.VersionIntervalMinutes.ToString(Culture), readOnly: !retention.CanChange, panel: keeping);
        var trashDays = dialog.TextField(T("RetentionTrashDays"), retention.Policy.TrashDays.ToString(Culture), readOnly: !retention.CanChange, panel: keeping);
        keeping.Children.Add(ExplorerDialog.Note(T(retention.CanChange ? "RetentionHint" : "RetentionReadOnly")));
        if (retention.CanChange)
        {
            dialog.Action(keeping, T("RetentionSave"), async () =>
            {
                if (!int.TryParse(maxVersions.Text, NumberStyles.Integer, Culture, out int versions)
                    || !int.TryParse(interval.Text, NumberStyles.Integer, Culture, out int minutes)
                    || !int.TryParse(trashDays.Text, NumberStyles.Integer, Culture, out int days))
                    throw new ArgumentException(T("RetentionInvalid"));
                var policy = new VaultRetentionPolicy(versions, minutes, days);
                if (!policy.IsValid)
                    throw new ArgumentException(T("RetentionInvalid"));
                if (policy == retention.Policy)
                    return;
                if (policy.MaxVersions < retention.Policy.MaxVersions &&
                    !ExplorerDialog.Message(dialog, T("RetentionSave"), T("RetentionShrinkConfirm", policy.MaxVersions), T("Apply"), warning: true))
                    return;
                await dialog.RunAsync(T("RetentionSaving"), token => Task.Run(() => session.Client.SetRetentionAsync(policy, token), token), canCancel: false);
                retention = retention with { Policy = policy };
                needsReload = true;
                ExplorerDialog.Message(dialog, T("RetentionSave"), T("RetentionSaved"));
            });
        }

        dialog.Action(access, T("ChangeVaultPasswordAction"), () => ChangePasswordAsync(vault: true));
        access.Children.Add(ExplorerDialog.Note(T("ChangeVaultPasswordHint")));
        dialog.Action(access, T("ChangeKeyPasswordAction"), () => ChangePasswordAsync(vault: false));
        access.Children.Add(ExplorerDialog.Note(T("ChangeKeyPasswordHint")));

        async Task ChangePasswordAsync(bool vault)
        {
            if (PromptPasswords(dialog, vault) is not { } passwords)
                return;
            await dialog.RunAsync(vault ? T("ChangingVaultPassword") : T("ChangingKeyPassword"), async token =>
            {
                if (vault)
                {
                    VaultConnectionOptions old = connection with { VaultPassword = passwords.Current };
                    await Task.Run(() => toolkit.ChangeVaultPasswordAsync(old, passwords.New, token), token);
                    // A key unlocked by the old vault password still needs that password after vault rotation.
                    connection = old with { VaultPassword = passwords.New, KeyPassword = old.KeyPassword ?? passwords.Current };
                }
                else
                {
                    await Task.Run(() => toolkit.ChangeKeyPasswordAsync(session.SessionInfo.KeyPath, passwords.Current, passwords.New, token), token);
                    connection = connection with { KeyPassword = passwords.New };
                }
                credentialsChanged = true;
            }, canCancel: false);
            ExplorerDialog.Message(dialog, vault ? T("VaultPasswordChanged") : T("KeyPasswordChanged"), T("NewPasswordApplied"));
        }

        dialog.Action(integrity, T("VerifyIntegrityAction"), async () =>
        {
            VaultVerificationReport? report = null;
            try
            {
                await dialog.RunAsync(T("CheckingVaultIntegrity"), async token =>
                    report = await Task.Run(async () =>
                    {
                        using IVaultClient client = toolkit.CreateClient(connection);
                        return await client.VerifyReportAsync(token, store.FileWorkerCount);
                    }, token));
            }
            catch (Exception ex) when (IsManifestError(ex))
            {
                if (ConfirmRepair(dialog, ex.Message)) await RepairAsync();
                return;
            }
            catch (Exception ex) when (IsDamageError(ex))
            {
                ShowDamage(dialog, ex.Message);
                return;
            }
            if (report is null) return;
            AcknowledgeWarnings(owner, report);
            ExplorerDialog.Message(dialog, T("IntegrityCheck"), FormatReport(report));
        });
        dialog.Action(integrity, T("RepairManifestAction"), async () =>
        {
            if (ConfirmRepair(dialog)) await RepairAsync();
        });
        dialog.Action(integrity, T("ResetRollbackAction"), async () =>
        {
            if (!ConfirmReset(dialog)) return;
            await dialog.RunAsync(T("SavingRollbackAnchor"), token =>
                Task.Run(() => toolkit.ResetRollbackAnchorAsync(connection, token), token), canCancel: false);
            needsReload = true;
            ExplorerDialog.Message(dialog, T("RollbackAnchorSaved"), T("ReportReset"));
        });
        async Task RepairAsync()
        {
            VaultVerificationReport? report = null;
            await dialog.RunAsync(T("RebuildingManifest"), async token =>
                report = await Task.Run(() => toolkit.RepairVaultReportAsync(connection, token), token), canCancel: false);
            needsReload = true;
            if (report is null) return;
            AcknowledgeWarnings(owner, report);
            ExplorerDialog.Message(dialog, T("ManifestRepaired"), FormatReport(report));
        }

        dialog.AcceptAsync = async () =>
        {
            string? label = ExplorerDialog.Optional(name.Text);
            if (!string.Equals(label ?? "", original, StringComparison.Ordinal))
            {
                await dialog.RunAsync(T("SavingVaultName"),
                    token => Task.Run(() => toolkit.SetVaultNameAsync(connection, label, token), token));
                needsReload = true;
            }
            store.RememberRecentVault(connection.VaultPath, connection.KeyPath, label, external.IsChecked == true);
            return true;
        };
        ExplorerDialog.Show(owner, dialog);
        return new SettingsResult(credentialsChanged ? connection : null, needsReload || credentialsChanged, policyChanged);
    }

    private static bool ConfirmSessionPolicy(Window owner, IVaultToolkit toolkit, VaultConnectionOptions connection, VaultSessionPolicy policy)
    {
        var dialog = new ExplorerDialog(T("SessionPolicySave"), "Lock", T("Apply"));
        var password = dialog.Password(T("VaultPassword"));
        var keyPassword = connection.KeyPassword is not null ? dialog.Password(T("KeyPassword")) : null;
        dialog.AcceptAsync = async () =>
        {
            var fresh = connection with
            {
                VaultPassword = ExplorerDialog.Require(password.Value, T("VaultPasswordRequired")),
                KeyPassword = keyPassword?.Value
            };
            await dialog.RunAsync(T("SessionPolicySave"), token => Task.Run(() => toolkit.SetSessionPolicyAsync(fresh, policy, token), token));
            return true;
        };
        return ExplorerDialog.Show(owner, dialog);
    }

    private sealed record PasswordChange(string Current, string New);

    private static PasswordChange? PromptPasswords(Window owner, bool vault)
    {
        var dialog = new ExplorerDialog(vault ? T("ChangeVaultPassword") : T("ChangeKeyPassword"), "Lock", T("ChangePassword"));
        var current = dialog.Password(T("CurrentPassword"));
        var next = dialog.Password(T("NewPassword"));
        var confirmation = dialog.Password(T("ConfirmNewPassword"));
        PasswordChange? result = null;
        dialog.AcceptAsync = () =>
        {
            string password = ExplorerDialog.Require(next.Value, T("NewPasswordRequired"));
            if (!string.Equals(password, confirmation.Value, StringComparison.Ordinal))
                throw new ArgumentException(T("PasswordsDoNotMatch"));
            result = new PasswordChange(ExplorerDialog.Require(current.Value, T("CurrentPasswordRequired")), password);
            return Task.FromResult(true);
        };
        return ExplorerDialog.Show(owner, dialog) ? result : null;
    }

    internal static bool AppSettings(Window owner)
    {
        var dialog = new ExplorerDialog(T("AppSettings"), "Settings", T("Apply"), width: 640);
        var tabs = ExplorerDialog.Tabs();
        var general = new StackPanel { Margin = new Thickness(12) };
        var icons = new StackPanel { Margin = new Thickness(12) };
        var recent = new StackPanel { Margin = new Thickness(12) };
        tabs.Items.Add(new TabItem { Header = T("General"), Content = general });
        tabs.Items.Add(new TabItem { Header = T("Icons"), Content = icons });
        tabs.Items.Add(new TabItem { Header = T("History"), Content = recent });
        dialog.Body.Children.Add(tabs);
        var store = UiStateStore.Instance;
        var languages = UiLanguage.Options.ToArray();
        int selectedLanguage = Array.FindIndex(languages, choice => choice.Tag == Culture.Name);
        var language = dialog.Choice(T("Language"), languages.Select(choice => choice.Label), selectedLanguage, general);
        ThemeMode[] themes = [ThemeMode.System, ThemeMode.Light, ThemeMode.Dark];
        var theme = dialog.Choice(T("Theme"), [T("ThemeSystem"), T("ThemeLight"), T("ThemeDark")],
            Array.IndexOf(themes, ThemeManager.Parse(store.Theme)), general);
        var verify = ExplorerDialog.Check(general, T("VerifyOnOpen"), store.VerifyOnOpen);
        var layout = ExplorerDialog.Check(general, T("RememberLayout"), store.RememberWindowLayout);
        var compress = ExplorerDialog.Check(general, T("DefaultCompression"), store.DefaultCompressContent);
        var external = ExplorerDialog.Check(general, T("PreferExternalKeys"), store.DefaultPreferExternalKey);
        var workerChoices = new[] { T("FileWorkersAutomatic") }.Concat(
            Enumerable.Range(1, VaultExecutionOptions.MaximumFileWorkers).Select(workers => workers.ToString(Culture)));
        var fileWorkers = dialog.Choice(T("FileWorkers"), workerChoices, store.FileWorkerCount ?? 0, general);
        fileWorkers.ToolTip = T("FileWorkersHint");
        general.Children.Add(ExplorerDialog.Note(T("FileWorkersHint")));

        var removed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var recentList = Table(T("HistoryVaults"), 230, (T("Vault"), nameof(RecentDisplay.Label), 3),
            (T("LastOpened"), nameof(RecentDisplay.LastOpened), 1));
        recent.Children.Add(recentList);
        void RefreshRecent() => recentList.ItemsSource = store.GetRecentVaults().Where(item => !removed.Contains(item.VaultPath))
            .Select(item => new RecentDisplay(item)).ToList();
        RefreshRecent();
        var recentActions = new WrapPanel();
        recent.Children.Add(recentActions);
        dialog.Action(recentActions, T("RemoveSelectedRecent"), () =>
        {
            if (recentList.SelectedItem is RecentDisplay item) removed.Add(item.Entry.VaultPath);
            RefreshRecent();
            return Task.CompletedTask;
        });
        dialog.Action(recentActions, T("ClearHistoryAction"), () =>
        {
            if (ExplorerDialog.Message(dialog, T("ClearHistory"), T("ClearHistoryConfirm"), T("ClearHistory"), warning: true))
            {
                removed.UnionWith(store.GetRecentVaults().Select(entry => entry.VaultPath));
                RefreshRecent();
            }
            return Task.CompletedTask;
        });

        var customIcons = new Dictionary<string, string>(store.GetFileTypeIcons(), StringComparer.OrdinalIgnoreCase);
        string? folder = store.FolderIcon;
        string? generic = store.GenericFileIcon;
        AddIconRow(T("FolderIcon"), "FolderIcon", () => folder, value => folder = value);
        AddIconRow(T("GenericFileIcon"), "FileIcon", () => generic, value => generic = value);
        var types = Table(T("FileTypeIcons"), 150, (T("FileExtension"), nameof(IconEntry.Extension), 1));
        var thumbnail = new FrameworkElementFactory(typeof(Image));
        thumbnail.SetValue(FrameworkElement.WidthProperty, 21d);
        thumbnail.SetValue(FrameworkElement.HeightProperty, 21d);
        thumbnail.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Left);
        thumbnail.SetBinding(Image.SourceProperty, new Binding(nameof(IconEntry.Image)));
        types.Columns[0].MinWidth = 115;
        types.Columns.Insert(0, new DataGridTemplateColumn
        {
            Header = T("Icon"), Width = 75, MinWidth = 75, CellTemplate = new DataTemplate { VisualTree = thumbnail }
        });
        icons.Children.Add(types);
        var typeActions = new WrapPanel();
        icons.Children.Add(typeActions);
        void RefreshTypes(string? selected = null)
        {
            var items = customIcons.OrderBy(pair => pair.Key, StringComparer.OrdinalIgnoreCase)
                .Select(pair => new IconEntry(pair.Key, DecodeIcon(pair.Value))).ToList();
            types.ItemsSource = items;
            types.SelectedItem = items.FirstOrDefault(item => item.Extension == selected);
        }
        RefreshTypes();
        dialog.Action(typeActions, T("AddAction"), () =>
        {
            var input = new ExplorerDialog(T("FileTypeIcon"), "File", T("Continue"));
            var extensionBox = input.TextField(T("FileExtension"), ".txt");
            string? extension = null;
            input.AcceptAsync = () =>
            {
                extension = UiStateStore.NormalizeExtension(extensionBox.Text);
                if (extension.Length == 1 || extension[1..].Any(character => !char.IsLetterOrDigit(character) && character != '-'))
                    throw new ArgumentException(T("FileExtensionInvalid"));
                return Task.FromResult(true);
            };
            if (ExplorerDialog.Show(dialog, input) && extension is not null &&
                (!customIcons.ContainsKey(extension) || ExplorerDialog.Message(dialog, T("ReplaceIcon"), T("ReplaceIconConfirm", extension),
                    T("Replace"), warning: true)) && ReadIcon() is { } icon)
            {
                customIcons[extension] = icon;
                RefreshTypes(extension);
            }
            return Task.CompletedTask;
        });
        var changeType = dialog.Action(typeActions, T("ChangeAction"), () =>
        {
            if (types.SelectedItem is IconEntry item && ReadIcon() is { } icon)
            {
                customIcons[item.Extension] = icon;
                RefreshTypes(item.Extension);
            }
            return Task.CompletedTask;
        });
        var removeType = dialog.Action(typeActions, T("Remove"), () =>
        {
            if (types.SelectedItem is IconEntry item) customIcons.Remove(item.Extension);
            RefreshTypes();
            return Task.CompletedTask;
        });
        types.SelectionChanged += (_, _) => changeType.IsEnabled = removeType.IsEnabled = types.SelectedItem is IconEntry;
        changeType.IsEnabled = removeType.IsEnabled = false;

        void AddIconRow(string label, string fallback, Func<string?> get, Action<string?> set)
        {
            var row = new WrapPanel { Margin = new Thickness(0, 0, 0, 7) };
            var image = new Image { Width = 22, Height = 22, Margin = new Thickness(0, 0, 8, 0) };
            row.Children.Add(image);
            row.Children.Add(new TextBlock { Text = label, Width = 174, VerticalAlignment = VerticalAlignment.Center });
            void Refresh()
            {
                if (get() is { } raw && DecodeIcon(raw) is { } source) image.Source = source;
                else image.SetResourceReference(Image.SourceProperty, fallback);
            }
            dialog.Action(row, T("ChangeAction"), () =>
            {
                if (ReadIcon() is { } icon) { set(icon); Refresh(); }
                return Task.CompletedTask;
            });
            dialog.Action(row, T("Default"), () =>
            {
                set(null); Refresh();
                return Task.CompletedTask;
            });
            Refresh();
            icons.Children.Add(row);
        }
        string? ReadIcon()
        {
            string? filename = ExplorerDialog.PickFile(dialog, T("SelectIcon"), T("ImageFilter"), "");
            if (filename is null) return null;
            return FileIconCatalog.EncodeFile(filename);
        }

        dialog.AcceptAsync = () =>
        {
            try { store.SaveWpfLanguage(languages[language.SelectedIndex].Tag); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                throw new InvalidOperationException(T("LanguageSaveFailed"), ex);
            }
            store.Theme = themes[Math.Max(0, theme.SelectedIndex)].ToString();
            ThemeManager.SetMode(themes[Math.Max(0, theme.SelectedIndex)]);
            store.VerifyOnOpen = verify.IsChecked == true;
            store.RememberWindowLayout = layout.IsChecked == true;
            store.DefaultCompressContent = compress.IsChecked == true;
            store.DefaultPreferExternalKey = external.IsChecked == true;
            store.FileWorkerCount = fileWorkers.SelectedIndex > 0 ? fileWorkers.SelectedIndex : null;
            store.SaveIconSettings(folder, generic, customIcons);
            foreach (string path in removed) store.RemoveRecentVault(path);
            return Task.FromResult(true);
        };
        return ExplorerDialog.Show(owner, dialog);
    }

    private sealed record IconEntry(string Extension, ImageSource? Image);

    internal static ImageSource? DecodeIcon(string content)
    {
        try
        {
            using var stream = new MemoryStream(Convert.FromBase64String(content));
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.StreamSource = stream;
            image.EndInit();
            image.Freeze();
            return image;
        }
        catch (Exception ex) when (ex is FormatException or IOException or NotSupportedException or InvalidOperationException)
        {
            return null;
        }
    }

    private static string FormatCompression(string value) => value switch
    {
        "Disabled" or "None" => T("CompressionOff"),
        "LZMA2 (adaptive)" => T("CompressionAdaptive"),
        _ => value
    };

    internal static string FormatReport(VaultVerificationReport report)
    {
        List<string> lines = new();
        switch (report.Outcome)
        {
            case VaultVerificationOutcome.Verified:
                if (report.StateManifestChecked)
                    lines.Add(T("ReportState", report.NodeCount, report.Generation));
                lines.Add(T("ReportJournal", report.JournalEntries));
                lines.Add(T("ReportContent", report.FilesAuthenticated));
                if (report.FilesPresenceOnly > 0)
                    lines.Add(T("ReportPartial", report.FilesPresenceOnly));
                if (report.PermissionsSigned)
                    lines.Add(report.RejectedGrants + report.RejectedContent + report.RejectedVersions == 0
                        ? T("ReportSignaturesOk")
                        : T("ReportSignaturesRejected", report.RejectedGrants, report.RejectedContent, report.RejectedVersions));
                break;
            case VaultVerificationOutcome.ManifestRebuilt:
                lines.Add(T("ReportRepairWarning"));
                lines.Add(T("ReportRepaired", report.SegmentCount, report.Generation));
                break;
            case VaultVerificationOutcome.Cleaned:
                lines.Add(T("ReportCleaned", report.Generation));
                lines.Add(T("ReportRemoved", report.RemovedStateFiles, report.RemovedObjects));
                break;
        }
        foreach (string warning in report.Warnings)
            lines.Add(T("ReportWarningLine", warning));
        return string.Join(Environment.NewLine, lines);
    }

    /// <summary>The report already shows its warnings; keep the main window from showing them again.</summary>
    internal static void AcknowledgeWarnings(Window owner, VaultVerificationReport report)
    {
        if (owner is MainWindow main)
            main.AcknowledgeWarnings(report.Warnings);
    }
}
