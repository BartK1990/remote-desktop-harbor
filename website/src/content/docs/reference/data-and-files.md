---
title: Data and files
description: Where the app stores its settings, databases, logs and temporary files.
---

## Data folder

| Mode | Location |
|---|---|
| Default | `%LOCALAPPDATA%\RemoteDesktopHarbor` |
| [Portable mode](../../getting-started/portable-mode/) | `data\` next to `RemoteDesktopHarbor.exe` |

Nothing is written outside the data folder and your user's temp directory — no registry keys, no services, no
machine-wide files.

## Contents

| Path | Content |
|---|---|
| `settings.json` | [Settings](../settings/). The remote connection string is DPAPI-protected. |
| `harbor.db` | Local vault (SQLite) — used in local storage mode, and in shared mode for [entries kept on this PC only](../../team/local-entries/). |
| `rdp-transfers\` | [Transfers through Remote Desktop](../../guides/file-transfer/#copying-through-remote-desktop): the copy helper, and per transfer its plan, start command and progress. Shared into the session while it copies. No passwords. |
| `transfers\<id>.json` | Journal of [file transfers](../../guides/file-transfer/): where each copy stopped, so it can resume. No passwords. |
| `ssh\known_hosts` | [SSH host keys](../../guides/ssh/#host-keys) you trusted, in OpenSSH format; also read by `ssh.exe` when Harbor opens a terminal. No passwords. |
| `cache-<hash>.db` | Local offline copy of a shared database. One file per provider + connection string, so switching databases never mixes data. |
| `logs\harbor.log` | Application log. Rotated to `harbor.log.1` at 2 MB. Never contains secrets. |
| `tmp\*.rdp` | Temporary launch files (no passwords). Deleted ~30 s after launch; leftovers older than 5 minutes are removed at startup. |

All SQLite files contain only encrypted passwords plus a vault key wrapped for your Windows user and this machine.

## Windows Credential Manager

While a session is launching, the app stores a credential named `TERMSRV/<host>` in your Windows Credential Manager.
It is removed ~30 s later unless **Keep the password in Windows Credential Manager** is enabled. See
[Connecting](../../guides/connecting/).

## Backups

- **Moving to another PC:** use **Backup → Export backup…** — one `.harborbackup` file with your entries, passwords,
  pins and smart groups, encrypted with a passphrase you choose. See [Backup and restore](../../guides/backup-and-restore/).
- **Local vault:** the passwords in `harbor.db` can only be decrypted by the same Windows user on the same machine.
  A copy of the file restored to another machine (or after a Windows profile reset) cannot decrypt them; use a backup
  file instead, or a [shared database](../../team/shared-database/).
- **Shared database:** back up the SQL database as usual. The cache files can always be rebuilt and need no backup.
