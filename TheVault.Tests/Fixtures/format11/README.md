# Format 11 vault fixture

The v0.8 fixture after one write by the v0.12 development state of commit 625457d: layout 2, metadata
version 11, node segments named by the plain SHA-256 of their folder path (format 13 names them with a
key derived from the vault password), object format v3. Tests copy it to a temp folder before opening it;
never open it in place.

Made with: `TheVault mkdir --path vault --vpath /root/v011 --pass "fixture vault password"`

- Vault password: `fixture vault password` (weak Argon2id: 8 KiB, 1 iteration, 1 lane)
- Owner key: `vault/keys/owner.key.json`, key password = vault password
- Second user: `users/bob.key.json`, key password `bob key password`

Content: as in the v0.8 fixture, plus the empty folder `/root/v011`.

| Path | Text | Access |
|---|---|---|
| `/root/shared/a.txt` | `shared text` | bob: read,list (inherited from `/root/shared`) |
| `/root/shared/deep/er/nested.txt` | `nested text` | bob: read,list (inherited) |
| `/root/private/secret.txt` | `top secret` | owner only |

Journal: 9 chained entries (generation 10).
