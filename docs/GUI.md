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
  to the next operation. Multiple files can run side by side, and a large file can use multiple
  workers for its 4 MiB chunks.
- Use the breadcrumb or **Alt+Left**, **Alt+Right**, and **Alt+Up** to navigate. Drop files or
  folders from Windows into the listing to import them. Drag entries within the vault to copy
  them. Hold **Shift** to move entries when your permissions allow it.

The WPF Explorer and its dialogs use the selected display language. Standard Windows file and
folder pickers and **Open with…** use the Windows display language.

**Vault → Vault settings** offers password changes and integrity tools. Repairing the
integrity manifest and resetting the rollback anchor are separate actions with their own
confirmation prompts.

**Vault → Vault settings → Security** shows the idle and maximum duration for the WPF session.
The defaults are five minutes idle and fifteen minutes total. The vault owner can change both
limits for a vault with a chained journal by authenticating again. Applying the change locks the
current session. Windows session lock and suspend also lock the vault. When the built-in editor
closes on a lock, unsaved edits are discarded and TheVault clears the plaintext buffers it owns.
Locking also discards the cached vault key and releases the private key, so unlocking asks for the
password again. Within a session TheVault derives the key only once, which keeps browsing fast.

Security warnings from the vault engine, such as an anti-rollback anchor that could not be verified,
appear as a message once per session after the current operation finishes.

---

## Creating and opening vaults

**New vault…** creates a vault and opens it. The dialog offers a vault name, password, key path,
crypto profile, security level, and optional compression. **Open vault…** can also use the key
path from a recent vault. Use **Ctrl+N** for a new vault and **Ctrl+O** to open one.

When external-key lookup is enabled and the key file field is empty, TheVault searches under
`VAULT_KEYS\<vault name>` on every drive except the system drive and prefers `owner.key.json`
there. Without a name match, it selects an external key only if the search finds a single key
container; otherwise it uses the default key path. A key file you enter always takes precedence, so
another user can open the vault with their own key while the option is on. A remembered key in a
`VAULT_KEYS` folder is found again when its drive letter changes. If the key password does not fit,
the message names the key file that was tried.

When opening a vault that was last written by TheVault 0.8 or earlier, TheVault can offer to rebuild
a freshness manifest after an interrupted write. Vaults written by 0.9 cannot be left inconsistent by a
crash: if their state does not match the manifest, TheVault reports tampering or a storage fault and
does not offer a repair; restore the vault folder from a backup. TheVault can also reset the rollback
anchor after an intentional restore or owner change. Read the prompt and proceed with an anchor reset
only when you trust the vault as it is now.

## Editing text and opening files externally

**Edit text** opens the built-in editor. Each vault session has one editor window, and opening an
already open file focuses its tab. A blue dot marks unsaved changes. Use **Ctrl+S** to save the
active tab and **Ctrl+Shift+S** to save all changed tabs. TheVault asks for a vault path when saving
a new tab for the first time.

The editor detects text encoding and line endings. Use **Tools** to change them or configure
indentation and syntax highlighting. Use **Ctrl+F**, **Ctrl+H**, and **Ctrl+G** to find text, replace
it, or go to a line. Binary files are read-only in the editor.

**Open** and **Open with…** hand a secured temporary copy to a Windows application. TheVault can
import changes while the originating vault session is active. Use **Export** when you need an
exact copy of a file.

When the session locks, TheVault overwrites and deletes temporary copies that were not changed.
Changed copies stay, and after unlocking the same vault with the same key TheVault offers to import
them. Copies that an application still holds open are checked again on the next lock; on exit they
stay in place. When
TheVault starts and finds decrypted copies left by an earlier run (for example after a crash), it
lists them and offers to open their folder, delete them securely, or decide later.

## Sharing, keys, and application information

- **Properties → Permissions** lets you grant path access to another public key. Folder grants
  inherit to their contents. Select a direct grant and choose **Revoke access** to take it back;
  inherited access is revoked on the folder it comes from. Moving an item applies the permissions of
  its new folder. **Vault → Users** lists the vault’s users.
- The **Vault** tab offers key generation, key protection, and public-key export. Generate a key
  with the same crypto profile as the vault you want to share.
- **Verify integrity** on the **Vault** tab checks journal and freshness records and referenced
  file objects. It authenticates readable files and reports presence-only checks for restricted files.
- Select the **ⓘ** icon in the quick access toolbar to see the TheVault version and author details.

---

See the **[Tutorial](TUTORIAL.md)** for the same workflows step by step, and
**[Architecture & core](ARCHITECTURE.md)** for what happens under the hood.
