namespace TheVault.WinForms;

public partial class PathOperationDialog : Form
{
    private readonly string _sourcePath;
    private readonly string _sourceName;
    private readonly string _sourceParentPath;

    public PathOperationDialog(PathOperationMode mode, string sourcePath)
    {
        Mode = mode;
        _sourcePath = VaultPathUtility.Normalize(sourcePath);
        _sourceName = VaultPathUtility.GetName(_sourcePath);
        _sourceParentPath = VaultPathUtility.GetParent(_sourcePath);

        InitializeComponent();
        ConfigureMode();
    }

    public PathOperationMode Mode { get; }

    public string? TargetPath { get; private set; }

    private void ConfigureMode()
    {
        sourcePathTextBox.Text = _sourcePath;
        destinationPathTextBox.Text = BuildDefaultTargetPath();
        newNameTextBox.Text = _sourceName;
        previewPathTextBox.Text = VaultPathUtility.Combine(_sourceParentPath, _sourceName);

        switch (Mode)
        {
            case PathOperationMode.Copy:
                Text = "Copy To";
                descriptionLabel.Text = "Enter the destination path for the copied item.";
                actionButton.Text = "Copy";
                destinationGroupBox.Visible = true;
                renameGroupBox.Visible = false;
                AcceptButton = actionButton;
                break;

            case PathOperationMode.Move:
                Text = "Move To";
                descriptionLabel.Text = "Enter the destination path for the moved item.";
                actionButton.Text = "Move";
                destinationGroupBox.Visible = true;
                renameGroupBox.Visible = false;
                AcceptButton = actionButton;
                break;

            default:
                Text = "Rename";
                descriptionLabel.Text = "Enter the new name for the selected item.";
                actionButton.Text = "Rename";
                destinationGroupBox.Visible = false;
                renameGroupBox.Visible = true;
                AcceptButton = actionButton;
                UpdatePreview();
                break;
        }
    }

    private string BuildDefaultTargetPath()
    {
        if (Mode == PathOperationMode.Move)
        {
            return _sourcePath;
        }

        string extension = Path.GetExtension(_sourceName);
        string baseName = extension.Length == 0 ? _sourceName : _sourceName[..^extension.Length];
        string copyName = baseName.Length == 0
            ? $"{_sourceName}-Copy"
            : $"{baseName} - Copy{extension}";

        return VaultPathUtility.Combine(_sourceParentPath, copyName);
    }

    private void BrowseDestinationButton_Click(object? sender, EventArgs e)
    {
        string? path = TextPromptDialog.Prompt(this, "Destination Path", "Enter the target vault path:", destinationPathTextBox.Text);
        if (!string.IsNullOrWhiteSpace(path))
        {
            destinationPathTextBox.Text = path;
        }
    }

    private void NewNameTextBox_TextChanged(object? sender, EventArgs e)
    {
        UpdatePreview();
    }

    private void UpdatePreview()
    {
        previewPathTextBox.Text = VaultPathUtility.Combine(_sourceParentPath, newNameTextBox.Text.Trim());
    }

    private void ActionButton_Click(object? sender, EventArgs e)
    {
        string resolvedTargetPath = Mode == PathOperationMode.Rename
            ? VaultPathUtility.Combine(_sourceParentPath, newNameTextBox.Text.Trim())
            : VaultPathUtility.Normalize(destinationPathTextBox.Text);

        if (Mode == PathOperationMode.Rename && string.IsNullOrWhiteSpace(newNameTextBox.Text))
        {
            MessageBox.Show(this, "Enter the new item name.", "Missing Name", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            newNameTextBox.Focus();
            return;
        }

        if (Mode != PathOperationMode.Rename && string.IsNullOrWhiteSpace(destinationPathTextBox.Text))
        {
            MessageBox.Show(this, "Enter the destination vault path.", "Missing Destination", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            destinationPathTextBox.Focus();
            return;
        }

        if (!ValidateTargetName(resolvedTargetPath, out string nameError))
        {
            MessageBox.Show(this, nameError, "Invalid Name", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            (Mode == PathOperationMode.Rename ? newNameTextBox : destinationPathTextBox).Focus();
            return;
        }

        if (string.Equals(resolvedTargetPath, _sourcePath, StringComparison.Ordinal))
        {
            MessageBox.Show(this, "The target path must be different from the source path.", "No Change", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        TargetPath = resolvedTargetPath;
        DialogResult = DialogResult.OK;
        Close();
    }

    /// <summary>Validates that every segment of the resolved target path follows the Windows naming rules
    /// (so a rename never produces a name, and a copy/move never produces a folder, that cannot exist on
    /// a real filesystem).</summary>
    private static bool ValidateTargetName(string resolvedTargetPath, out string error)
    {
        return WindowsNameValidator.TryValidateRelativePath(resolvedTargetPath, out error);
    }
}
