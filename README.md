# TheVault

**TheVault** is an end-to-end encrypted, virtual file system with a built-in audit trail,
multi-user access control, tamper- and rollback-detection, a command-line interface, a
programmatic API, and a Windows desktop GUI.

Files you put into a vault are stored as opaque, authenticated ciphertext inside an ordinary
folder on disk. Nobody can read, list, or silently modify their contents without the vault
password (and, for shared files, the matching private key) - and any offline tampering,
truncation, or rollback of the vault is **detected** the next time it is opened.

> Built on **.NET 10**. The core engine and CLI are cross-platform; the GUI targets Windows.

---

## What TheVault is

At its heart, TheVault is a **virtual file system (VFS)** that lives inside a single folder:

- You see normal directories and files (`/root/docs/report.txt`).
- On disk, that maps to an **encrypted index**, **encrypted per-directory segments**, and
  **encrypted content objects** - none of which reveal names, sizes, or structure in the clear.
- Every file is encrypted with its **own random key**, which is itself **RSA-wrapped** for each
  user who is allowed to read it. Sharing a file means handing its key to another public key -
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

- **Strong cryptography** - AES-256-GCM content encryption, Argon2id password hashing
  (memory-hard, with Standard / High / Paranoid strength), RSA-3072 per-file key wrapping,
  HKDF sub-keys, and password-protected private-key containers.
- **Virtual file system** - create folders, import/write/read/export files, copy, move/rename,
  delete, list, and print a tree. Binary and any text encoding round-trip **byte-for-byte**.
- **Multi-user access control** - grant fine-grained rights (read, write, create, delete, list,
  admin, owner) to other people by their public key, with directory ACL inheritance.
- **Integrity & anti-tampering** - a signed, hash-chained journal, a freshness manifest, and a
  portable anti-rollback anchor detect tampering, truncation, reordering, and snapshot rollback.
- **Crash safety** - atomic writes with flush-to-disk, crash-safe password rotation, and a
  `verify --repair` recovery path.
- **Three ways to use it** - a full **CLI** (plus an interactive REPL), a **programmatic API**,
  and an **Explorer-style GUI** with drag-and-drop, auto-lock, and a Notepad-style text editor
  that detects and preserves file encodings.

---

## Quick start

### GUI (Windows)

```powershell
dotnet run --project TheVault.WinForms
```

Then use **New Vault...** to create a vault (folder, password, options) or **Open Vault...** to open
an existing one. See the [GUI guide](docs/GUI.md).

### CLI

```powershell
# Create a new vault (you will be prompted for the password if you omit --pass)
dotnet run --project TheVault -- init --path C:\MyVault --pass "correct horse battery staple"

# Put a file in, list it, read it back
dotnet run --project TheVault -- import --path C:\MyVault --pass "..." --src .\notes.txt --vpath /root/notes.txt
dotnet run --project TheVault -- ls     --path C:\MyVault --pass "..." --vpath /root
dotnet run --project TheVault -- cat    --path C:\MyVault --pass "..." --vpath /root/notes.txt

# Verify integrity at any time
dotnet run --project TheVault -- verify --path C:\MyVault --pass "..."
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

---

## Building & testing

```powershell
dotnet build TheVault.slnx -c Release      # build everything
dotnet test  TheVault.Tests                # run the automated test suite
```

The solution contains:

- `TheVault` - the core engine and CLI (`net10.0`)
- `TheVault.Api` - the programmatic client/toolkit (`net10.0`)
- `TheVault.WinForms` - the desktop GUI (`net10.0-windows`)
- `TheVault.Tests` - the xUnit test suite

---

## Security at a glance

- The **vault password** derives the vault key (Argon2id). It protects the index, segments,
  journal, and metadata.
- **File content** is protected by per-file random keys, RSA-wrapped for each authorized user, so
  sharing never reveals the vault password.
- **Integrity** is enforced by AES-GCM authentication tags everywhere, a MAC over the metadata, a
  signed hash-chained journal, a per-file freshness manifest, and a portable anti-rollback anchor.
- **Best practice:** keep a backup of the **private key container** (`keys/owner.key.json`) and its
  password - without the key you cannot decrypt shared files; without the password you cannot open
  the vault. Losing them is unrecoverable by design.

See [Architecture & core](docs/ARCHITECTURE.md#threat-model--guarantees) for the full threat model
and the documented residual risks.
