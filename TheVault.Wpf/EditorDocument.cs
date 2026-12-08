using System.ComponentModel;
using System.Security.Cryptography;
using ICSharpCode.AvalonEdit.Highlighting;
using TheVault.Text;

namespace TheVault.Wpf;

internal sealed class EditorDocument : INotifyPropertyChanged, IDisposable
{
    private TextEncodingOption _savedEncoding;
    private string _savedNewline;
    private byte[]? _fingerprint;

    internal EditorDocument(string path, byte[] content, bool create, bool writable)
    {
        SuggestedPath = path;
        Path = create ? null : path;
        EncodingDetectionResult detection = TextEncodingService.Detect(content);
        Encoding = _savedEncoding = detection.Encoding;
        if (!detection.IsText)
        {
            Newline = _savedNewline = "\r\n";
            return;
        }

        string text = Encoding.Decode(content);
        Newline = _savedNewline = TextEncodingService.DetectNewline(text);
        CanSave = writable;
        if (!create && writable)
            _fingerprint = SHA256.HashData(content);
        View = new TextEditor(text, writable);
        UpdateHighlighting();
        View.Changed += (_, _) => Changed();
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    public string Name => VaultPathUtility.GetName(DisplayPath);
    public string DisplayPath => Path ?? SuggestedPath;
    public bool IsDirty => CanSave && (Path is null || View!.IsModified || Encoding.Id != _savedEncoding.Id || Newline != _savedNewline);
    internal string? Path { get; private set; }
    internal string SuggestedPath { get; }
    internal bool CanSave { get; }
    internal TextEditor? View { get; }
    internal TextEncodingOption Encoding { get; private set; }
    internal string Newline { get; private set; }
    internal string? Highlighting { get; private set; }
    internal string EncodingName => Encoding.Id == "utf-8-bom" ? T("Utf8WithBom") : Encoding.DisplayName;
    internal string NewlineName => Newline switch { "\r\n" => "CRLF", "\n" => "LF", _ => "CR" };
    internal byte[]? CopyFingerprint() => _fingerprint?.ToArray();

    internal void SetEncoding(TextEncodingOption encoding)
    {
        Encoding = encoding;
        Changed();
    }

    internal void SetNewline(string newline)
    {
        Newline = newline;
        Changed();
    }

    internal void SetHighlighting(string? name)
    {
        Highlighting = name;
        UpdateHighlighting();
    }

    internal byte[] Encode()
    {
        string text = TextEncodingService.NormalizeNewlines(View!.Text, Newline);
        // Validate the chosen encoding before writing so characters outside its repertoire are not lost.
        var strict = (System.Text.Encoding)Encoding.Encoding.Clone();
        strict.EncoderFallback = System.Text.EncoderFallback.ExceptionFallback;
        try { strict.GetByteCount(text); }
        catch (System.Text.EncoderFallbackException) { throw new ArgumentException(T("EditorEncodingCannotSave", EncodingName)); }
        return Encoding.Encode(text);
    }

    internal void MarkSaved(string path, byte[] bytes)
    {
        Path = path;
        _savedEncoding = Encoding;
        _savedNewline = Newline;
        ClearFingerprint();
        _fingerprint = SHA256.HashData(bytes);
        UpdateHighlighting();
        View!.MarkSaved();
        Changed();
    }

    private void UpdateHighlighting()
    {
        var manager = HighlightingManager.Instance;
        View?.SetHighlighting(Highlighting switch
        {
            "" => null,
            null => manager.GetDefinitionByExtension(System.IO.Path.GetExtension(DisplayPath).ToLowerInvariant()),
            string definition => manager.GetDefinition(definition)
        });
    }

    private void Changed()
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(null));
    }

    public void Dispose()
    {
        ClearFingerprint();
        View?.Clear();
    }

    private void ClearFingerprint()
    {
        if (_fingerprint is not null)
            CryptographicOperations.ZeroMemory(_fingerprint);
        _fingerprint = null;
    }
}
