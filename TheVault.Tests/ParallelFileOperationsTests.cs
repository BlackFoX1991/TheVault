using TheVault.Models;
using TheVault.Services;
using Xunit;

namespace TheVault.Tests;

public sealed class ParallelFileOperationsTests
{
    [Fact]
    public async Task ParallelImportCopyAndExportPreserveChunkOrderAndFolderContents()
    {
        using TestVault vault = await TestVault.CreateInitializedAsync();
        VaultService service = new();
        VaultExecutionOptions parallel = new() { MaxDegreeOfParallelism = 3 };
        VaultExecutionOptions serial = new() { MaxDegreeOfParallelism = 1 };
        const int chunkSize = 4 * 1024 * 1024;
        byte[] content = new byte[2 * chunkSize + 83];
        content.AsSpan(0, chunkSize).Fill(17);
        content.AsSpan(chunkSize, chunkSize).Fill(83);
        content.AsSpan(2 * chunkSize).Fill(141);
        string source = Path.Combine(vault.Root, "large.bin");
        await File.WriteAllBytesAsync(source, content);
        await service.ImportFileAsync(vault.Cli("import", ("src", source), ("vpath", "/root")), parallel);
        await service.CopyAsync(vault.Cli("copy", ("from", "/root/large.bin"), ("to", "/root/chunks.bin")), parallel);

        string inputFolder = Path.Combine(vault.Root, "source");
        Directory.CreateDirectory(Path.Combine(inputFolder, "subfolder"));
        await File.WriteAllTextAsync(Path.Combine(inputFolder, "one.txt"), "first file");
        await File.WriteAllTextAsync(Path.Combine(inputFolder, "subfolder", "two.txt"), "second file");
        await service.ImportFileAsync(vault.Cli("import", ("src", inputFolder), ("vpath", "/root")), parallel);
        await service.CopyManyAsync(vault.Cli("copy"),
            [new("/root/source", "/root/folder-copy"), new("/root/chunks.bin", "/root/batch-copy.bin")], parallel);
        Assert.Equal("first file", await vault.ReadTextAsync("/root/folder-copy/one.txt"));
        Assert.Equal("second file", await vault.ReadTextAsync("/root/folder-copy/subfolder/two.txt"));

        string serialOutput = Path.Combine(vault.Root, "serial.bin");
        string parallelOutput = Path.Combine(vault.Root, "parallel.bin");
        await service.ExportFileAsync(vault.Cli("export", ("vpath", "/root/batch-copy.bin"), ("out", serialOutput)), serial);
        await service.ExportManyAsync(vault.Cli("export"), [new("/root/batch-copy.bin", parallelOutput)], parallel);
        byte[] serialBytes = await File.ReadAllBytesAsync(serialOutput);
        byte[] parallelBytes = await File.ReadAllBytesAsync(parallelOutput);
        Assert.True(content.AsSpan().SequenceEqual(serialBytes));
        Assert.True(content.AsSpan().SequenceEqual(parallelBytes));
        Assert.Contains(await vault.RunAsync("verify"), line => line.Contains("7 file(s) authenticated", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task CancelingParallelBatchDiscardsStagedFiles(bool import)
    {
        using TestVault vault = await TestVault.CreateInitializedAsync();
        VaultService service = new();
        await vault.WriteTextAsync("/root/a.txt", "first file");
        await vault.WriteTextAsync("/root/b.txt", "second file");
        string source = Path.Combine(vault.Root, "source");
        Directory.CreateDirectory(source);
        await File.WriteAllTextAsync(Path.Combine(source, "a.txt"), "first file");
        await File.WriteAllTextAsync(Path.Combine(source, "b.txt"), "second file");
        string[] originalObjects = Directory.GetFiles(Path.Combine(vault.VaultPath, "objects"));

        using CancellationTokenSource cancellation = new();
        VaultExecutionOptions options = new()
        {
            MaxDegreeOfParallelism = 2,
            CancellationToken = cancellation.Token,
            Progress = new InlineProgress(progress =>
            {
                if (progress.Status == (import ? "Imported file" : "Copied file"))
                    cancellation.Cancel();
            })
        };
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => import
            ? service.ImportFileAsync(vault.Cli("import", ("src", source), ("vpath", "/root")), options)
            : service.CopyManyAsync(vault.Cli("copy"), [new("/root/a.txt", "/root/c.txt"), new("/root/b.txt", "/root/d.txt")], options));

        Assert.Equal(originalObjects.Order(), Directory.GetFiles(Path.Combine(vault.VaultPath, "objects")).Order());
        Assert.Contains(await vault.RunAsync("verify"), line => line.Contains("2 file(s) authenticated", StringComparison.Ordinal));
    }

    private sealed class InlineProgress(Action<VaultOperationProgress> report) : IProgress<VaultOperationProgress>
    {
        public void Report(VaultOperationProgress value) => report(value);
    }
}
