![thevault_logo](https://github.com/BlackFoX1991/TheVault/blob/9fb619832b036036aba257e9d4ae703014cd2a1e/Assets/TheVault_Logo.png)

# TheVault

**TheVault** is an end-to-end encrypted, virtual file system with a built-in audit trail,
multi-user access control, tamper- and rollback-detection, a command-line interface, a
programmatic API, and a Windows desktop GUI.

Files you put into a vault are stored as opaque, authenticated ciphertext inside an ordinary
folder on disk. Nobody can read, list, or silently modify their contents without the vault
password (and, for shared files, the matching private key). Opening checks the metadata, index
and rollback anchor. Use `verify` to check all segments, the journal, and referenced file objects.

> Built on **.NET 10**. The core engine and CLI are cross-platform; the GUI targets Windows.

---

## What TheVault is

At its heart, TheVault is a **virtual file system (VFS)** that lives inside a single folder:

- You see normal directories and files (`/root/docs/report.txt`).
- On disk, that maps to an **encrypted index**, **encrypted per-directory segments**, and
  **encrypted content objects** - none of which reveal names, sizes, or structure in the clear.
- Every file is encrypted with its **own random key**, wrapped for each user who is allowed to
  read it using the vault's crypto profile. Sharing a file means handing its key to another public key -
  the vault password is never shared.
- Every state-changing operation is recorded in a **signed, hash-chained audit journal**.

It is designed for people who want the convenience of a file explorer with the guarantees of a
cryptographic container: **confidentiality, integrity, authenticity, and freshness.**

### Why not just a ZIP with a password, or full-disk encryption?

| Concern | Password ZIP | Full-disk encryption | **TheVault** |
|---|---|---|---|
| Confidentiality of content | Yes | Yes (at rest) | Yes |
| Hides names / structure | Partial (often leaks) | Yes | Yes |
| Per-file keys & multi-user sharing | No | No | Yes |
| Tamper / truncation detection | No | No | Yes |
| Rollback / "old copy restored" detection | No | No | Yes |
| Signed audit trail of every change | No | No | Yes |
| Crash-safe atomic writes | No | n/a | Yes |

---

## Key features

- **Strong cryptography** - AES-256-GCM-SIV content encryption, Argon2id password hashing
  (memory-hard, with Standard / High / Paranoid strength) and password-protected key containers.
  Choose **RSA** or **Post-quantum** (ML-KEM-768 for key wrapping and ML-DSA-65 for audit signatures)
  when you create a vault or a key.
  Existing AES-256-GCM vaults remain readable. Writes use GCM-SIV and update the vault format.
- **Virtual file system** - create folders, import/write/read/export files, copy, move/rename,
  delete, list, and print a tree. Binary and any text encoding round-trip **byte-for-byte**.
- **Multi-user access control** - grant and revoke fine-grained rights (read, write, create,
  delete, list, admin, owner) to other people by their public key, with directory ACL inheritance.
  Access follows the location when items are moved or copied. Rights and file contents are
  **signed**, so members who share the vault password cannot forge grants or slip in content.
- **Versions & trash** - saving keeps earlier versions of a file, deleting goes to a trash for 30
  days; restore either in the GUI, CLI or API. Old versions follow access: whoever loses access to a
  file loses its old versions too.
- **Integrity & anti-tampering** - a signed, hash-chained journal, a freshness manifest, and a
  portable anti-rollback anchor detect tampering, truncation, reordering, and snapshot rollback.
  The journal can be browsed, filtered and exported as CSV.
- **Crash safety** - shadow paging: state files are never overwritten and one metadata write
  commits each change, so a crash leaves the old or the new state. Password rotation is atomic too.
  Vaults from v0.8 are moved to the new layout on their first write.
- **Three ways to use it** - a full **CLI** (plus an interactive REPL), a **programmatic API**,
  and an **Explorer-style GUI** with drag-and-drop, auto-lock, light and dark theme, and a
  Notepad-style text editor that detects and preserves file encodings.
- **Work with your tools** - drag files out to Explorer or copy them with Ctrl+C/Ctrl+V without a
  temporary plaintext copy, or open a folder as a **workspace**: a real folder for Visual Studio,
  VS Code or any program, synced back into the vault automatically.

---

## Quick start

### GUI (Windows)

```powershell
TheVault.Wpf
```

Use **File → New vault…** to create a vault or **File → Open vault…** to open an existing
one (the interface is English by default; German and Russian are available in the settings). See
the [GUI guide](docs/GUI.md).

### CLI

```powershell
# Create a new vault (you will be prompted for the password if you omit --pass)
TheVault init --path C:\MyVault --pass "correct horse battery staple"

# Create a separate vault with the Post-quantum profile
TheVault init --path C:\MyQuantumVault --profile post-quantum

# Put a file in, list it, read it back
TheVault import --path C:\MyVault --pass "..." --src .\notes.txt --vpath /root/notes.txt
TheVault ls     --path C:\MyVault --pass "..." --vpath /root
TheVault cat    --path C:\MyVault --pass "..." --vpath /root/notes.txt

# Verify integrity at any time
TheVault verify --path C:\MyVault --pass "..."
```

See the [CLI reference](docs/CLI.md) for every command and option.

---

## Documentation

| Document | What's inside |
|---|---|
| **[Features](docs/FEATURES.md)** | The complete, categorized feature list. |
| **[Tutorial](docs/TUTORIAL.md)** | A guided, end-to-end walkthrough (create a vault, store files, share with a second user, verify) - start here. |
| **[CLI reference](docs/CLI.md)** | Every command, every option, with examples and the interactive REPL. |
| **[API reference](docs/API.md)** | The `TheVault.Api` toolkit/client for embedding the vault in your own .NET app. |
| **[Architecture & core](docs/ARCHITECTURE.md)** | How it works internally: on-disk layout, crypto, the integrity/rollback model, and crash safety. |
| **[GUI guide](docs/GUI.md)** | Using the Windows desktop application. |
| **[Vault format](docs/FORMAT.md)** | What is on disk, precisely enough to review it or read a vault without TheVault. |
| **[Security](SECURITY.md)** | What TheVault protects against, its limits, and how to report a vulnerability. |

---

## Building & testing

```powershell
dotnet build TheVault.slnx -c Release      # build everything
dotnet test  TheVault.Tests                # run the automated test suite
```

The solution contains:

- `TheVault` - the core engine and CLI (`net10.0`)
- `TheVault.Api` - the programmatic client/toolkit (`net10.0`)
- `TheVault.Wpf` - the Windows desktop GUI (`net10.0-windows`)
- `TheVault.Tests` - the xUnit test suite

---

## Security at a glance

- The **vault password** derives the vault key (Argon2id). It protects the index, segments,
  journal, and metadata.
- **File content** is protected by per-file random keys, wrapped for each authorized user, so
  sharing never reveals the vault password.
- **Integrity** is enforced by authenticated encryption, a MAC over the metadata, a
  signed hash-chained journal, a per-file freshness manifest, and a portable anti-rollback anchor.
- **Insiders:** every member knows the vault password, so grants and contents are signed with the
  members' own keys; forged ones are ignored or refused.
- **Best practice:** keep a backup of the **private key container** (`keys/owner.key.json`) and its
  password - without the key you cannot decrypt shared files; without the password you cannot open
  the vault. Losing them is unrecoverable by design.

See [SECURITY.md](SECURITY.md) for what TheVault protects against, what it does not, and how to report
a vulnerability, [Architecture & core](docs/ARCHITECTURE.md#threat-model--guarantees) for the details,
and [FORMAT.md](docs/FORMAT.md) for the on-disk format.
