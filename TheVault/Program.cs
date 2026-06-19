namespace TheVault;

internal static class Program
{
    private static void Main(string[] args)
    {
        try
        {
            CommandLine commandLine = CommandLine.Parse(args);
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
                    new Repl(commandLine).Run();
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
                case "export":
                    vaultService.ExportFile(commandLine);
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
        if (cli.Has("pass") || cli.Has("key-pass") || Console.IsInputRedirected)
        {
            return;
        }

        string? password = ConsoleSecrets.PromptHidden("Vault password: ");
        if (!string.IsNullOrEmpty(password))
        {
            cli.Options["pass"] = password;
        }
    }
}
