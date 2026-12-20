# Features

A complete, categorized list of what TheVault does.

## Architecture
- Three-layer .NET 10 solution with `TheVault` (core engine and CLI), `TheVault.Api` (client and toolkit), and `TheVault.Wpf` (Windows desktop application)
- Clean separation: the GUI talks only through `IVaultClient` / `IVaultToolkit`, never directly to the engine
- Stateless service core - each operation opens, verifies, acts, and disposes; API clients and the REPL cache the derived vault key and loaded private key for their session (zeroed on dispose)

## Cryptography & key management
- AES-256-GCM-SIV for newly encrypted content, index, segments, journal, metadata, and key containers
- Argon2id password KDF (memory-hard, GPU-resistant) with selectable strength: Standard (64 MiB), High (256 MiB), Paranoid (1 GiB); PBKDF2 kept only for reading legacy containers
- HKDF sub-key derivation (segment key, journal key, MAC key, anchor key) from one master key
- RSA-3072 + OAEP-SHA256 per-file key wrapping; RSA-PSS signatures for the audit journal
- Per-file random content keys, wrapped individually for each authorized user; a fresh file key on every write
- User ids bound to their public keys (SHA-256), owner key pinned in the anti-rollback anchor
- Bounded KDF parameters (no resource exhaustion from a manipulated `vault.json`)
- AAD (additional authenticated data) binding everywhere (index/segment/journal/object/metadata bound to vault id and path)
- Encrypted, password-protected private-key containers; refuses raw unencrypted PEM keys by default
- Optional external-key storage on removable drives (`\VAULT_KEYS\<name>`)
- Disciplined key zeroing after use; hidden (non-echoing) password prompts on the CLI, with confirmation for new passwords

## Virtual file system & operations
- Encrypted virtual filesystem with directories and files, independent of the host paths
- Operations: init, mkdir, import (file/folder, recursive), write (text/bytes/from file), cat/read, export, copy, move/rename, delete, list, tree
- Batch import/export with parallel processing and progress reporting
- Path normalization with traversal protection (`..`/`.` resolution); platform-independent name rules for new entries
- Byte-for-byte fidelity: any file (ANSI, UTF-16, binary, all 0x00-0xFF) round-trips unchanged through import/export
- File versions: every save keeps the previous content (one per user per interval, last 10 by default); open, export, restore or delete earlier versions
- Trash: deleted files and folders are kept 30 days by default with their versions; restore in place or elsewhere, purge, empty (owner); permanent delete on request
- Owner-signed retention policy (versions per file, version interval, trash days)

## Access control / multi-user
- Public-key-based sharing: grant rights to other users by their public key
- Granular rights: read, write, create, delete, list, admin, owner
- Directory ACLs with inheritance to descendant files
- Access follows the location: moves apply the target's inherited rights, copies get a fresh key and the target's rights
- Revoke on files and folders (owner protected); later versions use new file keys, earlier versions lose the revoked user's slots
- Earlier versions are readable only by users who could read them then and can read the file now
- Owner has implicit full access; rights checked on every operation
- Signed rights: every grant is signed by its granter and counts only if the granter may give it; forged grants are ignored and get no file keys (new vaults; older ones switch with `sign-permissions`)
- Signed contents: the writer signs the SHA-256 fingerprint of each object; content without a valid signature (e.g. slipped in by a reader under the file key) is refused unless explicitly allowed; admins can `confirm` content
- Revoking or narrowing a right keeps what the user signed valid (the acting admin signs it again)

## Integrity & anti-tampering
- Append-only encrypted audit journal (JSONL), each entry RSA-PSS signed by its actor
- Hash-chained journal with a MAC-protected anchor -> detects reordering, truncation, duplication
- Freshness manifest: per-file digests in MAC-protected metadata -> detects rollback of an individual file/segment
- Portable anti-rollback anchor stored next to the key -> detects full-snapshot rollback (trust-on-first-use, best-effort)
- MAC-authenticated, encrypted confidential metadata (owner, name, counters, anchors)
- On-demand `verify` command; full per-segment freshness sweep; structured verification report in the API
- Journal view (CLI `log`, API, GUI) with filters, per-entry signature status, chain status and CSV export
- Object format v4: chunk index, count, compression and length bound into the AAD; exact chunk and file lengths enforced on read
- Object format v5: sizes hidden by Padmé padding (only the size class is visible); `upgrade-objects` rewrites older objects
- Object fingerprints checked on every read; the anchor also pins that a vault enforces signatures

## Crash safety & recovery
- Shadow paging (layout 2): state files are never overwritten; `vault.json` is the single commit point, so a crash leaves the old or the new state, never a mix
- Atomic file writes (temp-file + atomic rename) with flush-to-disk before rename (power-loss hardened)
- Journal appends flushed to disk; records of an interrupted write are discarded on the next write
- Atomic vault-password rotation (new files under the new key, one metadata commit)
- `verify --repair` removes leftovers of interrupted operations (layout 2) or rebuilds the manifest of a v0.8 vault after a crash
- Every command takes the vault lock, readers included
- GUI offers guided repair / re-trust flows when opening a restored v0.8 vault, and reports damage for v0.9 vaults

## Maintenance
- Rename vault; rotate vault password (rewrites index, segments, journal atomically); rotate key-file password
- Automatic move of v0.8 vaults to layout 2 on their first write
- Reset anti-rollback anchor (re-trust an intentionally restored snapshot)
- Key tools: generate key, protect (wrap) an existing key, export public key

## Storage & performance
- Segmented, lazily-loaded node index - only touched directories are decrypted, only segments whose content changed are rewritten
- Journal head checked in constant time on every write (full chain check in `verify`)
- One Argon2id derivation per API/GUI session instead of per call
- Maintained node-count (baseline + delta) so summary screens never load all segments
- Optional LZMA2 content compression (lossless, length-verified), auto-skipped for already-compressed file types
- Chunked, streamed object storage with truncation-resistant chunk binding and hardened length validation
- In-process reader/writer lock + cross-process OS file lock (safe concurrent GUI/CLI access)
- Faster vault opening (reuses already-loaded session metadata, parallel independent root reads)

## CLI / REPL
- Full command-line interface for every operation
- Interactive REPL shell (`repl`/`shell`) with cd/ls/tree/cat/import/export/write/grant/revoke, scripting via `--script`
- Hidden password entry; scriptable via explicit options

## GUI (WPF desktop)
- Explorer-style window with folder tree + file list, breadcrumb, drag-and-drop import/export/move
- Light and dark theme (or following Windows), switched live
- Drag files and folders onto Explorer or the desktop, or copy them with Ctrl+C for Ctrl+V in Explorer: handed over as virtual files and decrypted straight into the transfer, without temporary plaintext copies
- Workspaces: a vault folder with all subfolders as a real folder for Visual Studio, VS Code or any other program (chosen freely), synced both ways automatically (conflict copies, rename detection, read-only files without write access, mass-delete guard, pause on lock, resume on reopen)
- Versions dialog (open read-only, export, restore, delete), trash dialog with status-bar button, Shift+Del for permanent delete, retention settings for the owner
- Journal dialog with filters, signature and chain status, CSV export
- Create-new-vault dialog (all options) and open-existing-vault dialog, both launched from the main window (no startup wizard)
- Recent-vaults list, vault settings, and app-wide settings for language, icons, verify-on-open, and defaults
- Auto-lock with password re-entry; session info panel
- Temporary copies for external apps: unchanged ones are wiped on lock, changed ones are offered for re-import after unlock, leftovers of earlier runs are reported at start
- Security warnings from the engine shown once per session
- Progress indicators with elapsed and estimated remaining time, plus cancellation for supported operations
- Node properties & permissions management (grant and revoke), user list, key-tool dialogs
- Per-operation progress for long imports/exports

## Built-in text editor
- Edits text files directly in the vault, with one multi-tab editor per vault session
- Detects and preserves the original encoding (BOM-based UTF-8/16/32, UTF-8 heuristic, ANSI/system code page) and original line endings (CRLF/LF/CR)
- Tools offers encoding, line endings, indentation, and syntax highlighting
- Save All and conflict checks protect concurrent vault edits
- Binary files detected and shown read-only to prevent corruption

## Quality / build
- xUnit test suite: crypto round-trips, journal tampering/truncation, freshness rollback + repair, anti-rollback anchor, rotation recovery, byte-fidelity, encoding detection, node-count, atomic-file, simulated crashes at every commit step, v0.8 fixture migration, permission moves and revoke, session key cache
- Warning-free build across the whole solution
- Offscreen layout-audit tooling used to verify dialogs render without truncation/overlap (DPI-robust AutoSize layouts)

---

See the [README](../README.md) for an overview and the [`docs/`](.) folder for detailed guides.
