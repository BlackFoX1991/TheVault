# Features

A complete, categorized list of what TheVault does.

## Architecture
- Three-layer .NET 10 solution: `TheVault` (core engine + CLI), `TheVault.Api` (programmatic client/toolkit facade), `TheVault.WinForms` (desktop GUI)
- Clean separation: the GUI talks only through `IVaultClient` / `IVaultToolkit`, never directly to the engine
- Stateless service core - each operation opens, verifies, acts, and disposes

## Cryptography & key management
- AES-256-GCM-SIV for newly encrypted content, index, segments, journal, metadata, and key containers
- Argon2id password KDF (memory-hard, GPU-resistant) with selectable strength: Standard (64 MiB), High (256 MiB), Paranoid (1 GiB); PBKDF2 kept only for reading legacy containers
- HKDF sub-key derivation (segment key, journal key, MAC key, anchor key) from one master key
- RSA-3072 + OAEP-SHA256 per-file key wrapping; RSA-PSS signatures for the audit journal
- Per-file random content keys, wrapped individually for each authorized user
- AAD (additional authenticated data) binding everywhere (index/segment/journal/object/metadata bound to vault id and path)
- Encrypted, password-protected private-key containers; refuses raw unencrypted PEM keys by default
- Optional external-key storage on removable drives (`\VAULT_KEYS\<name>`)
- Disciplined key zeroing after use; hidden (non-echoing) password prompts on the CLI, with confirmation for new passwords

## Virtual file system & operations
- Encrypted virtual filesystem with directories and files, independent of the host paths
- Operations: init, mkdir, import (file/folder, recursive), write (text/bytes/from file), cat/read, export, copy, move/rename, delete, list, tree
- Batch import/export with parallel processing and progress reporting
- Path normalization with traversal protection (`..`/`.` resolution, invalid-char rejection)
- Byte-for-byte fidelity: any file (ANSI, UTF-16, binary, all 0x00-0xFF) round-trips unchanged through import/export

## Access control / multi-user
- Public-key-based sharing: grant rights to other users by their public key
- Granular rights: read, write, create, delete, list, admin, owner
- Directory ACLs with inheritance to descendant files
- Owner has implicit full access; rights checked on every operation

## Integrity & anti-tampering
- Append-only encrypted audit journal (JSONL), each entry RSA-PSS signed by its actor
- Hash-chained journal with a MAC-protected anchor -> detects reordering, truncation, duplication
- Freshness manifest: per-file digests in MAC-protected metadata -> detects rollback of an individual file/segment
- Portable anti-rollback anchor stored next to the key -> detects full-snapshot rollback (trust-on-first-use, best-effort)
- MAC-authenticated, encrypted confidential metadata (owner, name, counters, anchors)
- On-demand `verify` command; full per-segment freshness sweep

## Crash safety & recovery
- Atomic file writes (temp-file + atomic rename) with flush-to-disk before rename (power-loss hardened)
- Crash-safe vault-password rotation (snapshot + marker + auto-rollback on next open)
- `verify --repair` rebuilds the freshness manifest after a crash
- GUI offers guided repair / re-trust flows when opening a damaged or restored vault

## Maintenance
- Rename vault; rotate vault password (re-encrypts index, segments, journal); rotate key-file password
- Reset anti-rollback anchor (re-trust an intentionally restored snapshot)
- Key tools: generate key, protect (wrap) an existing key, export public key

## Storage & performance
- Segmented, lazily-loaded node index - only touched directories are decrypted, only changed segments rewritten
- Maintained node-count (baseline + delta) so summary screens never load all segments
- Optional LZMA2 content compression (lossless, length-verified), auto-skipped for already-compressed file types
- Chunked, streamed object storage with truncation-resistant chunk binding and hardened length validation
- In-process reader/writer lock + cross-process OS file lock (safe concurrent GUI/CLI access)
- Faster vault opening (reuses already-loaded session metadata, parallel independent root reads)

## CLI / REPL
- Full command-line interface for every operation
- Interactive REPL shell (`repl`/`shell`) with cd/ls/tree/cat/import/export/write/grant, scripting via `--script`
- Hidden password entry; scriptable via explicit options

## GUI (WinForms desktop)
- Explorer-style window with folder tree + file list, breadcrumb, drag-and-drop import/export/move
- Create-new-vault dialog (all options) and open-existing-vault dialog, both launched from the main window (no startup wizard)
- Recent-vaults list, vault settings, app-wide settings (auto-lock, verify-on-open, defaults)
- Auto-lock with password re-entry; session info panel
- Progress dialog with status, current item, elapsed/remaining time, cancellation
- Node properties & permissions management, user list, key-tool dialogs
- Per-operation progress for long imports/exports

## Built-in text editor (Notepad-style)
- Edits text files in-vault without exporting; no tabs, just the essentials
- Detects and preserves the original encoding (BOM-based UTF-8/16/32, UTF-8 heuristic, ANSI/system code page) and original line endings (CRLF/LF/CR)
- Status bar shows the detected encoding in detail
- Click the status bar to manually change encoding from a menu of common encodings plus the full installed code-page catalogue
- Binary files detected and shown read-only to prevent corruption

## Quality / build
- xUnit test suite: crypto round-trips, journal tampering/truncation, freshness rollback + repair, anti-rollback anchor, rotation recovery, byte-fidelity, encoding detection, node-count, atomic-file
- Warning-free build across the whole solution
- Offscreen layout-audit tooling used to verify dialogs render without truncation/overlap (DPI-robust AutoSize layouts)

---

See the [README](../README.md) for an overview and the [`docs/`](.) folder for detailed guides.
