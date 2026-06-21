using System.Text;
using TheVault.Services;
using Xunit;

namespace TheVault.Tests;

public sealed class AtomicFileTests : IDisposable
{
    private readonly string _dir;
    private readonly string _path;

    public AtomicFileTests()
    {
        _dir = Path.Combine(Path.GetTempPath(), "thevault-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_dir);
        _path = Path.Combine(_dir, "data.json");
    }

    private bool HasLeftoverTempFiles() => Directory.GetFiles(_dir, "*.tmp-*").Length > 0;

    [Fact]
    public void WriteAllText_RoundtripsContent_AndLeavesNoTempFile()
    {
        AtomicFile.WriteAllText(_path, "{\"a\":1}", Encoding.UTF8);

        Assert.Equal("{\"a\":1}", File.ReadAllText(_path, Encoding.UTF8));
        Assert.False(HasLeftoverTempFiles());
    }

    [Fact]
    public void WriteAllText_OverwritesExistingFile()
    {
        AtomicFile.WriteAllText(_path, "first", Encoding.UTF8);
        AtomicFile.WriteAllText(_path, "second", Encoding.UTF8);

        Assert.Equal("second", File.ReadAllText(_path, Encoding.UTF8));
        Assert.False(HasLeftoverTempFiles());
    }

    [Fact]
    public async Task WriteAllTextAsync_RoundtripsContent()
    {
        await AtomicFile.WriteAllTextAsync(_path, "async-content", Encoding.UTF8, CancellationToken.None);

        Assert.Equal("async-content", await File.ReadAllTextAsync(_path, Encoding.UTF8));
        Assert.False(HasLeftoverTempFiles());
    }

    [Fact]
    public async Task WriteAsync_RoundtripsContent()
    {
        byte[] payload = Encoding.UTF8.GetBytes("stream-content");
        await AtomicFile.WriteAsync(_path, stream => stream.WriteAsync(payload, CancellationToken.None).AsTask(), CancellationToken.None);

        Assert.Equal("stream-content", await File.ReadAllTextAsync(_path, Encoding.UTF8));
        Assert.False(HasLeftoverTempFiles());
    }

    public void Dispose()
    {
        if (Directory.Exists(_dir))
        {
            Directory.Delete(_dir, recursive: true);
        }
    }
}
