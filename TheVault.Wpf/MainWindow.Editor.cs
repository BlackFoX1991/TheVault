using System.Security.Cryptography;

namespace TheVault.Wpf;

public partial class MainWindow
{
    private EditorWindow? _editorWindow;

    private Task NewTextAsync()
    {
        if (_session is { } session && EditorNewPath(session, null) is { } path)
            GetEditor(session).AddNew(path);
        return Task.CompletedTask;
    }

    private async Task EditTextAsync()
    {
        if (_session is not { } session || SingleSelected() is not { } entry || !EditorCanWrite(session))
            return;
        if (_editorWindow?.FocusPath(entry.Path) == true)
            return;

        byte[]? content = null;
        try
        {
            await RunAsync(T("DecryptingTextFile"), async options =>
                content = await Task.Run(() => session.Client.ReadFileBytesAsync(entry.Path,
                    options.CancellationToken, options.MaxDegreeOfParallelism), options.CancellationToken),
                fileOperation: FileOperationKind.Decrypt);
            if (content is not null && !CheckIdle() && ReferenceEquals(session, _session))
                GetEditor(session).AddFile(entry.Path, content, entry.Source.CanWrite);
        }
        finally
        {
            if (content is not null)
                CryptographicOperations.ZeroMemory(content);
        }
    }

    internal bool EditorCanWrite(VaultSessionContext session) => ReferenceEquals(_session, session) && Ready;

    internal string? EditorNewPath(VaultSessionContext session, string? activePath)
    {
        if (!EditorCanWrite(session))
            return null;
        string? activeParent = activePath is null ? null : VaultPathUtility.GetParent(activePath);
        string? parent = activeParent is not null && _directories.TryGetValue(activeParent, out var directory) && directory.CanCreate
            ? activeParent : _directory is { CanCreate: true } ? _currentPath : null;
        return parent is null ? null : VaultPathUtility.Combine(parent, T("NewTextFilename"));
    }

    internal async Task<bool> SaveEditorBytesAsync(VaultSessionContext session, EditorWindow editor, string path,
        byte[] content, byte[]? expectedSha256)
    {
        if (CheckIdle() || !EditorCanWrite(session) || !ReferenceEquals(editor, _editorWindow))
            return false;
        bool saved = false;
        await MutateAsync(T("EncryptingTextFile"), async options =>
        {
            await session.Client.WriteEditedBytesAsync(path, content, expectedSha256, options);
            saved = true;
        }, FileOperationKind.Encrypt, errorOwner: editor);
        return saved && !CheckIdle() && ReferenceEquals(session, _session) && ReferenceEquals(editor, _editorWindow);
    }

    private EditorWindow GetEditor(VaultSessionContext session)
    {
        if (_editorWindow is not null)
            return _editorWindow;
        var editor = new EditorWindow(this, session);
        editor.PreviewMouseMove += RecordInput;
        editor.PreviewMouseDown += RecordInput;
        editor.PreviewMouseWheel += RecordInput;
        editor.PreviewKeyDown += RecordInput;
        editor.PreviewTextInput += RecordInput;
        editor.Activated += (_, _) => CheckIdle();
        editor.Closed += (_, _) =>
        {
            if (ReferenceEquals(_editorWindow, editor))
                _editorWindow = null;
        };
        return _editorWindow = editor;
    }

    private void CloseTextEditor()
    {
        if (_editorWindow is not { } editor)
            return;
        _editorWindow = null;
        foreach (ExplorerDialog dialog in _sessionDialogs.ToArray().Reverse())
        {
            for (Window? owner = dialog.Owner; owner is not null; owner = owner.Owner)
            {
                if (!ReferenceEquals(owner, editor))
                    continue;
                dialog.Expire();
                break;
            }
        }
        editor.Expire();
    }
}
