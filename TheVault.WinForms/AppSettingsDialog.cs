namespace TheVault.WinForms;

/// <summary>
/// Application-wide settings (stored in <see cref="UiStateStore"/>): startup-wizard toggle, window
/// layout memory, verify-on-open, auto-lock timeout, defaults for new vaults, and management of the
/// recent-vaults list. Pure UI here; persistence is delegated to the store.
/// </summary>
public partial class AppSettingsDialog : Form
{
    private const string ImageFileFilter = "Images|*.png;*.ico;*.bmp;*.jpg;*.jpeg;*.gif|All files|*.*";

    // Working copy of the icon configuration; committed to the store only when the user saves.
    private readonly Dictionary<string, string> _workingFileTypeIcons = new(StringComparer.OrdinalIgnoreCase);
    private string? _workingFolderIcon;
    private string? _workingGenericFileIcon;

    private ListView iconListView = null!;
    private ImageList iconPreviewImageList = null!;
    private PictureBox folderPreviewPictureBox = null!;
    private PictureBox genericPreviewPictureBox = null!;
    private Button changeIconButton = null!;
    private Button removeIconButton = null!;
    private readonly ComboBox _fileWorkers = new() { DropDownStyle = ComboBoxStyle.DropDownList, Anchor = AnchorStyles.Left };

    public AppSettingsDialog()
    {
        InitializeComponent();

        UiStateStore store = UiStateStore.Instance;
        rememberLayoutCheckBox.Checked = store.RememberWindowLayout;
        verifyOnOpenCheckBox.Checked = store.VerifyOnOpen;
        autoLockNumericUpDown.Value = Math.Clamp(store.AutoLockMinutes, (int)autoLockNumericUpDown.Minimum, (int)autoLockNumericUpDown.Maximum);
        defaultCompressCheckBox.Checked = store.DefaultCompressContent;
        defaultPreferExternalKeyCheckBox.Checked = store.DefaultPreferExternalKey;

        _fileWorkers.AccessibleName = "Parallel file workers";
        _fileWorkers.Items.Add("Automatic");
        for (int workers = 1; workers <= VaultExecutionOptions.MaximumFileWorkers; workers++)
            _fileWorkers.Items.Add(workers);
        _fileWorkers.SelectedIndex = store.FileWorkerCount ?? 0;
        int performanceRow = generalTableLayoutPanel.RowCount++;
        generalTableLayoutPanel.RowStyles.Add(new RowStyle());
        generalTableLayoutPanel.Controls.Add(new Label { Text = "Parallel file workers:", AutoSize = true, Anchor = AnchorStyles.Left }, 0, performanceRow);
        generalTableLayoutPanel.Controls.Add(_fileWorkers, 1, performanceRow);

        foreach (KeyValuePair<string, string> pair in store.GetFileTypeIcons())
        {
            _workingFileTypeIcons[pair.Key] = pair.Value;
        }

        _workingFolderIcon = store.FolderIcon;
        _workingGenericFileIcon = store.GenericFileIcon;

        BuildIconSettingsUi();
        PopulateRecentVaults();
    }

    /// <summary>Builds the "File type icons" group (per-extension list plus folder/generic defaults) and
    /// inserts it as a new row in the root layout, between the General and Recent groups.</summary>
    private void BuildIconSettingsUi()
    {
        iconPreviewImageList = new ImageList { ImageSize = new Size(32, 32), ColorDepth = ColorDepth.Depth32Bit };

        GroupBox iconsGroupBox = new GroupBox
        {
            Text = "File type icons",
            Dock = DockStyle.Fill,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Padding = new Padding(12),
            Margin = new Padding(0, 0, 0, 12),
            TabStop = false,
        };

        TableLayoutPanel layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            ColumnCount = 1,
            RowCount = 3,
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 150F));
        layout.RowStyles.Add(new RowStyle());
        layout.RowStyles.Add(new RowStyle());

        iconListView = new ListView
        {
            Dock = DockStyle.Fill,
            View = View.Details,
            FullRowSelect = true,
            HideSelection = false,
            MultiSelect = false,
            UseCompatibleStateImageBehavior = false,
            SmallImageList = iconPreviewImageList,
            Margin = new Padding(0, 0, 0, 8),
        };
        iconListView.Columns.Add("Extension", 200);
        iconListView.SelectedIndexChanged += (_, _) => UpdateIconButtonStates();
        layout.Controls.Add(iconListView, 0, 0);

        FlowLayoutPanel buttonRow = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, Margin = new Padding(0, 0, 0, 8) };
        Button addIconButton = new Button { Text = "Add…", AutoSize = true, Margin = new Padding(0, 0, 8, 0) };
        addIconButton.Click += AddIconButton_Click;
        changeIconButton = new Button { Text = "Change…", AutoSize = true, Margin = new Padding(0, 0, 8, 0) };
        changeIconButton.Click += ChangeIconButton_Click;
        removeIconButton = new Button { Text = "Remove", AutoSize = true, Margin = new Padding(0) };
        removeIconButton.Click += RemoveIconButton_Click;
        buttonRow.Controls.Add(addIconButton);
        buttonRow.Controls.Add(changeIconButton);
        buttonRow.Controls.Add(removeIconButton);
        layout.Controls.Add(buttonRow, 0, 1);

        TableLayoutPanel defaultsRow = new TableLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, ColumnCount = 5, RowCount = 2 };
        for (int i = 0; i < 5; i++)
        {
            defaultsRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        }

        folderPreviewPictureBox = CreatePreviewPictureBox();
        genericPreviewPictureBox = CreatePreviewPictureBox();
        AddDefaultIconRow(defaultsRow, 0, "Folder icon:", folderPreviewPictureBox, FolderChangeButton_Click, FolderResetButton_Click);
        AddDefaultIconRow(defaultsRow, 1, "Generic file icon:", genericPreviewPictureBox, GenericChangeButton_Click, GenericResetButton_Click);
        layout.Controls.Add(defaultsRow, 0, 2);

        iconsGroupBox.Controls.Add(layout);

        rootTableLayoutPanel.SuspendLayout();
        rootTableLayoutPanel.RowCount += 1;
        rootTableLayoutPanel.RowStyles.Insert(2, new RowStyle(SizeType.AutoSize));
        rootTableLayoutPanel.SetRow(recentGroupBox, 3);
        rootTableLayoutPanel.SetRow(buttonFlowLayoutPanel, 4);
        rootTableLayoutPanel.Controls.Add(iconsGroupBox, 0, 2);
        rootTableLayoutPanel.ResumeLayout(true);

        RefreshIconList();
        RefreshFolderPreview();
        RefreshGenericPreview();
        UpdateIconButtonStates();
    }

    private static PictureBox CreatePreviewPictureBox()
    {
        return new PictureBox
        {
            Size = new Size(32, 32),
            SizeMode = PictureBoxSizeMode.Zoom,
            BorderStyle = BorderStyle.FixedSingle,
            Margin = new Padding(8, 2, 8, 2),
        };
    }

    private static void AddDefaultIconRow(TableLayoutPanel host, int row, string caption, PictureBox preview, EventHandler onChange, EventHandler onReset)
    {
        Label label = new Label { Text = caption, AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(0, 8, 4, 0) };
        Button changeButton = new Button { Text = "Change…", AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(0, 4, 8, 4) };
        changeButton.Click += onChange;
        Button resetButton = new Button { Text = "Reset", AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(0, 4, 0, 4) };
        resetButton.Click += onReset;

        host.Controls.Add(label, 0, row);
        host.Controls.Add(preview, 1, row);
        host.Controls.Add(changeButton, 2, row);
        host.Controls.Add(resetButton, 3, row);
    }

    private void RefreshIconList()
    {
        iconListView.BeginUpdate();
        iconListView.Items.Clear();
        iconPreviewImageList.Images.Clear();

        foreach (KeyValuePair<string, string> pair in _workingFileTypeIcons.OrderBy(p => p.Key, StringComparer.OrdinalIgnoreCase))
        {
            // Do not dispose the image: the ImageList realizes it lazily on handle creation (see
            // FileIconCatalog.BuildImageLists). The reference is released on the next Clear().
            Image? preview = FileIconCatalog.TryDecode(pair.Value);
            if (preview is not null)
            {
                iconPreviewImageList.Images.Add(pair.Key, preview);
            }

            ListViewItem item = new ListViewItem(pair.Key) { Tag = pair.Key };
            if (iconPreviewImageList.Images.ContainsKey(pair.Key))
            {
                item.ImageKey = pair.Key;
            }

            iconListView.Items.Add(item);
        }

        iconListView.EndUpdate();
        UpdateIconButtonStates();
    }

    private void UpdateIconButtonStates()
    {
        bool hasSelection = iconListView.SelectedItems.Count > 0;
        changeIconButton.Enabled = hasSelection;
        removeIconButton.Enabled = hasSelection;
    }

    private void RefreshFolderPreview()
    {
        SetPreviewImage(folderPreviewPictureBox, _workingFolderIcon);
    }

    private void RefreshGenericPreview()
    {
        SetPreviewImage(genericPreviewPictureBox, _workingGenericFileIcon);
    }

    private static void SetPreviewImage(PictureBox pictureBox, string? base64)
    {
        pictureBox.Image?.Dispose();
        pictureBox.Image = FileIconCatalog.TryDecode(base64);
    }

    /// <summary>Shows an open-file dialog and returns the chosen image as a Base64 PNG, or <c>null</c> if
    /// the user cancels or the file cannot be read.</summary>
    private string? PickIconBase64()
    {
        using OpenFileDialog dialog = new OpenFileDialog { Filter = ImageFileFilter, Title = "Select an icon image" };
        if (dialog.ShowDialog(this) != DialogResult.OK)
        {
            return null;
        }

        try
        {
            using Image image = FileIconCatalog.LoadFromFile(dialog.FileName);
            return FileIconCatalog.Encode(image);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"The image could not be loaded:\n{ex.Message}", "Invalid image", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return null;
        }
    }

    private void AddIconButton_Click(object? sender, EventArgs e)
    {
        string? input = TextPromptDialog.Prompt(this, "Add file type", "File extension (e.g. .pdf):");
        if (input is null)
        {
            return;
        }

        string extension = UiStateStore.NormalizeExtension(input);
        if (extension.Length <= 1)
        {
            MessageBox.Show(this, "Please enter a file extension.", "Add file type", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        if (_workingFileTypeIcons.ContainsKey(extension) &&
            MessageBox.Show(this, $"An icon for \"{extension}\" already exists. Replace it?", "Add file type", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
        {
            return;
        }

        string? base64 = PickIconBase64();
        if (base64 is null)
        {
            return;
        }

        _workingFileTypeIcons[extension] = base64;
        RefreshIconList();
        SelectIcon(extension);
    }

    private void ChangeIconButton_Click(object? sender, EventArgs e)
    {
        if (GetSelectedExtension() is not string extension)
        {
            return;
        }

        string? base64 = PickIconBase64();
        if (base64 is null)
        {
            return;
        }

        _workingFileTypeIcons[extension] = base64;
        RefreshIconList();
        SelectIcon(extension);
    }

    private void RemoveIconButton_Click(object? sender, EventArgs e)
    {
        if (GetSelectedExtension() is string extension)
        {
            _workingFileTypeIcons.Remove(extension);
            RefreshIconList();
        }
    }

    private void FolderChangeButton_Click(object? sender, EventArgs e)
    {
        if (PickIconBase64() is string base64)
        {
            _workingFolderIcon = base64;
            RefreshFolderPreview();
        }
    }

    private void FolderResetButton_Click(object? sender, EventArgs e)
    {
        _workingFolderIcon = null;
        RefreshFolderPreview();
    }

    private void GenericChangeButton_Click(object? sender, EventArgs e)
    {
        if (PickIconBase64() is string base64)
        {
            _workingGenericFileIcon = base64;
            RefreshGenericPreview();
        }
    }

    private void GenericResetButton_Click(object? sender, EventArgs e)
    {
        _workingGenericFileIcon = null;
        RefreshGenericPreview();
    }

    private string? GetSelectedExtension()
    {
        return iconListView.SelectedItems.Count == 0 ? null : iconListView.SelectedItems[0].Tag as string;
    }

    private void SelectIcon(string extension)
    {
        foreach (ListViewItem item in iconListView.Items)
        {
            if (item.Tag is string key && string.Equals(key, extension, StringComparison.OrdinalIgnoreCase))
            {
                item.Selected = true;
                item.EnsureVisible();
                break;
            }
        }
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
        store.FileWorkerCount = _fileWorkers.SelectedIndex > 0 ? _fileWorkers.SelectedIndex : null;
        store.DefaultCompressContent = defaultCompressCheckBox.Checked;
        store.DefaultPreferExternalKey = defaultPreferExternalKeyCheckBox.Checked;
        store.SaveIconSettings(_workingFolderIcon, _workingGenericFileIcon, _workingFileTypeIcons);

        DialogResult = DialogResult.OK;
        Close();
    }
}
