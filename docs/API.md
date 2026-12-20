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

In a vault with signed rights (`VaultSessionInfo.PermissionsSigned`, `VaultOverview.PermissionsSigned`)
the views also tell what the signatures say:

- `VaultEntryView.ContentStatus` and `VaultNodeDetails.ContentStatus` (files): `Valid` (signed by a
  writer who may write the file), `Endorsed` (confirmed by an admin or the owner), `Unsigned` or
  `Invalid`. `VaultNodeDetails.WrittenBy/WrittenByName` and `ConfirmedBy` name the signers.
- `VaultPermissionView.GrantedBy/GrantedByName`, `CreatorGrant` and `IsValid` for direct grants; a grant
  that is not valid is ignored. `Rights` lists what a valid grant is worth, so a creator grant shows only
  `delete`. Inherited permissions list only what valid grants back.
- `VaultFileHistoryView.CurrentContentStatus` and `VaultVersionView.ContentStatus`.

Reading content that is not `Valid` or `Endorsed` throws `VaultUnverifiedContentException` (with
`Path` and `Status`). To read it anyway, pass `VaultExecutionOptions { AllowUnverifiedContent = true }`
to the read, export or copy call (`ReadFileBytesAsync(vpath, options)` and
`ReadFileContentAsync(vpath, options)` for the calls without options).

```csharp
VaultSnapshot snapshot = await client.GetSnapshotAsync("/root/project");  // whole subtree, one read
foreach (VaultSnapshotEntry entry in snapshot.Entries)
    Console.WriteLine($"{entry.Path} {entry.Revision} read={entry.CanRead} write={entry.CanWrite}");
```

`GetSnapshotAsync` reads a directory subtree under one lock, with the caller's rights per entry and a
`Revision`: an opaque version that changes whenever a file is written and stays the same when it is
moved, renamed or shared. Directories the caller may not list are reported but not descended into.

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

Several changes can go in as one batch with one commit:

```csharp
IReadOnlyList<VaultChangeResult> results = await client.ApplyChangesAsync(new[]
{
    VaultChange.CreateDirectory("/root/project/docs"),
    VaultChange.WriteFile("/root/project/docs/notes.md", @"C:\Work\notes.md", expectedRevision: null), // new file
    VaultChange.WriteFile("/root/project/readme.md", @"C:\Work\readme.md", knownRevision),           // overwrite
    VaultChange.Move("/root/project/old.txt", "/root/project/docs/old.txt", oldRevision),
    VaultChange.Delete("/root/project/tmp.txt", tmpRevision),
});
```

Each change is checked before anything is written: a revision that no longer matches, a taken path
or a non-empty folder to delete gives `Conflict`, a missing right `Denied`, an invalid name or a
missing source file `Failed`. Those changes are skipped and the others are committed together. A
`null` revision for `WriteFile` means the file must not exist yet. `VaultChangeResult.Revision` is
the entry's revision after the change.

### Exporting

```csharp
FileExportResult exp = await client.ExportFileAsync("/root/docs/report.pdf", @"C:\Out\report.pdf");
await client.ExportManyAsync(new[]
{
    new VaultExportRequest("/root/a.txt", @"C:\Out\a.txt"),
    new VaultExportRequest("/root/b.txt", @"C:\Out\b.txt"),
});
```

`ExportToStreamAsync` decrypts a file into any writable stream (left open) without a file on disk,
with the same read right and length checks as an export. The GUI uses it to hand files to Explorer.

```csharp
await using var pipe = ...;  // any Stream
await client.ExportToStreamAsync("/root/docs/report.pdf", pipe);
```

`VaultExportPlan.CreateAsync(client, entries)` expands a selection of files and folders into the flat
list a drop target needs (parents first, Windows-safe and unique names, unreadable entries left out).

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

`DeleteAsync` moves the item to the trash (unless the vault keeps no trash);
`DeletePermanentlyAsync` deletes it for good.

### Versions, trash & journal

```csharp
// Earlier versions, newest first. Number 1 is the content before the current one.
VaultFileHistoryView history = await client.GetHistoryAsync("/root/docs/report.txt");
foreach (VaultVersionView v in history.Versions)
    Console.WriteLine($"{v.Number}  {v.WrittenUtc}  {v.WrittenByName}  {v.Size}  readable: {v.CanRead}");
await client.ExportVersionAsync("/root/docs/report.txt", 1, @"C:\Temp\report.v1.txt");
await client.RestoreVersionAsync("/root/docs/report.txt", 1);   // current content becomes a version
await client.DeleteVersionAsync("/root/docs/report.txt", 2);

// Trash
IReadOnlyList<VaultTrashEntry> trash = await client.GetTrashAsync();
string restoredPath = await client.RestoreFromTrashAsync(trash[0].Id);          // or (id, "/root/other")
await client.PurgeFromTrashAsync(trash[1].Id);
await client.EmptyTrashAsync();                                                // owner only

// Retention (owner changes it; signed by the owner)
VaultRetentionStatus retention = await client.GetRetentionAsync();             // Policy, CanChange
await client.SetRetentionAsync(new VaultRetentionPolicy(MaxVersions: 20, VersionIntervalMinutes: 15, TrashDays: 60));

// Journal, with optional filters
VaultJournalView journal = await client.GetJournalAsync(new VaultJournalQuery(Path: "/root/docs", Limit: 100));
// journal.Entries (Sequence, TimeUtc, Type, Path, ActorName, Details, Summary, SignatureValid),
// journal.ChainValid / ChainMessage, journal.ToCsv()
```

A version is readable only by users who could read it when it was current and can still read the
file; `CanRead` says whether that holds for the caller, and reading one that does not throws
`UnauthorizedAccessException`. Restoring needs `write`, deleting a version `delete`. The trash lists
the caller's own deletions and items below folders they may list. `GetJournalAsync` does not throw
on a damaged journal: it reports it in `ChainValid`/`ChainMessage` and returns the readable entries.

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
later versions are unreadable for revoked users; their key slots also leave the earlier versions.

```csharp
// Owner, once, for vaults created before 0.12: signs every grant and confirms every content as it is.
VaultSignatureResult signed = await client.SignPermissionsAsync();
// Admin: confirms content below a path that no valid signature covers.
VaultSignatureResult confirmed = await client.ConfirmContentAsync("/root/docs");
// signed.Grants, Contents, Versions, Mismatches (objects that no longer match their fingerprint)
```

### Verifying

```csharp
VaultVerificationReport report = await client.VerifyReportAsync();   // throws if an integrity check fails
// report.Generation, JournalEntries, FilesAuthenticated, FilesPresenceOnly, IsComplete,
// report.VersionsChecked, VersionsAuthenticated, TrashItems,
// report.PermissionsSigned, RejectedGrants, RejectedContent, RejectedVersions,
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

## Workspaces (`TheVault.Api.Workspace`)

`VaultWorkspace` mirrors a vault folder with all its subfolders into a local folder and syncs both
ways. It is UI-independent; the GUI adds the file watcher, the timing and the dialogs.

```csharp
var (workspace, created) = await VaultWorkspace.CreateAsync(client, new WorkspaceOptions
{
    VaultId = overview.VaultId, ActorId = session.ActorId, VaultLocation = overview.VaultPath,
    VaultFolder = "/root/project",
    LocalPath = @"C:\Work\project",            // empty or missing
    StatePath = @"C:\Work\.project.state.json", // outside LocalPath
});

WorkspaceSyncReport report = await workspace.SyncAsync(client);      // one round
if (report.DeletionApprovalNeeded)
    await workspace.SyncAsync(client, approveDeletions: true);       // or RestorePendingDeletionsAsync
var again = VaultWorkspace.Load(@"C:\Work\.project.state.json");    // later, e.g. after a restart
```

Each round compares the folder and the vault with the state after the previous round (kept as JSON in
`StatePath`): local changes, new files, deletions and renames (sent as moves) go to the vault in one
`ApplyChangesAsync` batch; vault changes are downloaded. A file changed on both sides stays at its
path in the vault version and the local version is kept beside it as a conflict copy
(`ConflictName`). Unreadable entries and names Windows cannot use stay out of the folder and are never
deleted for being absent; read-only entries are read-only locally. More local deletions than
max(20, 25 %) in one round are held back in `PendingDeletions`. `WorkspaceIgnore.Defaults` leaves out
build output and IDE folders. A missing folder is never taken as "everything deleted", and a lost
state is rebuilt from content hashes without conflicts. `HasUnsyncedLocalChanges()` tells, without
vault access, whether the folder holds changes not sent yet.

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
- Content no valid signature covers (vaults with signed rights) -> `VaultUnverifiedContentException`
  (an `InvalidOperationException`); see *Reading & browsing*. An object that does not match the
  fingerprint its writer signed -> `InvalidDataException`.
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
