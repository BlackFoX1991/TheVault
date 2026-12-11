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
using IVaultClient client = toolkit.CreateClient(connection);
```

A client derives the vault key (Argon2id) and loads the private key once, on its first call, and
reuses them for its later calls. `IVaultClient` is `IDisposable`: dispose the client when the session
ends to zero the cached vault key and release the private key. If the vault password is rotated
elsewhere, the client notices the changed key derivation parameters and derives again.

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
// imp.ResolvedPath is where it landed: an existing folder as target gets the source name appended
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

Access follows the location: a move drops rights inherited from the old parent folders and applies
those of the new ones (direct grants stay). It throws `UnauthorizedAccessException` and changes
nothing when a user would gain access to a file you cannot read. A copy gets a fresh file key and only
the rights of its new location.

### Sharing

```csharp
VaultNodeDetails node = await client.GrantAsync(
    vpath: "/root/docs/report.txt",
    userPublicKeyPath: @"C:\Keys\bob.key.pub.pem",
    rights: "read,write",
    name: "Bob");

// user: key id, unique user name, or public key file. The owner cannot be revoked.
node = await client.RevokeAsync("/root/docs/report.txt", user: "Bob");
```

Revoking cannot take back what was already read. Every write of a file uses a fresh file key, so
later versions are unreadable for revoked users.

### Verifying

```csharp
VaultVerificationReport report = await client.VerifyReportAsync();   // throws if an integrity check fails
// report.Generation, JournalEntries, FilesAuthenticated, FilesPresenceOnly, IsComplete,
// report.Warnings (security warnings), report.Messages (the status lines)
IReadOnlyList<string> messages = await client.VerifyAsync();         // status lines only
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
VaultVerificationReport r = await toolkit.RepairVaultReportAsync(connection);   // see below
await toolkit.ResetRollbackAnchorAsync(connection);   // re-trust an intentionally restored snapshot
```

The repair depends on the storage layout (`r.Outcome`). For a vault created or written by v0.9+
(layout 2) it is `Cleaned`: the committed state is verified against the manifest (never re-blessed)
and leftovers of interrupted operations are deleted. For a vault last written by v0.8 or earlier it
is `ManifestRebuilt`: the freshness manifest is recomputed from the files on disk, so use it only
after a crash. `RepairVaultAsync` does the same and returns the status lines.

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

## Security warnings

Some conditions do not stop an operation but should be seen: an anti-rollback anchor that could not be
verified and was ignored, a vault close to its nonce bound, or journal records of an interrupted write
that were discarded. They appear in the returned messages as `WARNING: ...` lines, in
`VaultVerificationReport.Warnings`, and as an event for the whole process:

```csharp
VaultWarnings.Raised += message => logger.LogWarning("{Message}", message);   // raised on the worker thread
```

---

## Error handling

- Wrong vault password / tampered metadata -> `InvalidDataException`.
- Missing rights -> `UnauthorizedAccessException`.
- A wrong AES-GCM tag (tampered content/key) -> `AuthenticationTagMismatchException`.
- Integrity failures (journal chain, freshness manifest, rollback, owner key changed) ->
  `InvalidDataException` with a descriptive message. For a layout-1 vault a manifest mismatch after a
  crash is recovered with `RepairVaultReportAsync`; in layout 2 a mismatch means tampering or a
  storage fault ("...its storage is damaged"), and the remedy is a backup. Use
  `ResetRollbackAnchorAsync` only after an intentional restore or owner change.

---

## Threading

A vault is guarded by an in-process reader/writer lock and a cross-process OS file lock, so multiple
readers can run concurrently while writers are serialized - safe to use from the GUI while a CLI
process touches the same vault. See [Architecture & core](ARCHITECTURE.md).
