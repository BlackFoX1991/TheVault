# CLI reference

The `TheVault` executable exposes every vault operation from the command line. It is the same
engine the GUI and API use.

## Invocation

```
TheVault <command> [options]
TheVault -p <command> [options]      # equivalent; the -p form is convenient in scripts
```

If `--pass` (and `--key-pass`) are omitted **and** the terminal is interactive, the vault password
is prompted for without echoing, so it never lands in your shell history. For
`change-password` / `change-key-password`, the **new** password is also prompted (with
confirmation). When input is redirected (scripts), nothing is prompted - pass the options explicitly.

---

## Common options

| Option | Meaning |
|---|---|
| `--path <dir>` | Vault folder. |
| `--pass <password>` | Vault password. |
| `--key <file>` | Private key / container path. Default: `<vault>\keys\owner.key.json`. |
| `--key-pass <password>` | Password for the key container. Default: the value of `--pass`. |
| `--vpath <path>` | A virtual path, e.g. `/root/docs/a.txt`. |
| `--allow-unencrypted-key` | Permit loading a raw, unencrypted PEM private key (off by default). |
| `--script <file>` | (`repl`/`shell` only) read one command per line from a file instead of stdin. |

Boolean flags accept an explicit value: `--compress false`, `--force 0`, `--repair off` all disable;
a bare `--flag` enables.

---

## Commands

### `init` - create a vault and owner key
Creates `vault.json`, the encrypted index, the journal and (if missing) an encrypted owner key. A
`/` root and `/root` directory are created. New vaults use storage layout 2 (see
[Architecture](ARCHITECTURE.md#crash-safety)); TheVault versions before 0.9 cannot open them.
New vaults use AES-256-GCM-SIV for both key profiles. Older AES-256-GCM vaults open in the
current app. Writing updates their format, so use the current app for subsequent access.

| Option | |
|---|---|
| `--path`, `--pass` | required |
| `--key`, `--key-pass` | owner key location/password (defaults as above) |
| `--profile <rsa\|post-quantum>` | crypto profile. Defaults to RSA when generating a key. An existing owner key determines the profile when omitted. |
| `--name <text>` | optional friendly vault name (stored encrypted) |
| `--compress` | enable lossless LZMA2 content compression for new content |
| `--force` | overwrite an existing vault's metadata and encrypted state |
| `--argon-memory <KiB>` | Argon2id memory cost (default 65536 = 64 MiB) |
| `--argon-iterations <n>` | Argon2id passes (default 3) |
| `--argon-parallelism <n>` | Argon2id lanes (default 1) |

```
TheVault -p init --path C:\Vault --pass "secret" --name "Personal" --compress
```

### `info` - show vault information
Prints format/version/vault id/KDF. With `--pass`, additionally verifies the metadata MAC and shows
owner, whether signed rights are enforced, name, node/user/journal counts.

```
TheVault -p info --path C:\Vault --pass "secret"
```

### `verify` - check integrity
Verifies the journal chain, signatures, and freshness manifest (index and all segments).
It checks that all referenced file objects are present and authenticates files readable by
the current key. Files you cannot read are compared with the fingerprint their writer signed. The
summary reports how many files received a presence check only, and, in vaults with signed rights,
how many grants, file contents and earlier versions no valid signature covers.
Verification reads readable file contents and can take time on large vaults.

`--repair` behaves differently by storage layout:

- **Layout 2 (vaults created or written by v0.9+):** a crash cannot leave the vault inconsistent,
  so nothing is re-blessed. The repair checks the committed state against the manifest (a mismatch
  stays an error, because it means tampering or a storage fault) and deletes leftovers of interrupted
  operations: unreferenced state files, temp files, and file objects that no entry refers to.
- **Layout 1 (vaults last written by v0.8 or earlier):** the repair rebuilds the freshness manifest
  from the files on disk. Use it only after a crash, never when tampering is suspected. The first
  write with v0.9 moves the vault to layout 2.

```
TheVault -p verify --path C:\Vault --pass "secret"
TheVault -p verify --path C:\Vault --pass "secret" --repair
```

### `mkdir` - create a virtual directory
`--path --pass --vpath`

New names (here and for `import`, `write`, `move`, `copy`) must be valid on Windows: no
`< > : " / \ | ? *` or control characters, no trailing dot or space, no reserved device name such as
`CON`, `NUL.txt` or `COM1`, and no name that differs from another entry of the same folder only in
upper and lower case. Changing only the case of a name with `move` is allowed.

### `import` - import a real file or directory
Encrypts and stores a file or (recursively) a directory. `--src` is the source on disk; `--vpath` is
the destination. If `--vpath` is an existing directory, the source name is appended. Symbolic links
and junctions inside an imported directory are skipped with a warning: they may lead outside it or
back into it.

```
TheVault -p import --path C:\Vault --pass "secret" --src C:\Temp\photos --vpath /root/archive
```

### `write` - overwrite a virtual file
Writes from `--text "<content>"` or from `--src <file>`. Creates the file if it does not exist.

```
TheVault -p write --path C:\Vault --pass "secret" --vpath /root/note.txt --text "hello"
```

### `cat` - print a virtual text file
`--path --pass --vpath [--allow-unverified]`

### `export` - decrypt a virtual file to disk
`--path --pass --vpath --out <file> [--allow-unverified]`. The output is byte-for-byte identical to the
original.

In a vault with signed rights, `cat`, `export`, `export --version` and `copy` refuse content that no
valid signature covers (someone who may not write the file may have slipped it in). `--allow-unverified`
hands it out anyway; use it only for content you trust. `ls` marks such files `[unverified]`.

### `copy` / `move` - copy or move/rename
`--path --pass --from <vpath> --to <vpath>`. Works on files and directories (recursively).

Access follows the location. After a move, rights inherited from the old parent folders are dropped
and the rights of the new parent folders apply; grants made directly on a file stay. When a user
gains access through the new location, their key slot is created with the file key, so the move is
refused (and nothing changes) if you cannot read every affected file. A copy is a new file: it gets
a fresh file key and only the rights of its new location (plus you and the owner).

### `delete` - move a file or directory to the trash
`--path --pass --vpath [--permanent]`. The item goes to the trash with its earlier versions and can be
restored for the number of days the vault keeps its trash (30 by default). `--permanent` (or a vault
whose trash days are 0) deletes it for good.

### `trash`, `trash-restore`, `trash-purge`, `trash-empty` - the trash
- `trash` lists the entries you may see (your own deletions and items below folders you may list):
  id, time, user, size, original path.
- `trash-restore --id <id> [--to <folder>]` puts an entry back where it was or into `--to`; a taken
  name becomes `name (restored).ext`. Needs `create` in the target folder. Ids may be shortened to
  their first 8 characters.
- `trash-purge --id <id>` deletes an entry for good (your own deletions, or with `delete` on the
  folder it came from).
- `trash-empty` (owner) empties the trash.

Entries older than the trash period are removed by the next write to the vault.

### `history`, `export --version`, `restore-version`, `delete-version` - earlier versions
Writing a file keeps its previous content as an earlier version (at most one per user within the
version interval; the oldest go beyond the limit).

- `history --vpath <file>` lists them, newest first: number (1 = the one before the current
  content), time, size, author, whether you can read it and, in vaults with signed rights, the state
  of its signature (`signed`, `confirmed`, `unsigned`, `signature invalid`).
- `export --vpath <file> --version <n> --out <file>` decrypts version n.
- `restore-version --vpath <file> --version <n>` makes it current again (needs `write`); the current
  content becomes a version.
- `delete-version --vpath <file> --version <n>` deletes it for good (needs `delete`).

You can read an earlier version only if you could read the file when it was current and still can.

### `retention` - how much is kept
`retention` shows the policy; the owner changes it with `--versions <n>` (0–1000; 0 = no versions),
`--interval <minutes>` (0–1440) and `--trash-days <days>` (0–3650; 0 = no trash). The policy is
signed by the owner. A smaller version count trims existing histories at once.

### `log` - show the audit journal
`--path --pass [--since <date>] [--until <date>] [--user <name|id>] [--vpath <path>] [--type <action>]
[--limit <n>] [--format table|csv]`. Lists journal entries newest first with time, user, action, path,
details and an `[INVALID SIGNATURE]` mark where a signature does not verify, then whether the chain is
intact. `--vpath` includes everything below the path. CSV output can be redirected to a file; cells
that a spreadsheet would run as a formula start with an apostrophe.

```
TheVault -p log --path C:\Vault --pass "secret" --vpath /root/docs --since 2026-12-01 --format csv > journal.csv
```

### `ls` - list a directory
`--path --pass [--vpath]` (defaults to `/`). Files whose content no valid signature covers are marked
`[unverified]`.

### `tree` - print the virtual tree
`--path --pass [--vpath]`

### `grant` - share rights with another public key
Grants rights on a path to the holder of a public key. On a directory, rights are inherited by all
descendants.
Generate the recipient's key with the same profile as the vault.

| Option | |
|---|---|
| `--path`, `--pass`, `--vpath` | required |
| `--user-public <file>` | the recipient's public key (`.pub.pem`) |
| `--rights <list>` | comma/space separated: `read,write,create,delete,list,admin,owner` (default `read`); on a file the list must include `read` or `write` |
| `--name <text>` | a friendly name for the user |

```
TheVault -p grant --path C:\Vault --pass "secret" --vpath /root/docs --user-public C:\Keys\bob.pub.pem --rights read,write --name Bob
```

### `revoke` - take back a grant
Removes a user's grant on a path. On a directory the user's ACL entry is removed and the key slots
they inherited from it are deleted from every file below (if another parent folder still grants
them rights, those rights apply instead). On a file the direct grant is removed; access the user
inherits from a parent folder remains and must be revoked on that folder.
Requires `admin` on the path; the vault owner cannot be revoked.

| Option | |
|---|---|
| `--path`, `--pass`, `--vpath` | required |
| `--user <value>` | the user's key id, a unique user name, or the path of their public key file |

Revoking cannot take back what the user already read or copied. Every later write of a file uses a
fresh file key, so new versions are unreadable for revoked users, and the user's key slots are also
removed from the file's earlier versions.

```
TheVault -p revoke --path C:\Vault --pass "secret" --vpath /root/docs --user Bob
```

### `users` - list known users
`--path --pass`

### `sign-permissions` - turn on signed rights (owner)
`--path --pass`. For vaults created before 0.12: the owner signs every grant and confirms every file
content and earlier version as they are now, then the vault enforces the signatures (see
[ARCHITECTURE.md](ARCHITECTURE.md#signed-rights-and-contents)). Run it once, when the vault is in
order: whatever is in it then is vouched for. It cannot be turned off; the anchor next to each key
reports a vault that has the checks switched off again. New vaults have them from the start.

### `confirm` - vouch for content (admin)
`--path --pass --vpath <file or folder>`. Confirms the content of the file, or of every file below the
folder, that no valid signature covers, with its earlier versions; only files you administer. Use it
for content whose writer can no longer write it (and which nobody confirmed when the rights changed),
or that was written by someone with only the `create` right. An object that no longer matches the
fingerprint its writer signed is not confirmed.

### `upgrade-objects` - re-encrypt older file objects (owner)
`--path --pass`. Rewrites file objects from before format v5 (current files, earlier versions, trash)
in the current format, which hides file sizes. Keys and versions stay.

### `keygen` - create an encrypted key container
`--key <file>` `--pass`/`--key-pass` `[--profile rsa|post-quantum]`. For RSA, `--bits <n>`
defaults to 3072 and accepts a minimum of 2048. Produces an encrypted private container and a
`.pub.pem` sidecar. The Post-quantum profile is also available on Windows 10 through Bouncy Castle.

```powershell
TheVault keygen --key C:\Keys\member.key.json --profile post-quantum
```

### `protect-key` - wrap an existing raw private key
`--key <raw.pem>` `--out <container.json>` `--pass`/`--key-pass`. Imports an existing raw RSA key.

### `public-key` - export the public key
`--key <container>` `--pass`/`--key-pass` `[--out <file>]` (defaults to the `.pub.pem` sidecar path).

### `set-name` - set or clear the vault name
`--path --pass [--name <text>]` (omit/empty `--name` to clear).

### `change-password` - rotate the vault password
`--path --pass --new-pass [--key --key-pass]`. Needs the key of a vault member, who signs the
rotation. Writes the index, node segments, and journal under the new key as new
files and then commits the new metadata in one step, so an interruption leaves either the old or the
new password working, never neither. The private key and its password are unaffected. The rotation
is refused when the anti-rollback anchor reports an older vault state, it is recorded as a signed
`change-password` journal entry, and the files encrypted under the old key are removed with the
next write (or at once by `verify --repair`).

### `change-key-password` - re-wrap the owner key
`--key --pass --new-pass [--allow-unencrypted-key]`. Independent of any vault.

### `backup`, `backup-list`, `backup-verify`, `backup-restore` - incremental backups

```powershell
TheVault backup --path C:\Vault --to E:\VaultBackups [--full]
TheVault backup-list --from E:\VaultBackups
TheVault backup-verify --from E:\VaultBackups --set 20261214-120000
TheVault backup-restore --from E:\VaultBackups --set 20261214-120000 --to C:\RestoredVault
```

Creating, listing and checking stored files work without the vault password. The backup includes
recognized vault files and encrypted key containers with their public keys under `keys/`. Keep
keys stored elsewhere available separately. In a folder containing several vaults, select one
with `--vault-id`. Omit `--set` to check or restore the latest backup.

A backup reads only what changed: files the vault never rewrites (objects and state files) that the
previous backup saw with the same size and time stamp are taken over without reading them, and a
stored copy is trusted when its length matches. Each backup also re-reads a share of the stored copies
it relies on (about a sixteenth, at least 64 MB, at most 4 GB), continuing where the last one
stopped, and replaces a damaged copy from the vault; so damage on the backup medium is found within
a few backups. `--full` reads and hashes every vault file and every stored copy at once;
`backup-verify` checks the stored copies without touching the vault. `backup-verify` and
`backup-restore` wait while a backup into the same folder thins out older sets; `--deep` checks and
stages the backup under one lock of the folder.

Use `backup-verify --deep` to check the staged vault with its password and key. A restore needs the
password and key valid for the selected backup, including the key password if different. Use
`--key` to select an external key. The restore verifies the staged vault and records a signed
journal entry before it publishes into a new or empty destination. It updates the selected key's
rollback anchor after publication. A failed restore leaves the external anchor untouched. The
restored vault starts a new line of states: it and the original can both stay in use. Other
members whose key saw a newer state of the original are told once that this is an older, restored
state; `reset-anchor` accepts it.

### `reset-anchor` - re-trust the current vault state
`--path --pass [--key]`. Overwrites the portable anti-rollback anchor with the current generation -
use only when you deliberately restored an older snapshot.

### `repl` / `shell` - interactive virtual filesystem shell
Starts a session bound to one vault, so you don't re-enter `--path`/`--pass` per command.

```
TheVault -p repl --path C:\Vault --pass "secret"
TheVault -p repl --path C:\Vault --pass "secret" --script commands.txt
```

REPL commands: `pwd`, `cd`, `ls`/`dir`, `tree`, `mkdir`/`md`, `cat`/`type`, `write`, `import`/`put`,
`export`/`get`, `grant`, `revoke`, `users`, `info`, `public-key`, `keygen`, `protect-key`, `whoami`/`status`,
`clear`/`cls`, `help`, `exit`. Relative paths resolve from the current directory; `~` jumps to
`/root`.

### `version` / `help`
`version` (also `--version`, `-v`) prints the version. `help` (also `--help`, `-h`, or no command)
prints usage.

---

## Examples

```powershell
TheVault -p init    --path C:\Vault --pass "secret"
TheVault -p mkdir   --path C:\Vault --pass "secret" --vpath /root/docs
TheVault -p import  --path C:\Vault --pass "secret" --src C:\Temp\a.txt --vpath /root/docs
TheVault -p cat     --path C:\Vault --pass "secret" --vpath /root/docs/a.txt
TheVault -p export  --path C:\Vault --pass "secret" --vpath /root/docs/a.txt --out C:\Temp\a.out.txt
TheVault -p copy    --path C:\Vault --pass "secret" --from /root/docs/a.txt --to /root/docs/a-copy.txt
TheVault -p move    --path C:\Vault --pass "secret" --from /root/docs/a-copy.txt --to /root/archive/a.txt
TheVault -p delete  --path C:\Vault --pass "secret" --vpath /root/archive/a.txt
TheVault -p keygen  --key C:\Keys\bob.key.json --pass "bob-key-pass"
TheVault -p grant   --path C:\Vault --pass "secret" --vpath /root/docs/a.txt --user-public C:\Keys\bob.key.pub.pem --rights read,write
TheVault -p revoke  --path C:\Vault --pass "secret" --vpath /root/docs/a.txt --user C:\Keys\bob.key.pub.pem
TheVault -p verify  --path C:\Vault --pass "secret"
```

## Exit codes

`0` success | `1` runtime error (message on stderr) | `2` unknown command.
