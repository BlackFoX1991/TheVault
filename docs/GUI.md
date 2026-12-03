# GUI guide (Windows desktop)

The desktop application is an Explorer-style front end for everything the engine can do. It targets
Windows (`net10.0-windows`).

```powershell
TheVault.GUI
```

The app starts with **no vault open**. Create or open one from the main window.

---

## Creating and opening vaults

The **Session** menu (and the toolbar) offer:

- **New Vault...** (`Ctrl+N`) - opens the *New Vault* dialog with all creation options:
  - Vault folder (Browse / Recent), optional vault name
  - Vault password, optional key file (Browse) and key password
  - **Security level** - Standard (Argon2id 64 MiB), High (256 MiB), or Paranoid (1 GiB)
  - Store/find private key on external drives (`\VAULT_KEYS\<name>`)
  - Compress file contents before encryption
  - Overwrite existing vault metadata (force re-init)
  - Crypto profile (RSA or Post-quantum with ML-KEM-768 and ML-DSA-65)
  - Show passwords
  The vault is created and opened in one step.
- **Open Vault...** (`Ctrl+O`) - opens the *Open Vault* dialog: folder (Browse / Recent), vault
  password, optional key file and key password, external-key lookup, show passwords. Includes guided
  recovery (see below).
- **Recent Vaults** - re-open a previously used vault (opens the same Open dialog, pre-filled).

If the external-key lookup by vault name finds no key, it selects a key container only when
exactly one is found across the searched drives. With multiple containers, the configured or
default key is used.

When no vault is open, only New / Open / Recent and the application settings are available;
everything else is disabled.

### Recovery while opening

If a vault fails to open because of an integrity issue, the GUI offers a guided fix instead of
sending you to the CLI:

- **Freshness-manifest mismatch** (typically after a crash) -> offer to rebuild the manifest and
  retry.
- **Possible rollback detected** (the folder looks older than what the key last recorded) -> offer to
  re-trust the current state, with a clear warning to decline if tampering is possible.

---

## The main window

Once a vault is open you get a two-pane explorer:

- **Folder tree** (left) - the virtual directory structure.
- **File list** (right) - the contents of the selected folder (name, type, size, modified, access).
- **Breadcrumb / Up** - navigate the current path.
- **Title bar** - shows the vault path and the current virtual location.

### Working with items

Via the toolbar, the **Vault** menu, or right-click context menus:

- **New Folder**, **New Text File**, **Import File(s)**, **Import Folder**
- **Open** (opens a file with its associated external app via a secured temporary copy)
- **Open with …** (chooses an app and watches the temporary copy for a save)
- **Edit Text** (the built-in editor - see below)
- **Export**, **Copy**, **Move**, **Rename**, **Delete**
- **Properties** - node details and permissions

**Drag-and-drop** is supported: drop files/folders from Windows Explorer to import them; drag items
within the vault to move/copy them.

Actions are enabled/disabled based on your **permissions** on the selected path.
External edits can be imported back while the original vault session is active. If the session
has changed, the dialog gives you the path to the modified temporary copy.

---

## The text editor

Editing a text file in-place (without exporting) opens a Notepad-style editor:

- It **detects and preserves the original encoding** - UTF-8 (with/without BOM), UTF-16 LE/BE,
  UTF-32 LE/BE, or the system ANSI code page - and the original line endings (CRLF/LF/CR).
- The **status bar** shows the detected encoding and line ending.
- **Click the status bar** to change the save encoding from a menu of common encodings plus the full
  installed code-page catalogue.
- **Binary files** are detected and shown read-only so they can't be corrupted; use **Export** to
  save their exact bytes.

For guaranteed byte-exact fidelity of arbitrary files, prefer **Import/Export** over editing.

---

## Sharing & users

- **Properties -> Permissions** (or the grant action) lets you grant rights on a path to another
  public key, with a friendly name. Granting on a folder inherits to its contents.
- **Session -> Users** lists everyone known to the vault.

## Key tools

**Session -> Key Tools** provides:

- **Generate Key** creates a key container for either profile and offers a key-size choice for RSA.
  Generate a key with the same profile as the vault you want to share.
- **Protect Key** - wrap an existing raw private key into an encrypted container.
- **Export Public Key** - export a `.pub.pem` to share for granting.

## Maintenance & integrity

- **Session -> Verify Integrity** checks the journal, freshness manifest, and referenced file
  objects. It authenticates readable files and reports presence-only checks for restricted
  files. Reading the contents can take time on large vaults.
- **Session -> Vault Settings** - rename the vault, change the vault password, change the key
  password, verify, and repair.
- **Session -> Application Settings** - window-layout memory, verify-on-open, auto-lock timeout, and
  defaults for new vaults; manage the recent-vaults list.

## Auto-lock

If configured (Application Settings -> auto-lock minutes), the session locks after inactivity and
requires the vault password to unlock. Choosing not to unlock closes the app.

## Progress

Long operations (imports, exports, password rotation, verify) show a progress dialog with status,
current item, elapsed and estimated-remaining time, and support cancellation.

---

See the **[Tutorial](TUTORIAL.md)** for the same workflows step by step, and
**[Architecture & core](ARCHITECTURE.md)** for what happens under the hood.
