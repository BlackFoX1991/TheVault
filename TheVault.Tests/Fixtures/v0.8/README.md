# v0.8 vault fixture

Created with the TheVault v0.8.0 CLI (layout 1, metadata version 5, object format v3). Tests copy it
to a temp folder before opening it; never open it in place.

- Vault password: `fixture vault password` (weak Argon2id: 8 KiB, 1 iteration, 1 lane)
- Owner key: `vault/keys/owner.key.json`, key password = vault password
- Second user: `users/bob.key.json`, key password `bob key password`

Content:

| Path | Text | Access |
|---|---|---|
| `/root/shared/a.txt` | `shared text` | bob: read,list (inherited from `/root/shared`) |
| `/root/shared/deep/er/nested.txt` | `nested text` | bob: read,list (inherited) |
| `/root/private/secret.txt` | `top secret` | owner only |

Journal: 8 chained entries.
