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
Creates `vault.json`, `index.enc`, and (if missing) an encrypted owner key. A `/` root and `/root`
directory are created.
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
owner, name, node/user/journal counts.

```
TheVault -p info --path C:\Vault --pass "secret"
```

### `verify` - check integrity
Verifies the journal chain, signatures, and freshness manifest (index and all segments).
It checks that all referenced file objects are present and authenticates files readable by
the current key. The summary reports how many files received a presence check only.
Verification reads readable file contents and can take time on large vaults.
Use `--repair` to rebuild the freshness manifest after a crash when the on-disk state is trusted.

```
TheVault -p verify --path C:\Vault --pass "secret"
TheVault -p verify --path C:\Vault --pass "secret" --repair
```

### `mkdir` - create a virtual directory
`--path --pass --vpath`

### `import` - import a real file or directory
Encrypts and stores a file or (recursively) a directory. `--src` is the source on disk; `--vpath` is
the destination. If `--vpath` is an existing directory, the source name is appended.

```
TheVault -p import --path C:\Vault --pass "secret" --src C:\Temp\photos --vpath /root/archive
```

### `write` - overwrite a virtual file
Writes from `--text "<content>"` or from `--src <file>`. Creates the file if it does not exist.

```
TheVault -p write --path C:\Vault --pass "secret" --vpath /root/note.txt --text "hello"
```

### `cat` - print a virtual text file
`--path --pass --vpath`

### `export` - decrypt a virtual file to disk
`--path --pass --vpath --out <file>`. The output is byte-for-byte identical to the original.

### `copy` / `move` - copy or move/rename
`--path --pass --from <vpath> --to <vpath>`. Works on files and directories (recursively).

### `delete` - delete a file or directory
`--path --pass --vpath`

### `ls` - list a directory
`--path --pass [--vpath]` (defaults to `/`).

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
| `--rights <list>` | comma/space separated: `read,write,create,delete,list,admin,owner` (default `read`) |
| `--name <text>` | a friendly name for the user |

```
TheVault -p grant --path C:\Vault --pass "secret" --vpath /root/docs --user-public C:\Keys\bob.pub.pem --rights read,write --name Bob
```

### `users` - list known users
`--path --pass`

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
`--path --pass --new-pass`. Re-encrypts the index, node segments, and journal under the new key, and
re-stamps the metadata. The private key and its password are unaffected.

### `change-key-password` - re-wrap the owner key
`--key --pass --new-pass [--allow-unencrypted-key]`. Independent of any vault.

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
`export`/`get`, `grant`, `users`, `info`, `public-key`, `keygen`, `protect-key`, `whoami`/`status`,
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
TheVault -p verify  --path C:\Vault --pass "secret"
```

## Exit codes

`0` success | `1` runtime error (message on stderr) | `2` unknown command.
