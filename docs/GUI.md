# GUI guide (Windows desktop)

The WPF desktop application provides an Explorer-style view for TheVault on Windows
(`net10.0-windows`).

```powershell
TheVault.Wpf
```

The app starts with **no vault open**. Choose **Open vault…** or **New vault…** on the start screen
or in **File**. To change the display language, open **File → Settings… → General**. English
(United States) is the default. **Apply** switches the interface immediately and saves the choice
for future launches. German (Germany) and Russian (Russia) are also available.

- Use **Home** to organize files, import or export data, and access item properties.
- Use **Vault** to check integrity, lock the session, manage permissions, or work with keys.
  The **Vault and security** panel shows the active crypto profile and the latest integrity check.
- Use **View** or the controls above the file list to switch between details, list, and tiles.
  The search box filters the current listing as you type. Press **Enter** to search accessible
  subfolders. **Ctrl+F** focuses the box.
- Use **Open file** or the right-click menu to open a file externally or edit text in place.
- The file area's context menu follows the clicked item or the selected group. Right-click empty
  space for folder actions such as creating, importing, or pasting. **Shift+F10** opens the menu
  from the keyboard. In the file list, **Enter** opens the selected item and **Alt+Enter** shows its
  properties.
- Right-click a folder in the tree to open it, inspect permissions, or import and paste into that
  folder if you have write access. Click the **Folders** or **Vault and security** header to fold
  away that panel.
- The status bar shows elapsed time while files are encrypted or decrypted, and reports how long
  the last file operation took. Imports and exports with measurable byte progress also show a
  remaining-time estimate once enough progress has been made.
- **File → Settings… → General → Parallel file workers** controls the load during import, export,
  copy, and file integrity checks. **Automatic** uses up to four workers based on the available logical processors. Choose
  **1** to process files and chunks serially or choose **2–8** to raise the limit. The setting applies
  to the next operation and is shared with the classic Explorer. Multiple files can run side by side,
  and a large file can use multiple workers for its 4 MiB chunks.
- Use the breadcrumb or **Alt+Left**, **Alt+Right**, and **Alt+Up** to navigate. Drop files or
  folders from Windows into the listing to import them. Drag entries within the vault to copy
  them. Hold **Shift** to move entries when your permissions allow it.

The WPF Explorer and its dialogs use the selected display language. Standard Windows file and
folder pickers and **Open with…** use the Windows display language. **File → Open classic
Explorer** opens the original interface.

**Vault → Vault settings** offers password changes and integrity tools. Repairing the
integrity manifest and resetting the rollback anchor are separate actions with their own
confirmation prompts.

**Vault → Vault settings → Security** shows the idle and maximum duration for the WPF session.
The defaults are five minutes idle and fifteen minutes total. The vault owner can change both
limits for a vault with a chained journal by authenticating again. Applying the change locks the
current session. Windows session lock and suspend also lock the vault. When the built-in editor
closes on a lock, unsaved edits are discarded and TheVault clears the plaintext buffers it owns.

---

## Classic Explorer

### Creating and opening vaults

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
