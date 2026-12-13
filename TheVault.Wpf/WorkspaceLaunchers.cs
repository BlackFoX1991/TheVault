using System.Diagnostics;
using Microsoft.Win32;

namespace TheVault.Wpf;

/// <summary>A program a workspace folder can be opened with. <see cref="Id"/> is what the workspace stores.</summary>
internal sealed record WorkspaceLauncher(string Id, string Label, string? Executable)
{
    public const string None = "none";
    public const string Explorer = "explorer";
    public const string VisualStudioCode = "code";
    public const string VisualStudio = "vs";
    public const string ProgramPrefix = "exe:";
    /// <summary>Not stored: picking it asks for a program, which then becomes an <see cref="ProgramPrefix"/> entry.</summary>
    public const string Other = "other";

    /// <summary>
    /// The choices on this machine: VS Code and Visual Studio when installed, a program chosen earlier
    /// (<paramref name="current"/> or the last one picked), Explorer, nothing, and "Other program…".
    /// </summary>
    public static List<WorkspaceLauncher> Available(string? current = null)
    {
        var list = new List<WorkspaceLauncher>();
        if (FindVisualStudioCode() is { } code)
            list.Add(new(VisualStudioCode, "Visual Studio Code", code));
        if (FindVisualStudio() is { } devenv)
            list.Add(new(VisualStudio, "Visual Studio", devenv));
        foreach (string? id in new[] { current, UiStateStore.Instance.WorkspaceProgram })
            if (FromProgram(id) is { } program && list.All(launcher => launcher.Id != program.Id))
                list.Add(program);
        list.Add(new(Explorer, T("WindowsExplorer"), null));
        list.Add(new(None, T("DoNotOpen"), null));
        list.Add(new(Other, T("OtherProgram"), null));
        return Distinct(list);
    }

    /// <summary>A chosen program named like another entry (explorer.exe is "Windows Explorer") gets its file name added.</summary>
    private static List<WorkspaceLauncher> Distinct(List<WorkspaceLauncher> list)
    {
        for (int i = 0; i < list.Count; i++)
        {
            WorkspaceLauncher launcher = list[i];
            if (launcher.Id.StartsWith(ProgramPrefix, StringComparison.Ordinal) && launcher.Executable is { } path &&
                list.Any(other => !ReferenceEquals(other, launcher) && string.Equals(other.Label, launcher.Label, StringComparison.CurrentCultureIgnoreCase)))
                list[i] = launcher with { Label = $"{launcher.Label} ({Path.GetFileName(path)})" };
        }
        return list;
    }

    /// <summary>An <c>exe:</c> choice whose program still exists, labelled with the program's name.</summary>
    private static WorkspaceLauncher? FromProgram(string? id)
    {
        if (id is null || !id.StartsWith(ProgramPrefix, StringComparison.Ordinal) || !File.Exists(id[ProgramPrefix.Length..]))
            return null;
        string path = id[ProgramPrefix.Length..];
        string label;
        try { label = FileVersionInfo.GetVersionInfo(path).FileDescription is { Length: > 0 } description ? description : Path.GetFileNameWithoutExtension(path); }
        catch (IOException) { label = Path.GetFileNameWithoutExtension(path); }
        return new(id, label, path);
    }

    /// <summary>
    /// Fills <paramref name="combo"/> with <paramref name="launchers"/> and handles "Other program…": a file
    /// picker for an .exe, which then is added and selected (and remembered); cancelling goes back to the
    /// previous choice.
    /// </summary>
    public static void Bind(Window owner, ComboBox combo, List<WorkspaceLauncher> launchers, string? selectedId)
    {
        combo.ItemsSource = launchers.Select(launcher => launcher.Label).ToList();
        combo.SelectedIndex = Math.Max(0, launchers.FindIndex(launcher => launcher.Id == selectedId));
        int previous = combo.SelectedIndex;
        combo.SelectionChanged += (_, _) =>
        {
            if (combo.SelectedIndex < 0 || launchers[combo.SelectedIndex].Id != Other)
            {
                previous = combo.SelectedIndex;
                return;
            }
            // Leave the drop-down before the file dialog opens.
            combo.Dispatcher.BeginInvoke(() =>
            {
                string? path = ExplorerDialog.PickFile(owner, T("ChooseProgram"), T("ProgramFilter"), "");
                if (path is not null && FromProgram(ProgramPrefix + Path.GetFullPath(path)) is { } program)
                {
                    UiStateStore.Instance.WorkspaceProgram = program.Id;
                    int existing = launchers.FindIndex(launcher => launcher.Id == program.Id);
                    if (existing < 0)
                    {
                        existing = launchers.FindIndex(launcher => launcher.Id == Explorer);
                        launchers.Insert(existing, program);
                        Distinct(launchers);
                        combo.ItemsSource = launchers.Select(launcher => launcher.Label).ToList();
                    }
                    combo.SelectedIndex = existing;
                }
                else
                {
                    combo.SelectedIndex = previous;
                }
            });
        };
    }

    /// <summary>Opens <paramref name="folder"/> with the stored choice <paramref name="id"/>.</summary>
    public static void Open(string? id, string folder)
    {
        id ??= Explorer;
        if (id == None)
            return;
        if (id.StartsWith(ProgramPrefix, StringComparison.Ordinal))
        {
            Start(id[ProgramPrefix.Length..], folder);
            return;
        }
        switch (id)
        {
            case VisualStudioCode when FindVisualStudioCode() is { } code:
                Start(code, folder);
                return;
            case VisualStudio when FindVisualStudio() is { } devenv:
                // A solution in the folder opens as a solution; otherwise Visual Studio opens the folder.
                string? solution = Directory.EnumerateFiles(folder, "*.slnx").Concat(Directory.EnumerateFiles(folder, "*.sln")).FirstOrDefault();
                Start(devenv, solution ?? folder);
                return;
            default:
                Start("explorer.exe", folder);
                return;
        }
    }

    private static void Start(string executable, string argument)
    {
        using Process? process = Process.Start(new ProcessStartInfo(executable) { ArgumentList = { argument }, UseShellExecute = false });
    }

    internal static string? FindVisualStudioCode()
    {
        string?[] candidates =
        [
            AppPath("Code.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Microsoft VS Code", "Code.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Microsoft VS Code", "Code.exe"),
        ];
        foreach (string? candidate in candidates)
            if (candidate is not null && File.Exists(candidate))
                return candidate;

        // "code.cmd" on PATH sits in <install>\bin; the program is one level up.
        foreach (string directory in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            try
            {
                if (File.Exists(Path.Combine(directory, "code.cmd")) && Path.GetDirectoryName(directory.TrimEnd('\\')) is { } install &&
                    File.Exists(Path.Combine(install, "Code.exe")))
                    return Path.Combine(install, "Code.exe");
            }
            catch (ArgumentException) { }
        }
        return null;
    }

    internal static string? FindVisualStudio()
    {
        string vswhere = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
            "Microsoft Visual Studio", "Installer", "vswhere.exe");
        if (!File.Exists(vswhere))
            return null;
        try
        {
            using Process? process = Process.Start(new ProcessStartInfo(vswhere)
            {
                ArgumentList = { "-latest", "-property", "productPath" },
                UseShellExecute = false, RedirectStandardOutput = true, CreateNoWindow = true
            });
            if (process is null)
                return null;
            string output = process.StandardOutput.ReadToEnd().Trim();
            process.WaitForExit(5000);
            return File.Exists(output) ? output : null;
        }
        catch (Exception ex) when (ex is IOException or System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            return null;
        }
    }

    private static string? AppPath(string executable)
    {
        foreach (RegistryKey hive in new[] { Registry.CurrentUser, Registry.LocalMachine })
        {
            using RegistryKey? key = hive.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\App Paths\" + executable);
            if (key?.GetValue(null) is string path && path.Length > 0)
                return path.Trim('"');
        }
        return null;
    }
}
