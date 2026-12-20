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

**File → Settings… → General → Theme** chooses **Light**, **Dark** or **Use Windows setting** (the
default, which follows the Windows app mode and its changes). **Apply** repaints all open windows,
including the text editor, whose syntax colors are lightened on the dark background.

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
- Drag files or folders from the listing onto Explorer, the desktop or another program that accepts
  files from Explorer (Outlook, for example) to export them. **Ctrl+C** in the vault and **Ctrl+V**
  in Explorer does the same. Windows asks for each file's content while it writes the copy, and
  TheVault decrypts straight into that transfer: no decrypted copy is written to a temporary folder.
  Folders keep their subfolders; files you may not read are left out. Programs that accept only
  real file paths (a browser upload, VS Code) cannot take vault files this way; use **Export** or a
  workspace there. Locking or closing the vault stops running transfers and takes vault files off the
  clipboard. **Ctrl+V** in the vault imports files copied in Explorer.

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

## Workspaces: working on a folder with other programs

A workspace turns a vault folder, with all its subfolders, into a real folder on disk so you can
work on it with Visual Studio, VS Code or any other program. Right-click a folder and choose **Open
as workspace…**, or use **Home → Workspace → Open as workspace**:

- **Folder on disk** defaults to `%LOCALAPPDATA%\TheVault\Workspaces\<vault>\<folder>`. TheVault
  creates it so that only your Windows account can open it and Windows Search does not index it. It
  warns if you choose a folder synced to OneDrive, a network share or a removable drive.
- **Do not sync** lists names that are neither decrypted nor sent back, one pattern per line:
  `bin/` is a folder named `bin` at any depth, `*` and `?` are wildcards. The defaults leave out
  build output and IDE folders (`.vs/`, `bin/`, `obj/`, `node_modules/`) and temporary files.
- **Then open with** offers VS Code and Visual Studio when installed (Visual Studio opens a solution
  it finds in the folder), Explorer, nothing, or **Other program…**, which asks for a program
  (`.exe`). The program you chose last appears in the list from then on; **Workspaces → Open with…**
  offers the same choices.

While the vault is open, TheVault watches the folder and syncs two seconds after the last change,
and once a minute to pick up changes made in the vault:

- Changed, new and deleted files and folders go to the vault in one batch. A file deleted here and
  created elsewhere with the same content is moved in the vault, so its direct grants stay.
- Changes in the vault (by you elsewhere or by other users) reach the folder.
- When a file changed on both sides, the vault version stays at its path and your version is kept
  beside it as `name (conflict <date> <time>).ext`, in the folder and in the vault. TheVault shows a
  message.
- Files you may not read stay out of the folder and are never deleted because they are missing.
  Files you may read but not change are read-only; a change to one is reported and not sent.
- If many files disappear at once (more than 20, and more than a quarter of the workspace),
  TheVault asks before deleting them in the vault: delete them there too, restore them locally, or
  decide later.

The status bar shows the workspace state; click it for **Workspaces**, which lists the workspaces
of the open vault with **Open with…**, **Show in Explorer**, **Sync now**, **End workspace** (a
last sync, then the folder is wiped) and **Discard** (wipe without syncing). Folders open as a
workspace carry a marker in the listing.

When the vault locks, pending changes are synced and syncing pauses. The files stay, so your
editor keeps working; changes made meanwhile are synced after you unlock. While a workspace is
open, typing or clicking in other programs counts as activity for the idle lock; the maximum
session time still applies. When you close TheVault it asks whether to end the workspaces (wipe
their folders) or keep them; kept workspaces continue when you open the vault again. Workspaces left
behind by a crash are listed at start, with the choice to keep or wipe them.

The files of a workspace lie unencrypted on disk for as long as it exists. Wiping overwrites
each file before deleting it, but an SSD or a file system snapshot may still hold old copies.

## Versions, trash and journal

**Versions.** Saving a file keeps its previous content as an earlier version: in the editor, from an
external program, in a workspace or by import. Right-click a file and choose **Versions…** (or
**Vault → History → Versions**) to see them with time, author and size. **Open** decrypts a version
into a read-only temporary copy (wiped like other temporary copies), **Export…** saves it, **Restore**
makes it the current content again (the current content becomes a version itself) and **Delete**
removes it for good. A user can read an earlier version only if they could read the file when that
version was current **and** can still read it today: revoking access or moving a file out of a shared
folder also takes away the old versions, and someone given access later sees only versions written
after that.

By default each file keeps its last 10 versions, and a user's saves within 15 minutes count as one
version, so autosave does not fill the list. The owner changes this under **Vault settings →
History**: versions per file (0 turns versions off), the minimum interval, and the days items stay in
the trash.

**Trash.** **Delete** (Del) moves files and folders to the trash; **Delete permanently…** (Shift+Del)
skips it. The status bar shows **Trash (n)** while the trash holds items you may see: your own
deletions and items from folders you may list. In the trash dialog, **Restore** puts items back where
they were (a taken name becomes `name (restored).ext`; a deleted parent folder must be restored
first), **Restore to…** puts them into another vault folder, **Delete permanently…** removes them,
and the owner can **Empty trash**. Restored files come back with their versions and get the rights
of the folder they land in. Items leave the trash on their own after 30 days. When a workspace
deletes a folder, the folder and everything in it is one trash entry.

**Journal.** **Vault → History → Journal** (or **Journal…** in the context menu of a file or folder,
filtered to that path) lists every change with time, user, action, path and details, and whether its
signature is valid. Filter by path, user, action and period, and **Export as CSV…** saves the rows
shown. A line below the list says whether the chain of entries is complete; if the journal is damaged
it says what is wrong and still lists the entries that can be read.

## Backups

On the **Vault** tab, use **Back up now** or open **Backups** to choose a destination and see the
available sets. An incremental backup verifies the data it reuses and works while the vault is
locked. The status bar shows when the app last backed up the vault and warns after seven days.

With **Back up when closing** selected, TheVault makes a backup when closing or switching vaults.
When switching, it gives open workspaces a final sync before backing up. If workspace changes
are still pending, you can stay in the current vault or switch and keep those changes in the
workspace folders. **Skip** cancels a backup that is still in progress.

**Check** can check the stored files or verify the staged vault using credentials. To check or restore
a set created before a password change, choose **Enter different credentials** and enter the
password and key for that set. An empty key field uses the backed-up owner key. A restore stages
and verifies the vault, writes a signed journal entry, then publishes it in a new or empty folder.

## Sharing, keys, and application information

- **Properties → Permissions** lets you grant path access to another public key. Folder grants
  inherit to their contents. Select a direct grant and choose **Revoke access** to take it back;
  inherited access is revoked on the folder it comes from. Moving an item applies the permissions of
  its new folder. **Vault → Users** lists the vault’s users.
- The **Vault** tab offers key generation, key protection, and public-key export. Generate a key
  with the same crypto profile as the vault you want to share.
- **Verify integrity** on the **Vault** tab checks journal and freshness records and referenced
  file objects. It authenticates readable files and reports presence-only checks for restricted files.

## Signed rights and contents

Grants and file contents are signed with the members' own keys, so a member who knows the vault
password cannot hand themselves rights or slip in content (see
[ARCHITECTURE.md](ARCHITECTURE.md#signed-rights-and-contents)).

- **Vault settings → Security** shows whether signed rights are on. New vaults have them from the
  start. For an older vault the owner chooses **Turn on signed rights**: this signs every grant and
  confirms every content as it is, so do it while the vault is in order. It cannot be turned off.
- A **warning sign** next to a file name means that no valid signature covers its content: it is not
  signed yet, or someone without the write right may have changed it. Opening, editing, exporting or
  copying it asks first; **Use anyway** goes on for this one time.
- An admin of such a file can choose **Confirm content** in its context menu after checking it. From
  then on it is handed out normally.
- **Properties** shows under **Content** who signed or confirmed the current content, and under
  **Permissions** who granted each right (**Granted by**; "(creator)" marks the right a user gave
  themselves by creating the item, which is worth only deleting it). A grant without a valid
  signature is marked **not valid** and has no effect.
- **Versions…** shows a **Signature** column for each earlier version.
- Select the **ⓘ** icon in the quick access toolbar to see the TheVault version and author details.

---

See the **[Tutorial](TUTORIAL.md)** for the same workflows step by step, and
**[Architecture & core](ARCHITECTURE.md)** for what happens under the hood.
