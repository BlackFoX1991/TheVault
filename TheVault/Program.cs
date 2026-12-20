namespace TheVault;

internal static class Program
{
    private static void Main(string[] args)
    {
        try
        {
            CommandLine commandLine = CommandLine.Parse(args);

            if (commandLine.Command is "version" or "--version" or "-v" or "-V")
            {
                Console.WriteLine("TheVault " + VaultVersion.Display);
                return;
            }

            bool showHelp = commandLine.Command is null or "help" or "--help" or "-h";

            if (showHelp)
            {
                Help.Print();
                return;
            }

            EnsurePasswordProvided(commandLine);

            VaultService vaultService = new VaultService();
            switch (commandLine.Command)
            {
                case "init":
                    vaultService.Init(commandLine);
                    return;
                case "repl":
                case "shell":
                    using (Repl repl = new Repl(commandLine))
                    {
                        repl.Run();
                    }

                    return;
                case "info":
                    vaultService.Info(commandLine);
                    return;
                case "verify":
                    vaultService.Verify(commandLine);
                    return;
                case "mkdir":
                    vaultService.MakeDirectory(commandLine);
                    return;
                case "import":
                    vaultService.ImportFile(commandLine);
                    return;
                case "write":
                    vaultService.WriteFile(commandLine);
                    return;
                case "cat":
                    vaultService.Cat(commandLine);
                    return;
                case "export" when commandLine.Get("version") is not null:
                    vaultService.ExportVersion(commandLine);
                    return;
                case "export":
                    vaultService.ExportFile(commandLine);
                    return;
                case "history":
                    vaultService.History(commandLine);
                    return;
                case "restore-version":
                    vaultService.RestoreVersion(commandLine);
                    return;
                case "delete-version":
                    vaultService.DeleteVersion(commandLine);
                    return;
                case "retention":
                    vaultService.Retention(commandLine);
                    return;
                case "upgrade-objects":
                    vaultService.UpgradeObjects(commandLine);
                    return;
                case "sign-permissions":
                    vaultService.SignPermissions(commandLine);
                    return;
                case "confirm":
                    vaultService.Confirm(commandLine);
                    return;
                case "backup":
                    vaultService.Backup(commandLine);
                    return;
                case "backup-list":
                    vaultService.BackupList(commandLine);
                    return;
                case "backup-verify":
                    vaultService.BackupVerify(commandLine);
                    return;
                case "backup-restore":
                    vaultService.BackupRestore(commandLine);
                    return;
                case "trash":
                    vaultService.Trash(commandLine);
                    return;
                case "log":
                    vaultService.Log(commandLine);
                    return;
                case "trash-restore":
                    vaultService.TrashRestore(commandLine);
                    return;
                case "trash-purge":
                    vaultService.TrashPurge(commandLine);
                    return;
                case "trash-empty":
                    vaultService.TrashEmpty(commandLine);
                    return;
                case "copy":
                    vaultService.Copy(commandLine);
                    return;
                case "move":
                    vaultService.Move(commandLine);
                    return;
                case "delete":
                    vaultService.Delete(commandLine);
                    return;
                case "ls":
                    vaultService.List(commandLine);
                    return;
                case "tree":
                    vaultService.Tree(commandLine);
                    return;
                case "grant":
                    vaultService.Grant(commandLine);
                    return;
                case "revoke":
                    vaultService.Revoke(commandLine);
                    return;
                case "users":
                    vaultService.Users(commandLine);
                    return;
                case "protect-key":
                    vaultService.ProtectKey(commandLine);
                    return;
                case "keygen":
                    vaultService.KeyGen(commandLine);
                    return;
                case "public-key":
                    vaultService.ExportPublicKey(commandLine);
                    return;
                case "set-name":
                    vaultService.SetVaultName(commandLine);
                    return;
                case "change-password":
                    vaultService.ChangeVaultPassword(commandLine);
                    return;
                case "change-key-password":
                    vaultService.ChangeKeyPassword(commandLine);
                    return;
                case "reset-anchor":
                    vaultService.ResetAnchor(commandLine);
                    return;
                default:
                    Console.Error.WriteLine("Unknown command: " + commandLine.Command);
                    Help.Print();
                    Environment.ExitCode = 2;
                    return;
            }
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("[Error] " + ex.Message);
            Environment.ExitCode = 1;
        }
    }

    /// <summary>
    /// When no password was passed on the command line and we are running interactively,
    /// prompt for it without echoing instead of forcing the user to put it in shell history.
    /// </summary>
    private static void EnsurePasswordProvided(CommandLine cli)
    {
        // Scripted/non-interactive use keeps relying on the explicit options (no prompts possible).
        if (Console.IsInputRedirected)
        {
            return;
        }

        // Copying, listing and checking backups works on the encrypted files and needs no password.
        if (cli.Command is "backup" or "backup-list" || (cli.Command is "backup-verify" && !cli.Flag("deep")))
        {
            return;
        }

        if (!cli.Has("pass") && !cli.Has("key-pass"))
        {
            string? password = ConsoleSecrets.PromptHidden("Vault password: ");
            if (!string.IsNullOrEmpty(password))
            {
                cli.Options["pass"] = password;
            }
        }

        // Rotation commands take a NEW secret. Prompt for it (hidden, with confirmation) so it does not
        // have to be passed as a --new-pass argument that lands in the shell history / process list.
        if (cli.Command is "change-password" or "change-key-password" && !cli.Has("new-pass"))
        {
            string? newPassword = ConsoleSecrets.PromptHiddenConfirmed("New password: ", "Confirm new password: ");
            if (!string.IsNullOrEmpty(newPassword))
            {
                cli.Options["new-pass"] = newPassword;
            }
        }
    }
}
