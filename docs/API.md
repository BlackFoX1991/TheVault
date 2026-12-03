# API reference (`TheVault.Api`)

`TheVault.Api` lets you embed the vault in your own .NET application. It wraps the engine in two
interfaces:

- **`IVaultToolkit`** - lifecycle and key management: create vaults, generate/protect/export keys,
  repair, rename, rotate passwords, reset the rollback anchor, and create clients.
- **`IVaultClient`** - everything you do **inside an open vault**: browse, read, write, import,
  export, copy, move, delete, grant, and verify.

Both interfaces offer synchronous and `...Async` (with `CancellationToken`) variants. Long-running
operations accept a `VaultExecutionOptions` for progress reporting and cancellation.

```csharp
using TheVault.Api;

IVaultToolkit toolkit = new VaultToolkit();
```

---

## Connecting to a vault

```csharp
public sealed record VaultConnectionOptions(
    string VaultPath,
    string VaultPassword,
    string? KeyPath = null,          // default: <vault>/keys/owner.key.json
    string? KeyPassword = null,      // default: VaultPassword
    bool AllowUnencryptedKey = false);
```

```csharp
var connection = new VaultConnectionOptions(@"C:\MyVault", "correct horse battery staple");
IVaultClient client = toolkit.CreateClient(connection);
```

---

## Creating a vault

```csharp
public sealed record InitializeVaultRequest(
    string VaultPath, string VaultPassword,
    string? KeyPath = null, string? KeyPassword = null,
    bool Force = false, bool Compress = false, string? Name = null,
    int? ArgonMemoryKiB = null, int? ArgonIterations = null, int? ArgonParallelism = null);
```

```csharp
var result = await toolkit.InitializeVaultAsync(new InitializeVaultRequest(
    VaultPath: @"C:\MyVault",
    VaultPassword: "correct horse battery staple",
    Name: "Personal",
    Compress: true,
    ArgonMemoryKiB: 262144, ArgonIterations: 4));   // "High" strength

// result.Overview, result.KeyPath, result.PublicKeyPath, result.Messages
IVaultClient client = toolkit.CreateClient(
    new VaultConnectionOptions(@"C:\MyVault", "correct horse battery staple"));
```

Set `Profile = VaultCryptoProfile.PostQuantum` on an `InitializeVaultRequest` or
`KeyGenerationRequest` object initializer to select ML-KEM-768 and ML-DSA-65. The enum is in
`TheVault.Models`. `VaultOverview.CryptoProfile` reports the opened vault's profile. The default
for newly generated keys is RSA. An existing owner key supplies the profile when the
initialization request leaves it unset.

---

## `IVaultClient` - operations inside a vault

### Reading & browsing

```csharp
VaultOverview        overview   = await client.GetOverviewAsync();          // counts, format, name, ...
VaultSessionInfo     session    = await client.GetSessionInfoAsync();       // actor id/name, key path
string               start      = await client.GetPreferredStartDirectoryAsync();
VaultDirectoryView   dir        = await client.BrowseDirectoryAsync("/root");
VaultTreeNode        tree       = await client.GetTreeAsync("/root");       // recursive
VaultNodeDetails     details    = await client.GetNodeDetailsAsync("/root/a.txt");
VaultFileContent     preview    = await client.ReadFileContentAsync("/root/a.txt");  // text/binary + display
byte[]               bytes      = await client.ReadFileBytesAsync("/root/a.txt");     // raw, exact
IReadOnlyList<VaultUserView> users = await client.GetUsersAsync();
```

`VaultDirectoryView` exposes the entries plus the caller's `CanCreate/CanGrant/CanDelete` on the
directory; each `VaultEntryView` carries its own per-entry permission flags. `VaultNodeDetails`
includes direct and inherited permission lists.

### Writing & importing

```csharp
await client.CreateDirectoryAsync("/root/docs");
await client.WriteTextAsync("/root/docs/note.txt", "hello");
await client.WriteBytesAsync("/root/docs/data.bin", payload);
await client.WriteFromFileAsync("/root/docs/report.pdf", @"C:\Temp\report.pdf");

ImportResult imp = await client.ImportAsync(@"C:\Temp\photos", "/root/archive");   // file or directory
await client.ImportManyAsync(new[] { @"C:\a.txt", @"C:\b.txt" }, "/root/docs");    // batch (parallel)
```

### Exporting

```csharp
FileExportResult exp = await client.ExportFileAsync("/root/docs/report.pdf", @"C:\Out\report.pdf");
await client.ExportManyAsync(new[]
{
    new VaultExportRequest("/root/a.txt", @"C:\Out\a.txt"),
    new VaultExportRequest("/root/b.txt", @"C:\Out\b.txt"),
});
```

### Reorganizing

```csharp
await client.CopyAsync("/root/a.txt", "/root/a-copy.txt");
await client.MoveAsync("/root/a-copy.txt", "/root/archive/a.txt");
await client.DeleteAsync("/root/archive/a.txt");
```

### Sharing

```csharp
VaultNodeDetails node = await client.GrantAsync(
    vpath: "/root/docs/report.txt",
    userPublicKeyPath: @"C:\Keys\bob.key.pub.pem",
    rights: "read,write",
    name: "Bob");
```

### Verifying

```csharp
IReadOnlyList<string> messages = await client.VerifyAsync();   // throws if an integrity check fails
```

Verification checks the freshness manifest, journal, and presence of all referenced objects.
It authenticates the contents readable by the current key and reports any presence-only checks.
Pass a cancellation token when verifying a large vault.

---

## `IVaultToolkit` - lifecycle, keys & maintenance

```csharp
// Keys (independent of any vault)
KeyGenerationResult  k = await toolkit.GenerateKeyAsync(new KeyGenerationRequest(@"C:\Keys\bob.key.json", "pw", Bits: 3072));
ProtectedKeyResult   p = await toolkit.ProtectKeyAsync(new ProtectKeyRequest(@"C:\raw.pem", @"C:\Keys\out.json", "pw"));
PublicKeyExportResult e = await toolkit.ExportPublicKeyAsync(new PublicKeyExportRequest(@"C:\Keys\bob.key.json", "pw"));

// Maintenance (require the vault password in the connection)
await toolkit.SetVaultNameAsync(connection, "Personal");
await toolkit.ChangeVaultPasswordAsync(connection, newVaultPassword: "new password");
await toolkit.ChangeKeyPasswordAsync(@"C:\MyVault\keys\owner.key.json", "old", "new");
await toolkit.RepairVaultAsync(connection);           // rebuild freshness manifest after a crash
await toolkit.ResetRollbackAnchorAsync(connection);   // re-trust an intentionally restored snapshot
```

---

## Progress & cancellation

Operations that move data accept `VaultExecutionOptions`:

```csharp
using var cts = new CancellationTokenSource();
var options = new VaultExecutionOptions
{
    CancellationToken = cts.Token,
    Progress = new Progress<VaultOperationProgress>(p =>
        Console.WriteLine($"{p.Status}: {p.CurrentItem} ({p.CompletedUnits}/{p.TotalUnits} {p.UnitName})")),
};

await client.ImportAsync(@"C:\Temp\bigfolder", "/root/archive", options);
```

---

## Error handling

- Wrong vault password / tampered metadata -> `InvalidDataException`.
- Missing rights -> `UnauthorizedAccessException`.
- A wrong AES-GCM tag (tampered content/key) -> `AuthenticationTagMismatchException`.
- Integrity failures (journal chain, freshness manifest, rollback) -> `InvalidDataException` with a
  descriptive message; recover via `RepairVaultAsync` (crash) or `ResetRollbackAnchorAsync`
  (intentional restore) only when appropriate.

---

## Threading

A vault is guarded by an in-process reader/writer lock and a cross-process OS file lock, so multiple
readers can run concurrently while writers are serialized - safe to use from the GUI while a CLI
process touches the same vault. See [Architecture & core](ARCHITECTURE.md).
