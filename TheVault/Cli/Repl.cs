namespace TheVault.Cli;

public sealed class Repl : IDisposable
{
    private sealed record ParsedInput(List<string> Positionals, Dictionary<string, string> Options);

    private readonly CommandLine _baseCli;

    // One REPL session derives the vault key and decrypts the private key once.
    private readonly VaultService _service = new VaultService(cacheCredentials: true);

    private readonly string? _scriptPath;

    private string _cwd = "/root";

    private VaultSessionInfo? _session;

    public Repl(CommandLine baseCli)
    {
        _baseCli = baseCli;
        _scriptPath = baseCli.Get("script");
    }

    public void Dispose()
    {
        _service.Dispose();
    }

    public void Run()
    {
        _baseCli.Need("path");
        _baseCli.Need("pass");
        using StreamReader? streamReader = OpenScriptReader();
        TextReader input = streamReader ?? Console.In;
        bool interactive = streamReader == null;
        try
        {
            _service.CanEnterDirectory(_baseCli, _cwd);
        }
        catch
        {
            _cwd = "/";
            _service.CanEnterDirectory(_baseCli, _cwd);
        }
        _session = _service.GetSessionInfo(_baseCli);
        Console.WriteLine("TheVault REPL " + VaultVersion.Display);
        Console.WriteLine("Type 'help' for commands, 'exit' to quit.");
        Console.WriteLine();
        while (true)
        {
            string? text = ReadCommandLine(input, interactive);
            if (text == null)
            {
                break;
            }
            text = text.Trim();
            if (text.Length == 0)
            {
                continue;
            }
            try
            {
                if (!HandleLine(text))
                {
                    break;
                }
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("[Error] " + ex.Message);
            }
        }
    }

    private bool HandleLine(string line)
    {
        List<string> list = SplitCommandLine(line);
        if (list.Count == 0)
        {
            return true;
        }
        string text = list[0].Trim().ToLowerInvariant();
        switch (text)
        {
            case "exit":
            case "quit":
            case "q":
                return false;
            case "help":
            case "?":
                PrintHelp();
                return true;
            case "clear":
            case "cls":
                Console.Clear();
                return true;
            case "pwd":
                Console.WriteLine(_cwd);
                return true;
            case "status":
            case "whoami":
            case "me":
                PrintSession();
                return true;
            case "cd":
                ChangeDirectory((list.Count >= 2) ? list[1] : "/root");
                return true;
            case "dir":
            case "ls":
                RunList(list);
                return true;
            case "tree":
                RunTree(list);
                return true;
            case "mkdir":
            case "md":
                RunMkdir(list);
                return true;
            case "type":
            case "cat":
                RunCat(list);
                return true;
            case "put":
            case "import":
                RunImport(list);
                return true;
            case "get":
            case "export":
                RunExport(list);
                return true;
            case "write":
                RunWrite(list);
                return true;
            case "grant":
                RunGrant(list);
                return true;
            case "revoke":
                RunRevoke(list);
                return true;
            case "users":
                _service.Users(BuildCli("users"));
                return true;
            case "info":
                _service.Info(BuildCli("info"));
                return true;
            case "public-key":
                RunPassThrough(text, list);
                return true;
            case "keygen":
                RunPassThrough(text, list);
                return true;
            case "protect-key":
                RunPassThrough(text, list);
                return true;
            default:
                Console.Error.WriteLine("Unknown REPL command: " + text);
                Console.Error.WriteLine("Type 'help' for available commands.");
                return true;
        }
    }

    private void ChangeDirectory(string path)
    {
        string text = ResolveVPath(path);
        _service.CanEnterDirectory(_baseCli, text);
        _cwd = text;
    }

    private void RunList(IReadOnlyList<string> tokens)
    {
        string value = ((tokens.Count >= 2) ? ResolveVPath(tokens[1]) : _cwd);
        _service.List(BuildCli("ls", new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["vpath"] = value }));
    }

    private void RunTree(IReadOnlyList<string> tokens)
    {
        string value = ((tokens.Count >= 2) ? ResolveVPath(tokens[1]) : _cwd);
        _service.Tree(BuildCli("tree", new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["vpath"] = value }));
    }

    private void RunMkdir(IReadOnlyList<string> tokens)
    {
        if (tokens.Count < 2)
        {
            Console.Error.WriteLine("Usage: mkdir <vpath>");
            return;
        }
        _service.MakeDirectory(BuildCli("mkdir", new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["vpath"] = ResolveVPath(tokens[1]) }));
    }

    private void RunCat(IReadOnlyList<string> tokens)
    {
        if (tokens.Count < 2)
        {
            Console.Error.WriteLine("Usage: cat <vpath>");
            return;
        }
        _service.Cat(BuildCli("cat", new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["vpath"] = ResolveVPath(tokens[1]) }));
    }

    private void RunImport(IReadOnlyList<string> tokens)
    {
        if (tokens.Count < 2)
        {
            Console.Error.WriteLine("Usage: import <source-file-or-dir> [vpath]");
            return;
        }
        string text = tokens[1];
        string fileName = Path.GetFileName(Path.TrimEndingDirectorySeparator(text));
        if (string.IsNullOrWhiteSpace(fileName))
        {
            throw new ArgumentException("Source path must point to a file or directory name, not a filesystem root.");
        }
        string value = ((tokens.Count >= 3) ? ResolveVPath(tokens[2]) : ResolveVPath(fileName));
        _service.ImportFile(BuildCli("import", new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["src"] = text,
            ["vpath"] = value
        }));
    }

    private void RunExport(IReadOnlyList<string> tokens)
    {
        if (tokens.Count < 3)
        {
            Console.Error.WriteLine("Usage: export <vpath> <output-file>");
            return;
        }
        _service.ExportFile(BuildCli("export", new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["vpath"] = ResolveVPath(tokens[1]),
            ["out"] = tokens[2]
        }));
    }

    private void RunWrite(IReadOnlyList<string> tokens)
    {
        ParsedInput parsedInput = ParseOptions(tokens.Skip(1).ToList());
        if (parsedInput.Positionals.Count < 1)
        {
            Console.Error.WriteLine("Usage: write <vpath> <text>");
            Console.Error.WriteLine("   or: write <vpath> --text \"hello\"");
            Console.Error.WriteLine("   or: write <vpath> --src C:\\Temp\\file.txt");
            return;
        }
        Dictionary<string, string> options = parsedInput.Options;
        options["vpath"] = ResolveVPath(parsedInput.Positionals[0]);
        if (!options.ContainsKey("src") && !options.ContainsKey("text"))
        {
            if (parsedInput.Positionals.Count < 2)
            {
                Console.Error.WriteLine("Missing text. Use: write <vpath> <text>");
                return;
            }
            options["text"] = string.Join(' ', parsedInput.Positionals.Skip(1));
        }
        _service.WriteFile(BuildCli("write", options));
    }

    private void RunGrant(IReadOnlyList<string> tokens)
    {
        ParsedInput parsedInput = ParseOptions(tokens.Skip(1).ToList());
        if (parsedInput.Positionals.Count < 1)
        {
            Console.Error.WriteLine("Usage: grant <vpath> --user-public <public.pem> --rights read,write");
            Console.Error.WriteLine("   or: grant <vpath> <public.pem> [rights]");
            return;
        }
        Dictionary<string, string> options = parsedInput.Options;
        options["vpath"] = ResolveVPath(parsedInput.Positionals[0]);
        if (!options.ContainsKey("user-public") && parsedInput.Positionals.Count >= 2)
        {
            options["user-public"] = parsedInput.Positionals[1];
        }
        if (!options.ContainsKey("rights") && parsedInput.Positionals.Count >= 3)
        {
            options["rights"] = parsedInput.Positionals[2];
        }
        if (!options.ContainsKey("user-public"))
        {
            Console.Error.WriteLine("Missing --user-public <public.pem>.");
        }
        else
        {
            _service.Grant(BuildCli("grant", options));
        }
    }

    private void RunRevoke(IReadOnlyList<string> tokens)
    {
        ParsedInput parsedInput = ParseOptions(tokens.Skip(1).ToList());
        if (parsedInput.Positionals.Count < 1)
        {
            Console.Error.WriteLine("Usage: revoke <vpath> --user <key id|name|public.pem>");
            Console.Error.WriteLine("   or: revoke <vpath> <key id|name|public.pem>");
            return;
        }
        Dictionary<string, string> options = parsedInput.Options;
        options["vpath"] = ResolveVPath(parsedInput.Positionals[0]);
        if (!options.ContainsKey("user") && parsedInput.Positionals.Count >= 2)
        {
            options["user"] = parsedInput.Positionals[1];
        }
        if (!options.ContainsKey("user"))
        {
            Console.Error.WriteLine("Missing --user <key id|name|public.pem>.");
        }
        else
        {
            _service.Revoke(BuildCli("revoke", options));
        }
    }

    private void RunPassThrough(string command, IReadOnlyList<string> tokens)
    {
        ParsedInput parsedInput = ParseOptions(tokens.Skip(1).ToList());
        CommandLine cli = BuildCli(command, parsedInput.Options);
        switch (command)
        {
            case "keygen":
                _service.KeyGen(cli);
                break;
            case "protect-key":
                _service.ProtectKey(cli);
                break;
            case "public-key":
                _service.ExportPublicKey(cli);
                break;
        }
    }

    private CommandLine BuildCli(string command)
    {
        return BuildCli(command, new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase));
    }

    private CommandLine BuildCli(string command, IDictionary<string, string> extraOptions)
    {
        Dictionary<string, string> dictionary = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        CopyBaseOption(dictionary, "path");
        CopyBaseOption(dictionary, "pass");
        CopyBaseOption(dictionary, "key");
        CopyBaseOption(dictionary, "key-pass");
        foreach (KeyValuePair<string, string> extraOption in extraOptions)
        {
            dictionary[extraOption.Key] = extraOption.Value;
        }
        return CommandLine.From(command, dictionary);
    }

    private void CopyBaseOption(Dictionary<string, string> options, string key)
    {
        string? value = _baseCli.Get(key);
        if (!string.IsNullOrWhiteSpace(value))
        {
            options[key] = value;
        }
    }

    private StreamReader? OpenScriptReader()
    {
        if (string.IsNullOrWhiteSpace(_scriptPath))
        {
            return null;
        }
        return new StreamReader(Path.GetFullPath(Environment.ExpandEnvironmentVariables(_scriptPath)), Encoding.UTF8);
    }

    private string? ReadCommandLine(TextReader input, bool interactive)
    {
        StringBuilder stringBuilder = new StringBuilder();
        do
        {
            if (interactive)
            {
                Console.Write((stringBuilder.Length == 0) ? ("vfs:" + GetPromptActorLabel() + ":" + _cwd + "> ") : "... ");
            }
            string? text = input.ReadLine();
            if (text == null)
            {
                if (stringBuilder.Length == 0)
                {
                    return null;
                }
                throw new ArgumentException("Unexpected end of input inside quoted command.");
            }
            if (stringBuilder.Length > 0)
            {
                stringBuilder.AppendLine();
            }
            stringBuilder.Append(text);
        }
        while (HasUnclosedQuote(stringBuilder.ToString()));
        return stringBuilder.ToString();
    }

    private string GetPromptActorLabel()
    {
        if (_session is not VaultSessionInfo session)
        {
            return "user";
        }
        if (!string.IsNullOrWhiteSpace(session.ActorName))
        {
            return session.ActorName.Trim();
        }
        if (session.ActorId.Length > 8)
        {
            return session.ActorId.Substring(0, 8);
        }
        return session.ActorId;
    }

    private void PrintSession()
    {
        VaultSessionInfo session = _session ??= _service.GetSessionInfo(_baseCli);
        Console.WriteLine("Vault: " + session.VaultPath);
        Console.WriteLine("Actor: " + session.ActorName);
        Console.WriteLine("ActorId: " + session.ActorId);
        Console.WriteLine("OwnerId: " + session.OwnerId);
        Console.WriteLine("Key: " + session.KeyPath);
        Console.WriteLine("Cwd: " + _cwd);
    }

    private string ResolveVPath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || path == ".")
        {
            return _cwd;
        }
        path = path.Trim();
        if (path == "~")
        {
            return "/root";
        }
        if (path.StartsWith('/'))
        {
            return VfsPath.Normalize(path);
        }
        return VfsPath.Normalize(_cwd.TrimEnd('/') + "/" + path);
    }

    private static ParsedInput ParseOptions(IReadOnlyList<string> tokens)
    {
        List<string> list = new List<string>();
        Dictionary<string, string> dictionary = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < tokens.Count; i++)
        {
            string text = tokens[i];
            if (!text.StartsWith("--", StringComparison.Ordinal))
            {
                list.Add(text);
                continue;
            }
            string text2 = text;
            string text3 = text2.Substring(2, text2.Length - 2).Trim();
            if (text3.Length == 0)
            {
                throw new ArgumentException("Empty option name.");
            }
            string value = "true";
            if (i + 1 < tokens.Count && !tokens[i + 1].StartsWith("--", StringComparison.Ordinal))
            {
                value = tokens[i + 1];
                i++;
            }
            dictionary[text3] = value;
        }
        return new ParsedInput(list, dictionary);
    }

    private static bool HasUnclosedQuote(string input)
    {
        bool flag = false;
        bool flag2 = false;
        for (int i = 0; i < input.Length; i++)
        {
            char c = input[i];
            switch (c)
            {
                case '\\':
                    if (i + 1 < input.Length)
                    {
                        char c2 = input[i + 1];
                        if (c2 == '"' || c2 == '\'' || c2 == '\\')
                        {
                            i++;
                        }
                    }
                    continue;
                case '\'':
                    if (!flag2)
                    {
                        flag = !flag;
                        continue;
                    }
                    break;
            }
            if (c == '"' && !flag)
            {
                flag2 = !flag2;
            }
        }
        return flag || flag2;
    }

    private static List<string> SplitCommandLine(string input)
    {
        List<string> list = new List<string>();
        StringBuilder stringBuilder = new StringBuilder();
        bool flag = false;
        bool flag2 = false;
        for (int i = 0; i < input.Length; i++)
        {
            char c = input[i];
            switch (c)
            {
                case '\\':
                    if (i + 1 < input.Length)
                    {
                        char c2 = input[i + 1];
                        if (c2 == '"' || c2 == '\'' || c2 == '\\')
                        {
                            stringBuilder.Append(c2);
                            i++;
                            continue;
                        }
                    }
                    stringBuilder.Append(c);
                    continue;
                case '\'':
                    if (!flag2)
                    {
                        flag = !flag;
                        continue;
                    }
                    break;
            }
            if (c == '"' && !flag)
            {
                flag2 = !flag2;
            }
            else if (char.IsWhiteSpace(c) && !flag && !flag2)
            {
                if (stringBuilder.Length > 0)
                {
                    list.Add(stringBuilder.ToString());
                    stringBuilder.Clear();
                }
            }
            else
            {
                stringBuilder.Append(c);
            }
        }
        if (flag || flag2)
        {
            throw new ArgumentException("Unclosed quote in command line.");
        }
        if (stringBuilder.Length > 0)
        {
            list.Add(stringBuilder.ToString());
        }
        return list;
    }

    private static void PrintHelp()
    {
        Console.WriteLine("REPL commands:\n  pwd                                 Show current virtual directory\n  whoami                              Show active vault/key/user context\n  cd <vpath>                          Change current virtual directory\n  ls [vpath]                          List directory\n  tree [vpath]                        Print tree\n  mkdir <vpath>                       Create virtual directory\n  cat <vpath>                         Print virtual text file\n  write <vpath> <text>                Write text into virtual file\n  write <vpath> --src <file>          Write real file content into virtual file\n  import <source-file-or-dir> [vpath] Import real file or directory. If vpath is omitted, current dir is used\n  export <vpath> <output-file>        Export virtual file\n  grant <vpath> <public.pem> [rights] Grant rights, e.g. read or read,write\n  revoke <vpath> <user>                Revoke a grant (key id, user name or public.pem)\n  users                               List known users\n  info                                Show vault information\n  public-key --key <file> --out <pem> Export public key\n  keygen --key <file> --pass <pass>   Create encrypted key container\n  clear                               Clear console\n  help                                Show this help\n  exit                                Leave REPL\n\nPath handling:\n  Relative paths are resolved from the current virtual directory.\n  Absolute virtual paths start with '/'.\n  '~' jumps to /root.\n  Quoted text may span multiple lines until the closing quote is entered.\n  `repl --script <file>` runs one REPL command per line from a script file.\n\nExamples:\n  cd /root\n  mkdir docs\n  import C:\\Temp\\a.txt docs/a.txt\n  import C:\\Temp\\photos /root/archive\n  cat docs/a.txt\n  write notes.txt \"hello from repl\"\n  export docs/a.txt C:\\Temp\\a.out.txt");
    }
}
