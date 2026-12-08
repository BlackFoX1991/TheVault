using System.Diagnostics;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Windows.Interop;
using System.Windows.Threading;

namespace TheVault.Wpf;

internal sealed class ExternalDocuments : IDisposable
{
    private readonly MainWindow _window;
    private readonly DispatcherTimer _timer;
    private readonly List<OpenDocument> _documents = new();
    private bool _disposed;
    private bool _reviewing;

    public ExternalDocuments(MainWindow window)
    {
        _window = window;
        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _timer.Tick += async (_, _) => await ReviewPendingAsync();
    }

    public async Task OpenAsync(VaultSessionContext origin, ExplorerEntry entry, bool usePicker,
        VaultExecutionOptions options, Action onDecrypted)
    {
        string directory = Path.Combine(Path.GetTempPath(), $"TheVault.Wpf-{Guid.NewGuid():N}");
        string path = Path.Combine(directory, MainWindow.SafeFileName(entry.Source.Name));
        OpenDocument? document = null;
        try
        {
            using WindowsIdentity user = WindowsIdentity.GetCurrent();
            var security = new DirectorySecurity();
            security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
            security.AddAccessRule(new FileSystemAccessRule(
                user.User ?? throw new InvalidOperationException(T("WindowsAccountUnavailable")),
                FileSystemRights.FullControl, InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit,
                PropagationFlags.None, AccessControlType.Allow));
            new DirectoryInfo(directory).Create(security);

            await Task.Run(() => origin.Client.ExportManyAsync([new VaultExportRequest(entry.Path, path)], options), options.CancellationToken);
            onDecrypted();
            byte[] baseline = await Task.Run(() => ReadHash(path), options.CancellationToken);
            if (!_window.IsCurrentSession(origin.Overview.VaultId, origin.SessionInfo.ActorId))
            {
                DeleteCopy(path);
                return;
            }
            document = new OpenDocument(origin.Overview.VaultId, origin.SessionInfo.ActorId, entry, path, baseline);
            StartWatching(document);
            _documents.Add(document);
            if (usePicker)
            {
                if (!NativeOpenWith.Show(new WindowInteropHelper(_window).EnsureHandle(), path))
                    Remove(document, wipe: true);
            }
            else
            {
                using Process? process = Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
            }
        }
        catch
        {
            if (document is not null)
                Remove(document, wipe: true);
            else
                DeleteCopy(path);
            throw;
        }
    }

    private void StartWatching(OpenDocument document)
    {
        var watcher = new FileSystemWatcher(Path.GetDirectoryName(document.Path)!, Path.GetFileName(document.Path))
        {
            NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.Size
        };
        void Changed(object sender, FileSystemEventArgs e)
        {
            _ = _window.Dispatcher.InvokeAsync(() =>
            {
                if (!_disposed && _documents.Contains(document))
                {
                    document.CheckAfter = DateTime.UtcNow.AddMilliseconds(1200);
                    Resume();
                }
            });
        }
        watcher.Created += Changed;
        watcher.Changed += Changed;
        watcher.Renamed += Changed;
        document.Watcher = watcher;
        watcher.EnableRaisingEvents = true;
    }

    public void Resume()
    {
        if (!_disposed && _documents.Any(document => document.CheckAfter.HasValue))
            _timer.Start();
    }

    private async Task ReviewPendingAsync()
    {
        if (_disposed || _reviewing || !_window.CanReviewExternalEdits)
            return;

        _reviewing = true;
        try
        {
            foreach (OpenDocument document in _documents.ToArray())
            {
                if (document.CheckAfter is not DateTime due || due > DateTime.UtcNow)
                    continue;

                byte[] current;
                try
                {
                    current = await Task.Run(() => ReadHash(document.Path));
                }
                catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
                {
                    // Replacement saves send another notification when the new file arrives.
                    if (document.CheckAfter == due)
                        document.CheckAfter = null;
                    continue;
                }
                catch (IOException)
                {
                    if (document.CheckAfter == due)
                        document.CheckAfter = DateTime.UtcNow.AddSeconds(1);
                    continue;
                }
                catch (UnauthorizedAccessException)
                {
                    if (document.CheckAfter == due)
                        document.CheckAfter = null;
                    continue;
                }

                if (_disposed || !_window.CanReviewExternalEdits)
                    break;
                if (document.CheckAfter != due)
                    continue;

                document.CheckAfter = null;
                if (current.AsSpan().SequenceEqual(document.Baseline))
                    continue;

                Remove(document, wipe: false);
                bool canReimport = _window.IsCurrentSession(document.VaultId, document.ActorId) && document.Entry.Source.CanWrite;
                if (canReimport && ExplorerDialog.Message(_window, T("ExternalFileChanged"),
                    T("ExternalReimportConfirm", document.Entry.Source.Name), T("Apply"), warning: true) &&
                    await _window.ReimportExternalAsync(document.VaultId, document.ActorId, document.Entry, document.Path))
                {
                    DeleteCopy(document.Path);
                }
                else
                {
                    ExplorerDialog.Message(_window, T("ExternalWorkingCopy"),
                        T("ExternalWorkingCopyLocation", Environment.NewLine, document.Path));
                }
            }
        }
        finally
        {
            _reviewing = false;
            if (!_documents.Any(document => document.CheckAfter.HasValue))
                _timer.Stop();
        }
    }

    private static byte[] ReadHash(string path)
    {
        if (File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint))
            throw new UnauthorizedAccessException(T("ExternalCopyRedirected"));
        using FileStream stream = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.None);
        return SHA256.HashData(stream);
    }

    private void Remove(OpenDocument document, bool wipe)
    {
        document.Watcher?.Dispose();
        _documents.Remove(document);
        if (wipe)
            DeleteCopy(document.Path);
    }

    private static void DeleteCopy(string path)
    {
        string directory = Path.GetDirectoryName(path)!;
        try
        {
            if (!Directory.Exists(directory) || File.GetAttributes(directory).HasFlag(FileAttributes.ReparsePoint))
                return;
            if (File.Exists(path))
            {
                if (!File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint))
                {
                    using FileStream stream = File.Open(path, FileMode.Open, FileAccess.Write, FileShare.None);
                    byte[] zeros = new byte[81920];
                    long bytes = stream.Length;
                    while (bytes > 0)
                    {
                        int count = (int)Math.Min(bytes, zeros.Length);
                        stream.Write(zeros, 0, count);
                        bytes -= count;
                    }
                    stream.Flush(flushToDisk: true);
                }
                File.Delete(path);
            }
            Directory.Delete(directory);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // An external editor may still have the file open.
        }
    }

    public void Dispose()
    {
        _disposed = true;
        _timer.Stop();
        foreach (OpenDocument document in _documents.ToArray())
            Remove(document, wipe: true);
    }

    private sealed record OpenDocument(string VaultId, string ActorId, ExplorerEntry Entry, string Path, byte[] Baseline)
    {
        public FileSystemWatcher? Watcher { get; set; }
        public DateTime? CheckAfter { get; set; }
    }
}
