using System.Globalization;
using System.Text;
using TheVault.Vfs;

namespace TheVault.Wpf;

internal static partial class VaultDialogs
{
    /// <summary>One journal entry as a table row: local time, user and action in the UI language.</summary>
    private sealed record JournalRow(VaultJournalEntryView Entry, DateTimeOffset? Time)
    {
        public string When => Time?.ToLocalTime().ToString("g", Culture) ?? Entry.TimeUtc;
        public string User => Entry.ActorName ?? Entry.ActorId;
        public string Action => JournalActionName(Entry.Type);
        public string Path => Entry.Path;
        public string Details => JournalDetails(Entry.Details);
        public string Signature => Entry.SignatureValid ? "✓" : T("SignatureInvalid");
    }

    /// <summary>The action name in the UI language; unknown actions (from newer versions) stay as they are.</summary>
    internal static string JournalActionName(string type)
    {
        string key = "JournalAction_" + type.Replace('-', '_');
        string name = T(key);
        return name == key ? type : name;
    }

    /// <summary>The operation's details in the UI language: "a → b", sizes, rights, counts; unknown fields raw.</summary>
    internal static string JournalDetails(IReadOnlyDictionary<string, string> details)
    {
        bool fromTo = details.ContainsKey("from") && details.ContainsKey("to");
        var parts = new List<string>();
        if (fromTo)
            parts.Add($"{details["from"]} → {details["to"]}");
        foreach ((string key, string value) in details)
        {
            string? text = key switch
            {
                "from" or "to" when fromTo => null,
                "size" when long.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out long bytes) => ExplorerEntry.FormatBytes(bytes),
                "version" => T("JournalDetailVersion", ExplorerEntry.FormatTimestamp(value)),
                "user" => T("JournalDetailUser", value),
                "rights" => T("JournalDetailRights", string.Join(", ", value.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(RightName))),
                "items" => T("JournalDetailItems", value),
                "files" => T("JournalDetailFiles", value),
                "directories" => T("JournalDetailFolders", value),
                "source" => T("JournalDetailSource", value),
                "reason" when value == "expired" => T("JournalDetailExpired"),
                "reason" when value == "emptied" => T("JournalDetailEmptied"),
                "maxVersions" => T("JournalDetailMaxVersions", value),
                "versionIntervalMinutes" => T("JournalDetailInterval", value),
                "trashDays" => T("JournalDetailTrashDays", value),
                "idleMinutes" => T("JournalDetailIdle", value),
                "maximumMinutes" => T("JournalDetailMaximum", value),
                _ => $"{key} {value}"
            };
            if (text is not null)
                parts.Add(text);
        }
        return string.Join(", ", parts);
    }

    /// <summary>
    /// The signed journal of the vault: who did what and when, with filters and CSV export. Shows whether
    /// every entry's signature verifies and whether the chain linking them is intact.
    /// </summary>
    internal static void Journal(Window owner, VaultJournalView journal, string? path)
    {
        var dialog = new ExplorerDialog(T("Journal"), "Journal", T("Close"), T("JournalDescription"), width: 1080, cancel: null);
        List<JournalRow> rows = journal.Entries.Select(entry => new JournalRow(entry,
            DateTimeOffset.TryParse(entry.TimeUtc, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out DateTimeOffset time) ? time : null)).ToList();

        var filters = new Grid();
        foreach (double weight in new[] { 2.0, 1.0, 1.0, 1.0 })
            filters.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(weight, GridUnitType.Star) });
        StackPanel Column(int index)
        {
            var panel = new StackPanel { Margin = new Thickness(index == 0 ? 0 : 10, 0, 0, 0) };
            Grid.SetColumn(panel, index);
            filters.Children.Add(panel);
            return panel;
        }
        TextBox pathFilter = dialog.TextField(T("JournalPathFilter"), path ?? "", panel: Column(0));
        List<string> users = rows.Select(row => row.User).Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.CurrentCultureIgnoreCase).ToList();
        ComboBox user = dialog.Choice(T("User"), new[] { T("All") }.Concat(users), panel: Column(1));
        List<string> types = rows.Select(row => row.Entry.Type).Distinct(StringComparer.Ordinal).OrderBy(JournalActionName, StringComparer.CurrentCultureIgnoreCase).ToList();
        ComboBox action = dialog.Choice(T("JournalColumnAction"), new[] { T("All") }.Concat(types.Select(JournalActionName)), panel: Column(2));
        TimeSpan?[] periods = [null, TimeSpan.FromDays(1), TimeSpan.FromDays(7), TimeSpan.FromDays(30)];
        ComboBox period = dialog.Choice(T("JournalPeriod"), [T("All"), T("Last24Hours"), T("Last7Days"), T("Last30Days")], panel: Column(3));
        dialog.Body.Children.Add(filters);

        DataGrid table = Table(T("Journal"), 400, (T("JournalTime"), nameof(JournalRow.When), 1.1), (T("User"), nameof(JournalRow.User), 0.9),
            (T("JournalColumnAction"), nameof(JournalRow.Action), 1.3), (T("Path"), nameof(JournalRow.Path), 2), (T("Details"), nameof(JournalRow.Details), 1.8),
            (T("Signature"), nameof(JournalRow.Signature), 0.6));
        dialog.Body.Children.Add(table);
        TextBlock count = ExplorerDialog.Note("");
        dialog.Body.Children.Add(count);
        TextBlock chain = ExplorerDialog.Note(journal.ChainValid ? T("JournalChainIntact") : T("JournalChainDamaged", journal.ChainMessage));
        if (!journal.ChainValid || rows.Any(row => !row.Entry.SignatureValid))
        {
            chain.SetResourceReference(TextBlock.ForegroundProperty, "DangerBrush");
            if (journal.ChainValid)
                chain.Text = T("JournalBadSignatures");
        }
        dialog.Body.Children.Add(chain);

        List<JournalRow> shown = rows;
        void Apply()
        {
            string? folder = string.IsNullOrWhiteSpace(pathFilter.Text) ? null : VfsPath.Normalize(pathFilter.Text.Trim());
            string? userName = user.SelectedIndex > 0 ? users[user.SelectedIndex - 1] : null;
            string? type = action.SelectedIndex > 0 ? types[action.SelectedIndex - 1] : null;
            DateTimeOffset? since = period.SelectedIndex > 0 ? DateTimeOffset.Now - periods[period.SelectedIndex] : null;
            shown = rows.Where(row =>
                (folder is null || folder == "/" || row.Path == folder || row.Path.StartsWith(folder + "/", StringComparison.Ordinal)) &&
                (userName is null || string.Equals(row.User, userName, StringComparison.OrdinalIgnoreCase)) &&
                (type is null || row.Entry.Type == type) &&
                (since is null || row.Time is null || row.Time >= since)).ToList();
            table.ItemsSource = shown;
            count.Text = T("JournalCount", shown.Count, rows.Count);
        }
        pathFilter.TextChanged += (_, _) =>
        {
            try { Apply(); }
            catch (ArgumentException) { } // half-typed path
        };
        user.SelectionChanged += (_, _) => Apply();
        action.SelectionChanged += (_, _) => Apply();
        period.SelectionChanged += (_, _) => Apply();
        Apply();

        var actions = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) };
        dialog.Body.Children.Add(actions);
        dialog.Action(actions, T("ExportCsv"), () =>
        {
            if (ExplorerDialog.PickFile(dialog, T("ExportCsv"), T("CsvFilter"), $"journal-{DateTime.Now:yyyy-MM-dd}.csv", save: true) is not { } file)
                return Task.CompletedTask;
            if (File.Exists(file) && !ExplorerDialog.Message(dialog, T("ExportCsv"), T("CsvExistsConfirm", file), T("OverwriteFile"), warning: true))
                return Task.CompletedTask;
            var view = new VaultJournalView(shown.Select(row => row.Entry).ToList(), journal.ChainValid, journal.ChainMessage, journal.TotalEntries);
            // With a BOM, so Excel reads the umlauts.
            File.WriteAllText(file, view.ToCsv(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
            return Task.CompletedTask;
        });
        ExplorerDialog.Show(owner, dialog);
    }
}
