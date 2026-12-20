# Architecture & core

This document explains how TheVault works internally: the on-disk layout, the key hierarchy and
cryptography, the storage engine, the integrity/anti-rollback model, and crash safety. It is aimed
at developers and security reviewers.

## Solution layout

| Project | Target | Role |
|---|---|---|
| `TheVault` | `net10.0` | Core engine + CLI. Contains all cryptography, storage, and the VFS. |
| `TheVault.Api` | `net10.0` | Thin client/toolkit facade (`IVaultClient`, `IVaultToolkit`) over the engine, plus the workspace sync engine (`Workspace/`). |
| `TheVault.Wpf` | `net10.0-windows` | Windows desktop application. Uses `TheVault.Api` for vault operations. |
| `TheVault.Tests` | `net10.0` | xUnit test suite. |

Inside `TheVault`:

- `Security/CryptoService` - all primitives (KDF, AEAD, HKDF, RSA, MAC, signatures).
- `Services/VaultService` - the orchestrator (sync + async + maintenance partials).
- `Services/VaultNodeStore` - the segmented, lazily-loaded node index.
- `Services/VaultObjectStorageService` - chunked, streamed file-content storage.
- `Services/VaultJournalStore` - the append-only encrypted audit log.
- `Services/VaultAnchorStore` - the portable anti-rollback anchor.
- `Services/VaultAccessCoordinator` - in-process RW lock + cross-process file lock.
- `Services/VaultRotationRecovery` - rolls back a password rotation that v0.8 left interrupted.
- `Storage/AtomicFile` - atomic, flush-to-disk file writes.
- `Vfs/VfsPath`, `Vfs/VfsNode` - virtual path normalization and node model.
- `Text/TextEncodingService` - encoding detection/decoding for the GUI editor.

## On-disk layout

A vault is a single folder:

```
MyVault/
+- vault.json                 # MAC-protected metadata: the single commit point (see Crash safety)
+- index-<tag>.enc            # authenticated encrypted index (users); <tag> comes from its digest
+- segments/
|  +- <name(dirPath)>-<tag>.seg    # encrypted listing of one directory's children; <name> is a
|                                  # keyed HMAC of the folder path (see The node index)
+- objects/
|  +- <guid>.blob             # encrypted, chunked file content (legacy: <guid>.blob.json)
+- history/
|  +- <hash(nodeId)>-<tag>.rec      # encrypted version list of one file (see Versions and trash)
+- trash/
|  +- <hash(trashId)>-<tag>.rec     # encrypted trash entry: the deleted subtree and its histories
+- journal/
|  +- journal.log             # append-only encrypted JSONL audit log (one AEAD record per line);
|                             # journal-<guid>.log after a password rotation
+- keys/
|  +- owner.key.json          # encrypted private-key container
|  +- owner.key.pub.pem       # public-key sidecar
|  +- owner.key.anchors.json  # portable anti-rollback anchor (lives next to the key)
+- .lock                      # cross-process exclusive lock file (transient)
```

This is layout 2. Its metadata versions: 7 (RSA) and 8 (Post-quantum); 9 and 10 once the vault holds
a version history or a trash entry, which v0.10 and older refuse; 11 and 12 with padded objects; 13
and 14 with keyed segment names. Each version is read as it is, and the first write moves the vault to
13 or 14. Vaults written by v0.8 and earlier use layout 1: `index.enc`, `segments/<sha256(dirPath)>.seg`
and files that are overwritten in place. TheVault reads layout 1 as it is and moves a vault to layout 2
on its first write (see *Crash safety*). Older TheVault versions refuse vaults in a newer version.

Nothing on disk reveals file names, sizes, contents, or the tree structure in the clear.

## Key hierarchy

```
vault password --Argon2id--> vault key (32 bytes)
                                |
                 +--------------+---------------------------+
            HKDF |         HKDF |                       HKDF |      (direct use)
                 v              v                            v            v
          segment key     journal key                metadata MAC    index encryption
       (segments/*.seg) (journal records)               key            key
          segment name key
       (segment file names)

anchor secret (random, kept in the encrypted metadata) --HKDF--> anchor MAC key

per file: random 32-byte content key --vault crypto profile--> wrapped into a KeySlot per user
```

- **Vault key** = `Argon2id(password, kdf)`. Defaults: 3 iterations, 65536 KiB (64 MiB) memory,
  parallelism 1, 32-byte output, 16-byte random salt. Parameters are stored in `vault.json` so the
  vault opens reproducibly anywhere. PBKDF2-HMAC-SHA256 is supported only for reading older containers.
- **Sub-keys** are derived with HKDF-SHA256 from the vault key (cheap), one per purpose, each bound
  to the vault id - so segments, the journal, and metadata MACs use independent keys.
- **File content keys** are random per file and never derived from the password. They are wrapped
  for each authorized user's public key (a `KeySlot`). Sharing adds a slot; revoking removes it.
  Every write of a file draws a new key and wraps it for the current slot holders, so a revoked user
  cannot read later versions. A slot records whether it was granted directly or inherited from a
  folder ACL; moves recompute the inherited slots for the new location, and copies start with a new
  key and the slots of their target.
- **Session cache:** the CLI derives the vault key for every command. An API client
  (`VaultClient`) and the REPL keep a copy of the vault key, accepted only after the metadata MAC
  verified it, and the loaded private key, keyed by the KDF parameters and the key file's hash, for
  the life of the session. Each operation gets its own copy of the key, which it zeroes afterwards;
  disposing the client zeroes the cache. A password rotated by another process changes the KDF
  parameters, so the cache misses and derives again.

## Encryption

- **AEAD:** AES-256-GCM-SIV (RFC 8452) with a fresh random 96-bit nonce and a 128-bit tag on each
  newly encrypted record. The implementation uses Bouncy Castle. SIV packets use a dedicated
  HKDF subkey to separate them from legacy GCM packets.
  Additional Authenticated Data (AAD) binds each ciphertext to its purpose and location (vault id +
  `index`/`segment:<hash>`/`journal`/`object:<binding>/<chunk>/<count>`/`meta`), so a record cannot
  be moved, swapped, or replayed into another slot.
- **Nonce safety:** the engine generates random nonces for GCM-SIV and preserves the generation
  checks used for legacy GCM records.
- **Asymmetric:** RSA-3072 by default (keygen minimum 2048), OAEP-SHA256 for key wrapping, PSS for
  journal signatures. The Post-quantum profile uses ML-KEM-768 for key encapsulation with HKDF-SHA256
  and AES-256-GCM-SIV for file-key wrapping. ML-DSA-65 signs the journal.
- Current vaults use metadata version 13 for RSA and 14 for Post-quantum (GCM-SIV, layout 2; see
  *On-disk layout* for 7 to 12). Versions 5 and 6 are GCM-SIV vaults in layout 1; the reader also
  supports GCM vaults in versions 1 to 4. Writing updates the format to 13 or 14 and may leave older
  objects and journal entries alongside GCM-SIV records. The crypto profile stays the same as in the
  original vault.
- Post-quantum sharing requires Post-quantum keys. Each key container holds two encrypted
  private seeds and exports both public keys in a PEM bundle covered by a single fingerprint.
  The profile uses native .NET cryptography when both algorithms are available and Bouncy Castle on other systems, including Windows 10.

## The node index (segments)

The VFS metadata (directories, files, ACLs, key slots) is **not** one monolithic blob:

- Each directory's direct children live in their own encrypted segment file,
  `segments/<name>-<tag>.seg`. A node lives in exactly one segment - the one keyed by its parent
  path. `<name>` is HMAC-SHA256 of the folder path under a segment name key derived from the vault
  key (format 13/14), so the file names do not let anyone confirm a guessed folder path; formats up
  to 12 used the plain SHA-256 and are renamed with their first write (once: that save writes every
  folder listing and says so; the old files stay until the next commit). Segments are found only
  through the freshness manifest (directory name -> digest); the `<tag>` in the name is derived from
  that digest, and files the manifest does not name are never read.
- Segments are written by anyone with the vault password, so their structure is checked when they
  are loaded: a segment belongs to the folder its name was derived from, and every entry in it is a
  direct child of that folder (no `.`, `..`, empty name or backslash). A segment that fails is
  refused like a damaged one, so a crafted path can neither reach outside a folder (a workspace, an
  export) nor make a walk of the tree run in circles. Trash records are checked the same way before
  a restore.
- Point operations load only the segment(s) they touch. On save, a loaded segment is re-serialized
  and compared with what is on disk; only segments whose content changed are written, each under a
  new name. A directory without children has no segment at all.
- An encrypted index file holds the user table and seeds the node store; it is rewritten only when
  the user table changes.
- **New names** must be storable on every file system the vault may be exported or synced to: no
  characters Windows rejects, no trailing dot or space, no reserved device name (`CON`, `NUL.txt`,
  `COM1`, ...) and no second entry in a folder whose name differs only in upper and lower case.
  Existing names are never re-validated, so vaults with such names stay readable.
- The total node count is maintained incrementally (baseline + delta) in the metadata, so summary
  screens never have to load and decrypt every segment.

## File content (objects)

File bytes are stored in `objects/<guid>.blob`, independent of the node metadata:

- An object name comes from state anyone with the vault password can write, so only names of that
  exact shape (a GUID in lower-case hex, `.blob`, or `.blob.json` / `.json` of the first versions) are
  ever turned into paths, read or deleted; any other name is refused as damaged state.
- Content is split into 4 MiB plaintext chunks; each chunk is optionally LZMA2-compressed
  (lossless; skipped below 8 KiB and for already-compressed extensions), then AES-256-GCM-SIV
  encrypted. Version 3+ objects derive a key from the file key and their fresh binding identifier.
  Older version 1 and 2 objects retain their original GCM encoding.
- **Sizes are hidden (format v5).** The content is padded to its Padmé size class (at least 1 KiB;
  at most about 12 % larger), and the header carries only the chunk count. Each chunk keeps its
  compression id and lengths inside the ciphertext, so the object file reveals only the size class;
  the exact size is in the encrypted node. Encrypted JSON documents (index, segments, records, journal
  lines) are padded the same way with trailing spaces (at least 256 bytes). `upgrade-objects` rewrites
  older objects as v5 under the same file key.
- The header records the magic, format version and chunk count (formats up to 4 also the size); each
  chunk's AAD binds it to the object binding id, its index, **and** the total chunk count (so dropping
  a trailing chunk to truncate the file makes the remaining chunks fail authentication). Version 4
  objects also bind the chunk's compression id and plaintext length into the AAD.
- Every chunk must have exactly the plaintext length implied by the object size, and the object size
  must match the size in the authenticated index. For older objects, whose chunk headers are outside
  the AEAD, this is what turns a flipped compression id into an error instead of garbage output.
- Reading and writing stream chunk-by-chunk; chunk length fields are validated before allocation to
  reject corrupt/tampered objects safely.
- File content round-trips **byte-for-byte** (any encoding, any binary).
- Every object written gets a **fingerprint**: the SHA-256 of the object file, hashed while it is
  written and checked whenever it is read. It is part of the content statement the writer signs (see
  *Signed rights and contents*).

## Versions and trash

Earlier versions and trash entries are **records** beside the index rather than part of the folder
segments, so listing a folder never loads them:

- A record is one encrypted JSON document (AES-256-GCM-SIV under a record key derived from the vault
  key; AAD = kind, vault id and record key). History records are keyed by the file's node id, so a
  move or rename keeps the history; trash records by a random id. Their digests sit in the freshness
  manifest (`h:<nodeId>`, `t:<id>`), so a record cannot be rolled back, swapped or dropped on its own.
  Like every state file a changed record is written under a new name and committed by `vault.json`.
- A **version** keeps the replaced object (nothing is copied), its size, time, author and a copy of
  the file's key slots at that time. Overwriting archives the current content; a write by the same
  user within the version interval replaces the newest state instead of adding a version, and beyond
  the limit the oldest versions go. Their objects are deleted with the next commit.
- Times come from the clock of the computer that writes. A version stamped in the future (written on a
  computer whose clock ran ahead) does not count as recent. When the clock is behind the vault's last
  change, deletions are stamped with the time of that change and expired trash is not purged; the
  user is told to check the clocks. A computer whose clock runs far ahead can still purge trash early
  on its own commits: without a trusted time source, a clock that is ahead cannot be told from a vault
  that was idle. The computers with a correct clock then see a change stamped in the future and warn.
- **Access to versions only shrinks.** Reading a version needs a key slot in that version **and** the
  read right on the file today. Revoking a user, or a move or folder change that removes an inherited
  reader, removes that user's slot from every version too (removing a slot needs no key). New readers
  get slots only on the current content. The owner always keeps access.
- Restoring a version re-encrypts its content under a fresh file key for today's readers and
  archives the current content.
- **Deleting** moves the subtree (nodes with slots and ACLs, plus the histories of its files) into a
  trash record and a small catalog in the index; no object is deleted. Restoring puts it back and
  recomputes rights for the target folder as a move does. Entries older than the trash period are
  removed before the next commit; their objects are deleted with the commit after it.
- The retention policy (versions, interval, trash days) is stored in the index and **signed by the
  owner**; an invalid signature is reported (once per operation) and the defaults (10 versions, 15
  minutes, 30 days) apply.
- `verify` checks that every history belongs to an existing file, that catalog and records match,
  that all version objects exist, and authenticates the versions the caller can read.

## The audit journal

- The journal (`journal/journal.log`, or the file the metadata names) is append-only JSONL with one
  encrypted record per line. The metadata records its committed length in bytes: bytes past it
  belong to an operation that never committed, are ignored when reading, and are cut off before the
  next append; a file shorter than the committed length was truncated and is an error.
- Before appending, only the last committed record is read and checked against the chain anchor
  (constant cost, however long the journal is). `verify` checks the whole chain.
- The actor signs each entry with RSA-PSS or ML-DSA-65, according to the vault profile.
- Entries are **hash-chained**: each carries a dense sequence number and the hash of its predecessor;
  the chain head (count + hash) is anchored in the MAC-protected metadata. This makes silent
  truncation, reordering, and duplication of the (encrypted) log detectable.
- `verify` walks the chain, checks the anchor, and verifies every signature.
- It checks for every file object referenced by the authenticated index. For files readable by
  the current key, it also authenticates the contents and checks their decoded size.

## Signed rights and contents

Every member of a shared vault knows the vault password and could rewrite the state, so grants and
contents are signed with the members' own keys. The statements and rules are in
[FORMAT.md](FORMAT.md#signatures); in short:

- **Grants** carry the signature of their granter. A grant is valid when the granter is the owner or
  holds `admin` through valid grants above it or on the same node (a grant never justifies itself, so
  two members cannot make each other admin). Folder rights are computed from the root down; inherited
  key slots carry no signature and count only while the folder grants back them. Grants that are not
  valid are ignored, and the slots they would back get no new file key on the next write.
- **Creating** something does not make its creator its admin. New nodes get an id derived from their
  creator and a creator grant, but that grant is worth only the delete right: a member with the create
  right could otherwise rewrite an existing folder as one they created and become its admin, and that
  cannot be told apart from a real creation.
- **Content** carries a statement signed by its writer: node id, size, time, writer and the fingerprint
  of the object file. It is valid while the writer may write the file, or when an admin or the owner
  confirmed it. A member who may only read knows the file key and could encrypt other content under
  it; that content is refused (no valid signature), and a replaced object fails the fingerprint check.
  Versions keep the statement they had and are judged the same way.
- **Changes of rights keep what was valid.** When a grant is revoked or narrowed, or a subtree is moved,
  the acting admin signs again the grants that lost their justification (an admin who leaves does not
  take everyone they invited with them) and confirms content whose writer may no longer write it. A
  copy carries only grants that are valid on the source, and only content that is.
- **Enforcement** is on for vaults created with 0.12. Older vaults switch once with `sign-permissions`:
  the owner signs every grant and confirms every content as it is then. The anchor next to each key pins
  the switch, so turning the checks off again is reported like a rollback. Unverified content is handed
  out only on explicit request (`--allow-unverified`, or after a prompt in the GUI); an admin can
  confirm it (`confirm`).
- Signature checks are cached per process by signer, statement and signature, and the valid rights of
  each folder per operation, so listing a large folder does not verify the same signature twice.

## Integrity, freshness & anti-rollback

Three complementary layers, all opt-in-by-presence so older vaults keep loading:

1. **AEAD + metadata MAC** - every record is authenticated; the metadata carries an HMAC over its
   canonical form (keyed by the vault key), and the confidential fields are encrypted inside it.
   Detects content tampering and wrong passwords.
2. **Freshness manifest** - `vault.json` stores a digest of the encrypted `index` and of every
   segment. On load, a file whose digest is missing or mismatched is rejected. Detects rolling an
   individual file/segment back to an older valid version.
3. **Portable anti-rollback anchor** - a tiny MAC-protected record (vault id + generation + journal
   head + owner id) stored **next to the private key** (`*.anchors.json`), which travels with the user
   rather than the vault folder. On open, a generation that regressed below the anchored value is a
   confirmed full-snapshot rollback. Trust-on-first-use and best-effort: a missing anchor is simply
   established; only a verified regression blocks the open.
   - Every operation that opens the vault checks it, password rotation and `verify --repair`
     included, so neither can work on (or delete objects of) a rolled-back state.
   - An anchor only moves forward: recording an older state, a fork or another owner needs
     `reset-anchor`. The file is updated under a lock file, so two vaults sharing one key folder do not
     lose each other's entries; an unreadable anchor file is kept aside, not overwritten.
   - Anchor v3 entries are keyed by a random anchor secret in the encrypted metadata instead of the
     vault key, so a password rotation does not invalidate the anchors of the other members.
   - A restore starts a new **line of states** (lineage) with its own anchor entry, so a restored
     copy and the original can both stay in use. A member whose key saw a newer state of the original
     is told once that the copy is an older, restored state, and accepts it with `reset-anchor`.

## Crash safety

- **Atomic writes:** every file is written to a unique temp file, flushed to the physical medium
  (`FileStream.Flush(flushToDisk: true)`), then atomically renamed into place - so a crash or power
  loss never leaves a half-written file.
- **Shadow paging (layout 2):** state files are never overwritten. A mutation commits in this order:
  1. check the journal head against its anchor and sign the new entries (nothing written yet);
  2. write the changed index (if the user table changed) under a new name;
  3. write the changed segments under new names;
  4. append the journal entries (flushed to disk);
  5. **write `vault.json`** naming the new files, the journal's committed length and the chain
     anchor - the single commit point;
  6. delete the state files neither the new nor the previous metadata names, temp files of
     interrupted writes, and the file objects the **previous** commit stopped using;
  7. advance the anti-rollback anchor next to the key.

  The files of the state just replaced, and the objects this commit stopped using, stay until the
  next commit. A medium that loses the metadata write (a power cut without a file-system journal, a
  sync service that delivers files out of order) still finds every file the previous `vault.json`
  names. `verify --repair` removes them at once.

  A crash before step 5 leaves the previous state fully valid: the new files are unreferenced and the
  journal bytes past the committed length are ignored. A crash after step 5 leaves the new state. No
  crash can produce a manifest mismatch, so in layout 2 a mismatch is always reported as tampering or
  a damaged medium. The next commit collects whatever an interrupted one left behind.
- **`verify --repair`:** in layout 2 it loads and checks the committed state (a mismatch stays an
  error; nothing is re-blessed), then deletes unreferenced state files, temp files and file objects
  that no node references (for example the object of an import that crashed before its commit). For
  a layout-1 vault it keeps the old behavior: it re-blesses the on-disk state after a crash.
- **Moving to layout 2** happens on the first write of a layout-1 vault: every segment and the index
  are written under the new naming and the journal is copied into a new file, then the metadata
  commits all of it at once. A crash during the move leaves the layout-1 vault untouched.
- **Password rotation** checks the anti-rollback anchor, adds a signed `change-password` journal
  entry, writes the index, every segment (under new names) and the journal re-encrypted under the
  new key as new files, then commits the metadata with the new KDF. Until that write the old password
  works; afterwards the new one does. The old files are removed with the next commit. A rotation that
  v0.8 left interrupted (`.rotatebak/` with a marker) is still rolled back on the next open.

## Backups

`backup` copies the encrypted vault files into `<target>/TheVault-Backup/<vault id>/` and needs no
password: a backup is exactly as confidential as the vault. It is incremental: file contents are stored
once by their SHA-256 (`store/`), journals as growing copies (`journal/`), and each backup is a set file
(`sets/<time>.json`) that lists every vault file with its hash and is written last. The vault's read lock
is held while it copies, so the set is a consistent state. Files the previous backup saw unchanged are
taken over without being read again, and each backup also re-reads a share of the stored copies, so a
copy damaged on the backup medium is replaced within a few backups. Older sets are thinned out (all of
the last 7 days, then weekly for 4 weeks and monthly for 12 months; the newest is always kept).
`backup-verify` checks a set without the vault; `--deep` also restores it into a temporary folder and
verifies it. A restore goes into a new folder and starts a new line of states (see the anchor above).

## Concurrency

`VaultAccessCoordinator` provides, per vault path:

- an in-process async reader/writer gate (multiple concurrent readers, single writer), and
- a cross-process OS-level exclusive lock on a `.lock` file held by the active "resource owner".

So multiple in-process readers run concurrently, writers are serialized, and a second process
(e.g. the GUI while the CLI runs) blocks instead of corrupting shared state. A path's gate exists only
while someone holds or waits for it.

## Threat model & guarantees

**Protects against** an attacker with full read/write access to the vault folder while it is closed:

- **Confidentiality** - cannot read content, names, sizes, or structure without the vault password
  (and, for shared files, a private key).
- **Integrity/authenticity** - cannot modify any record undetected (AEAD + MAC + signatures).
- **Freshness** - cannot roll an individual file back to an older valid version (manifest), nor
  truncate/reorder the audit log (hash chain), nor restore the whole folder from an older snapshot
  (portable anchor next to the key).

**Documented residual risks / non-goals:**

- If the attacker obtains **both** the vault folder **and** the user's key+anchor and restores both
  consistently from an older point, that is indistinguishable from a legitimate restore (the anchor
  travels with the key by design).
- A live process holds derived keys in memory; protection assumes the host OS is trusted while the
  vault is open. (The GUI auto-lock disposes the session, which zeroes the cached vault key and
  releases the private key; the engine zeroes per-operation keys after use.)
- Files opened in external applications exist as decrypted copies in a folder of `%TEMP%` that only
  the current Windows user can access. The GUI wipes unchanged copies on lock and exit; changed ones
  stay until they are imported or deleted, and leftovers are reported at the next start.
- **Workspaces** are decrypted copies of whole folders, by design, for as long as they exist. They
  live in folders only the current Windows user can open, excluded from Windows Search indexing, and
  they stay on disk while the vault is locked (syncing pauses) and, if the user chooses so, after the
  app closes. Anyone who can act as that Windows user (or read the disk without Windows, unless it
  is encrypted with BitLocker or similar) can read them. Ending a workspace overwrites each file
  before deleting it; on SSDs and with file system snapshots or backups, old copies may survive.
  The sync itself cannot weaken the vault: every change goes through the normal permission checks,
  is guarded by the file's revision, and is signed in the journal like any other write. Files are
  only ever written inside the workspace folder: vault paths that are not plain names below the
  synced folder are skipped, and every local path is checked to stay inside it. Downloads are staged
  in `.thevault.tmp-pull` at the workspace root and moved in place only if the local file did not
  change meanwhile.
- Drag and drop and clipboard copies to Windows hand files over as virtual files: Windows asks for
  the content while it writes the destination file, and the content is decrypted straight into that
  transfer, never into a temporary file. What the destination program does with the copy is outside
  TheVault.
- The vault password is the root of trust: a weak password is the weakest link - use a strong one
  and a high Argon2 strength for sensitive vaults.
- Compression-before-encryption can leak information about plaintext via ciphertext length, so it is
  **off by default** and enabled per vault via `--compress` only when that trade-off is acceptable.

### Multi-user vaults: what is enforced against insiders

Every member of a shared vault knows the vault password. The vault password protects index, segments,
journal and metadata, so **every member can technically rewrite all metadata** (ACLs, rights, the
user table, node layout). The format therefore distinguishes:

- **Cryptographically enforced: reading file content.** A file can only be decrypted with a private
  key that holds a key slot for it. Holding the vault password is not enough.
- **Detected: key substitution.** A user id is the SHA-256 of the user's public key, and every stored
  key is checked against its id (user table, owner fields, journal signers). Swapping in another key
  to receive future wrapped file keys, or to forge journal signatures in someone else's name, makes
  the vault refuse to open.
- **Detected per user: owner replacement.** The anti-rollback anchor next to each user's key pins
  the vault owner's id. A replaced owner (who would receive a slot for every new file) is reported
  on that user's next open; re-trusting it is an explicit `reset-anchor`.
- **Not detected: rollback by a member.** The anchor guards against someone who can replace the
  vault folder but does not know the vault password. A member knows it, and with it the anchor
  secret: they can write metadata with any generation, so a rollback that a member prepares is not
  reliably detected.
- **Enforced by signatures: rights and contents** (vaults with signed rights). A forged grant is
  ignored by every client, so it neither appears as a right nor gets a file key; content slipped in by
  someone who may not write the file is refused. See *Signed rights and contents*. Turning the checks
  off is reported by the anchor of every member who has seen the vault with them.
- **Not prevented: destroying.** A member who edits the encrypted state directly can still delete
  nodes, drop grants or damage records. TheVault then refuses forged data rather than serving it, but
  only backups bring the lost state back.
- In vaults from before 0.12 that have not been switched with `sign-permissions`, rights other than
  read are checked by the honest client only. Such edits cannot grant read access to content a member
  could not already decrypt.

See the inline source comments in `Services/` and `Security/` for the precise rationale behind each
of these choices.
