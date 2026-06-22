# Tutorial - Getting started with TheVault

This walkthrough takes you from nothing to a working, shared, verified vault. It uses the **CLI**
because every step is explicit and copy-pasteable; the [GUI guide](GUI.md) shows the same flow with
dialogs.

> In the examples below, run the CLI with `dotnet run --project TheVault --` followed by the
> command. If you have published a `TheVault` executable, replace that prefix with `TheVault`.
> Both invocation styles work: `TheVault <command> ...` and `TheVault -p <command> ...`.

---

## 1. Create your first vault

A vault is just a folder. `init` creates the encrypted metadata, index, and an **owner key**.

```powershell
dotnet run --project TheVault -- init --path C:\MyVault --pass "correct horse battery staple"
```

What happened:

- `C:\MyVault\vault.json` - MAC-protected metadata (format, version, KDF parameters, encrypted fields).
- `C:\MyVault\index.enc` - the encrypted node index.
- `C:\MyVault\keys\owner.key.json` - your **encrypted private key** (the "owner key").
- `C:\MyVault\keys\owner.key.pub.pem` - the matching public key (safe to share).
- A `/` root and a `/root` working directory are created for you.

> **Tip:** If you omit `--pass`, the CLI prompts for it without echoing - nothing ends up in your
> shell history. The same key password is used for the owner key unless you pass `--key-pass`.

### Choosing how hard to hash the password

Stronger KDF settings make brute-forcing the password harder at the cost of a slower open:

```powershell
# High security: Argon2id, 256 MiB
dotnet run --project TheVault -- init --path C:\MyVault --pass "..." --argon-memory 262144 --argon-iterations 4
```

The settings are stored in `vault.json`, so opening stays reproducible and portable.

---

## 2. Put files in, read them back

```powershell
# Make a folder
dotnet run --project TheVault -- mkdir  --path C:\MyVault --pass "..." --vpath /root/docs

# Import a real file from disk (encrypts + stores it)
dotnet run --project TheVault -- import --path C:\MyVault --pass "..." --src C:\Temp\report.txt --vpath /root/docs/report.txt

# Or write text directly
dotnet run --project TheVault -- write  --path C:\MyVault --pass "..." --vpath /root/docs/todo.txt --text "buy milk"

# List and read
dotnet run --project TheVault -- ls     --path C:\MyVault --pass "..." --vpath /root/docs
dotnet run --project TheVault -- cat    --path C:\MyVault --pass "..." --vpath /root/docs/todo.txt
dotnet run --project TheVault -- tree   --path C:\MyVault --pass "..."

# Export a file back out to disk (decrypts it, byte-for-byte identical)
dotnet run --project TheVault -- export --path C:\MyVault --pass "..." --vpath /root/docs/report.txt --out C:\Temp\report.out.txt
```

You can also import a whole directory recursively by pointing `--src` at a folder.

Need compression? Create the vault with `--compress` (lossless LZMA2, applied per file and skipped
for already-compressed formats like `.zip`, `.jpg`, `.mp4`).

---

## 3. Organize: copy, move, delete

```powershell
dotnet run --project TheVault -- copy   --path C:\MyVault --pass "..." --from /root/docs/report.txt --to /root/docs/report-copy.txt
dotnet run --project TheVault -- move   --path C:\MyVault --pass "..." --from /root/docs/report-copy.txt --to /root/archive/report.txt
dotnet run --project TheVault -- delete --path C:\MyVault --pass "..." --vpath /root/archive/report.txt
```

---

## 4. Share a file with a second person

Sharing in TheVault means **wrapping a file's key for another public key** - you never reveal your
vault password.

**Step 1 - the other person creates a key** (on their machine) and sends you the `.pub.pem`:

```powershell
dotnet run --project TheVault -- keygen --key C:\Keys\bob.key.json --pass "bob-key-password"
# produces C:\Keys\bob.key.json (private, stays with Bob) and C:\Keys\bob.key.pub.pem (share this)
```

**Step 2 - you grant rights** on a path to Bob's public key:

```powershell
dotnet run --project TheVault -- grant --path C:\MyVault --pass "..." `
    --vpath /root/docs/report.txt --user-public C:\Keys\bob.key.pub.pem --rights read,write --name "Bob"
```

Now Bob can read/write that file by opening the vault with **his** key:

```powershell
dotnet run --project TheVault -- cat --path C:\MyVault --pass "<vault password>" `
    --key C:\Keys\bob.key.json --key-pass "bob-key-password" --vpath /root/docs/report.txt
```

> Granting on a **directory** grants the rights to every file under it (existing and future), via
> ACL inheritance. Rights available: `read, write, create, delete, list, admin, owner`.

See who has access:

```powershell
dotnet run --project TheVault -- users --path C:\MyVault --pass "..."
```

---

## 5. Verify integrity

At any time, prove the vault has not been tampered with, truncated, reordered, or rolled back:

```powershell
dotnet run --project TheVault -- verify --path C:\MyVault --pass "..."
```

This checks the journal hash chain, every entry's signature, and the freshness manifest for the
index and every segment. If it ever followed a crash (not tampering), rebuild the manifest:

```powershell
dotnet run --project TheVault -- verify --path C:\MyVault --pass "..." --repair
```

---

## 6. Maintenance

```powershell
# Give the vault a friendly name
dotnet run --project TheVault -- set-name --path C:\MyVault --pass "..." --name "Personal"

# Rotate the vault password (re-encrypts index, segments, journal under a new key)
dotnet run --project TheVault -- change-password --path C:\MyVault --pass "..."   # prompts for the new one

# Re-wrap the owner key with a new key password
dotnet run --project TheVault -- change-key-password --key C:\MyVault\keys\owner.key.json --pass "old" --new-pass "new"
```

---

## 7. Work interactively (REPL)

For a shell-like experience, start the REPL once and run many commands without re-entering the path
and password each time:

```powershell
dotnet run --project TheVault -- repl --path C:\MyVault --pass "..."
```

```
vfs:owner:/root> mkdir docs
vfs:owner:/root> cd docs
vfs:owner:/root/docs> import C:\Temp\a.txt
vfs:owner:/root/docs> ls
vfs:owner:/root/docs> cat a.txt
vfs:owner:/root/docs> exit
```

---

## 8. Or just use the GUI

Everything above is available with dialogs and drag-and-drop in the desktop app:

```powershell
dotnet run --project TheVault.WinForms
```

Continue with the **[GUI guide](GUI.md)**.

---

## Where to go next

- **[CLI reference](CLI.md)** - the complete command/option list.
- **[API reference](API.md)** - embed TheVault in your own .NET application.
- **[Architecture & core](ARCHITECTURE.md)** - what happens under the hood and why it is safe.

> **Back up your key.** Keep a copy of `keys/owner.key.json` and remember its password. The vault
> password opens the vault; the private key decrypts the files you own/share. Losing both is, by
> design, unrecoverable.
