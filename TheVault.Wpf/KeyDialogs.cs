namespace TheVault.Wpf;

internal static partial class VaultDialogs
{
    internal static void GenerateKey(Window owner, IVaultToolkit toolkit, VaultCryptoProfile initialProfile)
    {
        var dialog = new ExplorerDialog(T("GenerateKey"), "Key", T("Generate"));
        var path = dialog.PathField(T("KeyContainer"), "", value => ExplorerDialog.PickFile(dialog, T("SaveKeyContainer"), KeyFiles,
            value.Length == 0 ? "benutzer.key.json" : value, save: true));
        var password = dialog.Password(T("KeyPassword"));
        var profile = dialog.Choice(T("CryptoProfile"), ["RSA", T("ProfilePostQuantum")], initialProfile == VaultCryptoProfile.PostQuantum ? 1 : 0);
        var rsa = new StackPanel();
        dialog.Body.Children.Add(rsa);
        var length = dialog.Choice(T("RsaKeyLength"), ["2048", "3072", "4096"], 1, rsa);
        void UpdateLength() => rsa.Visibility = profile.SelectedIndex == 0 ? Visibility.Visible : Visibility.Collapsed;
        profile.SelectionChanged += (_, _) => UpdateLength();
        UpdateLength();
        KeyGenerationResult? result = null;
        dialog.AcceptAsync = async () =>
        {
            string output = FullFilePath(path.Text, T("SelectOutputFile"));
            var request = new KeyGenerationRequest(output, ExplorerDialog.Require(password.Value, T("EnterKeyPassword")),
                int.Parse((string)length.SelectedItem, System.Globalization.CultureInfo.InvariantCulture))
            {
                Profile = profile.SelectedIndex == 1 ? VaultCryptoProfile.PostQuantum : VaultCryptoProfile.Rsa
            };
            if (!ConfirmFileOverwrite(dialog, output, TheVault.Security.CryptoService.GetPublicKeySidecarPath(output))) return false;
            await dialog.RunAsync(T("GeneratingKey"), async token =>
                result = await Task.Run(() => toolkit.GenerateKeyAsync(request, token), token), canCancel: false);
            return true;
        };
        if (ExplorerDialog.Show(owner, dialog) && result is not null)
            ExplorerDialog.Message(owner, T("KeyGenerated"), T("GeneratedKeyPaths", result.KeyPath, result.PublicKeyPath));
    }

    internal static void ProtectKey(Window owner, IVaultToolkit toolkit)
    {
        var dialog = new ExplorerDialog(T("ProtectPrivateKey"), "Lock", T("Protect"),
            T("ProtectPrivateKeyDescription"));
        var source = dialog.PathField(T("PrivateRsaKey"), "", value => ExplorerDialog.PickFile(dialog, T("SelectPrivateKey"),
            T("RsaPemFilter"), value));
        var target = dialog.PathField(T("KeyContainer"), "", value => ExplorerDialog.PickFile(dialog, T("SaveKeyContainer"), KeyFiles, value, save: true));
        var password = dialog.Password(T("KeyPassword"));
        ProtectedKeyResult? result = null;
        dialog.AcceptAsync = async () =>
        {
            string input = FullFilePath(source.Text, T("PrivateKeyRequired"));
            string output = FullFilePath(target.Text, T("SelectOutputFile"));
            string sidecar = TheVault.Security.CryptoService.GetPublicKeySidecarPath(output);
            if (string.Equals(input, output, StringComparison.OrdinalIgnoreCase) || string.Equals(input, sidecar, StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException(T("ProtectDestinationMustDiffer"));
            var request = new ProtectKeyRequest(input, output, ExplorerDialog.Require(password.Value, T("EnterKeyPassword")));
            if (!ConfirmFileOverwrite(dialog, output, sidecar)) return false;
            await dialog.RunAsync(T("ProtectingKey"), async token =>
                result = await Task.Run(() => toolkit.ProtectKeyAsync(request, token), token), canCancel: false);
            return true;
        };
        if (ExplorerDialog.Show(owner, dialog) && result is not null)
            ExplorerDialog.Message(owner, T("KeyContainerSaved"), result.KeyPath);
    }

    internal static void ExportPublicKey(Window owner, IVaultToolkit toolkit, string? initialKey)
    {
        var dialog = new ExplorerDialog(T("ExportPublicKey"), "Export", T("Export"));
        var key = dialog.PathField(T("KeyContainer"), initialKey ?? "", value => ExplorerDialog.PickFile(dialog, T("SelectKeyContainer"), KeyFiles, value));
        var output = dialog.PathField(T("OutputFileOptional"), "", value => ExplorerDialog.PickFile(dialog, T("SavePublicKey"), PublicKeys, value, save: true));
        var password = dialog.Password(T("KeyPassword"));
        PublicKeyExportResult? result = null;
        dialog.AcceptAsync = async () =>
        {
            string privatePath = FullFilePath(key.Text, T("KeyContainerRequired"));
            string target = ExplorerDialog.Optional(output.Text) is { } value
                ? FullFilePath(value, T("SelectOutputFile")) : TheVault.Security.CryptoService.GetPublicKeySidecarPath(privatePath);
            if (string.Equals(privatePath, target, StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException(T("PublicDestinationMustDiffer"));
            var request = new PublicKeyExportRequest(privatePath, ExplorerDialog.Require(password.Value, T("EnterExistingKeyPassword")), target);
            if (!ConfirmFileOverwrite(dialog, target)) return false;
            await dialog.RunAsync(T("ExportingPublicKey"), async token =>
                result = await Task.Run(() => toolkit.ExportPublicKeyAsync(request, token), token));
            return true;
        };
        if (ExplorerDialog.Show(owner, dialog) && result is not null)
            ExplorerDialog.Message(owner, T("PublicKeyExported"), result.OutputPath);
    }

    private static string FullFilePath(string path, string error) =>
        Path.GetFullPath(Environment.ExpandEnvironmentVariables(ExplorerDialog.Require(path.Trim(), error)));

    private static bool ConfirmFileOverwrite(Window owner, params string[] paths)
    {
        string[] existing = paths.Where(File.Exists).ToArray();
        return existing.Length == 0 || ExplorerDialog.Message(owner, T("OverwriteFiles"),
            T("OverwriteFileList") + Environment.NewLine + string.Join(Environment.NewLine, existing),
            T("YesOverwrite"), warning: true);
    }
}
