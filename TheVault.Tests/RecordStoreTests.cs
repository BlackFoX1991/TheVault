using TheVault.Models;
using TheVault.Security;
using TheVault.Services;
using Xunit;

namespace TheVault.Tests;

/// <summary>
/// The record store keeps file histories and trash items beside the node index: one encrypted file per
/// record, named after its digest, checked against the state manifest when it loads.
/// </summary>
public sealed class RecordStoreTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "records-" + Guid.NewGuid().ToString("N"));
    private readonly byte[] _key = CryptoService.RandomBytes(32);

    public RecordStoreTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch (IOException) { }
    }

    private VaultRecordStore<FileHistory> Open(IReadOnlyDictionary<string, string> manifest, byte[]? key = null) =>
        new(_root, "history", "h:", "history", key ?? _key, "vault-id", manifest, history => history.NodeId);

    private static FileHistory History(string nodeId, params string[] objects) => new()
    {
        NodeId = nodeId,
        Versions = objects.Select(name => new FileVersion { ObjectName = name, ObjectBindingId = "b-" + name, Size = name.Length }).ToList()
    };

    private static Dictionary<string, string> Manifest(VaultRecordStore<FileHistory> store) =>
        store.ManifestEntries.ToDictionary(entry => entry.Key, entry => entry.Value);

    [Fact]
    public async Task SavedRecords_LoadBackFromTheManifest()
    {
        var store = Open(new Dictionary<string, string>());
        store.Set(History("n1", "o1", "o2"));
        store.Set(History("n2", "o3"));
        await store.SaveAsync(CancellationToken.None);

        var reopened = Open(Manifest(store));

        Assert.Equal(["n1", "n2"], reopened.Keys.Order());
        Assert.Equal(["o1", "o2"], reopened.Get("n1")!.Versions.Select(version => version.ObjectName));
        Assert.All(Manifest(store).Keys, key => Assert.StartsWith("h:", key));
    }

    [Fact]
    public async Task ChangedRecord_IsWrittenUnderANewName()
    {
        var store = Open(new Dictionary<string, string>());
        store.Set(History("n1", "o1"));
        await store.SaveAsync(CancellationToken.None);
        string[] before = Directory.GetFiles(Path.Combine(_root, "history"));

        store.Get("n1")!.Versions.Add(new FileVersion { ObjectName = "o2" });
        store.Touch("n1");
        await store.SaveAsync(CancellationToken.None);
        string[] after = Directory.GetFiles(Path.Combine(_root, "history"));

        Assert.Single(before);
        Assert.Equal(2, after.Length); // the old file stays until the commit's garbage collection
        Assert.Single(VaultRecordStore<FileHistory>.LiveFileNames(Manifest(store), "h:"));
        Assert.DoesNotContain(Path.GetFileName(before[0]), VaultRecordStore<FileHistory>.LiveFileNames(Manifest(store), "h:"));
    }

    [Fact]
    public async Task TamperedRecord_IsRefused()
    {
        var store = Open(new Dictionary<string, string>());
        store.Set(History("n1", "o1"));
        await store.SaveAsync(CancellationToken.None);
        string file = Directory.GetFiles(Path.Combine(_root, "history")).Single();
        string text = File.ReadAllText(file);
        string tampered = System.Text.RegularExpressions.Regex.Replace(text, "(\"nonceBase64\":\")(.)", match =>
            match.Groups[1].Value + (match.Groups[2].Value == "A" ? "B" : "A"));
        Assert.NotEqual(text, tampered);
        File.WriteAllText(file, tampered);

        var reopened = Open(Manifest(store));

        Assert.Throws<InvalidDataException>(() => reopened.Get("n1"));
    }

    [Fact]
    public async Task RecordUnderAnotherKey_IsRefused()
    {
        var store = Open(new Dictionary<string, string>());
        store.Set(History("n1", "o1"));
        await store.SaveAsync(CancellationToken.None);
        // Point another key's manifest entry at n1's file: the authenticated data does not match.
        Dictionary<string, string> manifest = Manifest(store);
        manifest["h:n2"] = manifest["h:n1"];
        string source = Directory.GetFiles(Path.Combine(_root, "history")).Single();
        string forged = Path.Combine(_root, "history", VaultRecordStore<FileHistory>.LiveFileNames(
            new Dictionary<string, string> { ["h:n2"] = manifest["h:n1"] }, "h:").Single());
        File.Copy(source, forged);

        var reopened = Open(manifest);

        Assert.ThrowsAny<Exception>(() => reopened.Get("n2"));
    }

    [Fact]
    public async Task RemovedRecord_LeavesTheManifest()
    {
        var store = Open(new Dictionary<string, string>());
        store.Set(History("n1", "o1"));
        store.Set(History("n2", "o2"));
        await store.SaveAsync(CancellationToken.None);

        store.Remove("n1");
        await store.SaveAsync(CancellationToken.None);

        Assert.Equal(["h:n2"], Manifest(store).Keys);
        Assert.False(Open(Manifest(store)).Contains("n1"));
    }

    [Fact]
    public async Task RekeyedCopy_ReadsWithTheNewKeyOnly()
    {
        var store = Open(new Dictionary<string, string>());
        store.Set(History("n1", "o1"));
        await store.SaveAsync(CancellationToken.None);
        byte[] newKey = CryptoService.RandomBytes(32);

        var copy = store.CreateRekeyedCopy(newKey);
        await copy.SaveAsync(CancellationToken.None);

        Assert.Equal("o1", Open(Manifest(copy), newKey).Get("n1")!.Versions[0].ObjectName);
        Assert.ThrowsAny<Exception>(() => Open(Manifest(copy)).Get("n1"));
    }

    [Fact]
    public async Task EveryWrite_UsesTheCurrentFormat()
    {
        using TestVault vault = await TestVault.CreateInitializedAsync();
        await vault.ImportTextAsync("/root/a.txt", "a");

        Assert.Equal(VaultMetadata.RsaCurrentVersion, vault.ReadMetadata().Version);
    }
}
