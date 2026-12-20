# Security

TheVault keeps files in an encrypted folder that can be shared between several people. This page says
what it protects, what it does not, and how to report a weakness. The details are in
[docs/ARCHITECTURE.md](docs/ARCHITECTURE.md) (why) and [docs/FORMAT.md](docs/FORMAT.md) (what is on disk).

## Reporting a vulnerability

Please report weaknesses privately through GitHub: on the repository page, open **Security** and choose
**Report a vulnerability**. Do not open a public issue for them.

A useful report says which version you used, what an attacker needs (the vault folder, the vault
password, a member's key, a running session ...), the steps to reproduce it, and what it achieves.
A small test vault or a failing test helps most. Reports are read and answered as soon as possible; this
is a project without a security team, so please allow some time before you publish anything.

Only the latest release is fixed. The format is still pre-1.0 and changes between feature releases.

## What TheVault protects against

**Someone with the vault folder, without the password.** Whoever can read, copy or change the vault
folder (a cloud service, a stolen drive, a backup) but does not know the vault password:

- cannot read file contents, file and folder names, exact sizes, or the folder structure;
- cannot change anything unnoticed: every record is authenticated, the metadata carries a MAC, and the
  journal is a signed hash chain;
- cannot roll single files or the whole folder back to an older state unnoticed: the freshness
  manifest covers every state file, and the anchor next to each member's key records the newest state
  that member has seen.

**Members of a shared vault.** Every member knows the vault password and can therefore rewrite the
encrypted state. Against them:

- **Reading content** needs a key slot for the member's own private key. The vault password alone
  reads nothing.
- **Rights are signed** (vaults created with 0.12 or switched with `sign-permissions`): a grant counts
  only when someone allowed to give it signed it. A member cannot make themselves admin, give
  themselves access to a folder, or hand out rights they do not have. Forged grants are ignored and get no keys.
- **Contents are signed**: the writer signs the fingerprint of what they wrote. A member who may read a
  file knows its key and could encrypt other content under it; that content is refused because no one
  allowed to write the file signed it, and a replaced object no longer matches its fingerprint.
- **Turning the checks off** is noticed by every member whose anchor recorded the vault with signed
  rights.
- **Swapping keys** (another public key under a user's id, another owner) is detected.

## What it does not protect against

- **A weak vault password.** It is the root of trust for everything that is not tied to a member's own
  key. Use a strong one, and a higher Argon2 cost for sensitive vaults.
- **A compromised computer while the vault is open.** Keys are in memory during a session, opened files
  exist as decrypted copies in a protected folder in `%TEMP%`, and workspaces are decrypted copies for as
  long as they exist. Anyone who can act as that Windows user can read them.
- **Members undoing or destroying.** A member can delete or corrupt the encrypted state (TheVault then
  refuses to open it rather than serve forged data) and can roll the vault back to an older state of
  their own making; the anchor only stops that for people without the vault password. Keep backups.
- **What a member already could read.** Revoking access stops future versions; copies a member made
  before stay with them.
- **Restoring the folder and a member's key together** from an older point in time looks like a
  legitimate restore.
- **The creator of a folder** gains only the delete right on it from creating it: a claim to have
  created something cannot be told from a member who rewrites an existing folder as their own. To share
  a folder they created, they need the admin right from above.
- **Content written by someone with only the create right** is not covered by a valid signature until
  an admin confirms it (`confirm`).
- **Compression** before encryption can reveal something about the content through the compressed size;
  it is off unless a vault is created with `--compress`. Object sizes are padded, so the folder reveals
  only a size class of each file.
- **Clocks.** Times come from the computer that writes; a computer whose clock runs far ahead can empty
  the trash early. Computers with a correct clock warn about changes stamped in the future.

## Cryptography

Argon2id for the vault key, HKDF-SHA256 for sub-keys, AES-256-GCM-SIV for every encrypted record and
file chunk, HMAC-SHA256 for the metadata and the anchor, RSA-3072 (OAEP-SHA256, PSS-SHA256) or
ML-KEM-768 and ML-DSA-65 for key wrapping and signatures. TheVault uses the .NET cryptography and Bouncy
Castle; it implements no primitive itself.
