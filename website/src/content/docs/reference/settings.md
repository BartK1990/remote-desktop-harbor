---
title: Settings
description: Every setting in the Settings dialog and settings.json.
---

Open **Settings** with the gear button at the right of the toolbar. The sections are listed on the left:
**Storage**, **Shared vault**, **Sign-in**, **Remote Desktop**, **Appearance** and **About**. **Save**
(<kbd>Ctrl</kbd>+<kbd>S</kbd>) stores the settings of all sections; a validation error is shown at the bottom
whichever section is open, and **Cancel** (<kbd>Esc</kbd>) discards everything. After saving, the app offers to
restart when something besides the theme or the text and icon size changed, because storage and sign-in changes take effect at startup.

Settings are stored as JSON in `settings.json` in the [data folder](../data-and-files/). The remote connection string is
DPAPI-protected for your Windows account, so a copied `settings.json` does not reveal it.

## Storage

![Settings, Storage: the Shared database card selected; server sql01, database Harbor, SQL Server login, Encrypt on, the masked connection string preview and a successful Test connection.](../../../assets/screenshots/settings.png)

| UI | JSON property | Default | Description |
|---|---|---|---|
| **Local vault** / **Shared database** cards | `StorageMode` | `Local` | `Local` — SQLite file on this computer. `Remote` — shared database with offline copy. |
| Provider | `RemoteProvider` | `SqlServer` | Registered database provider for the shared database. |
| Server, Database name, Database sign-in, User name, Password, Encrypt, Trust server certificate | `RemoteConnectionStringProtected` | — | Built into a connection string, DPAPI-protected (base64). Edit it in the UI only. |
| Edit as connection string (advanced) | (same) | off | Edit the raw connection string instead of the fields. Strings the fields cannot describe open here automatically. |
| Connection string preview | (read-only) | — | The connection string the fields produce — what Test and Save use — with the password shown as `********`. |
| Create the database if it does not exist | — (not stored) | off | On **Test connection** and **Save**, create the database if missing. Needs `CREATE DATABASE` rights. |
| Test connection | — | — | Connects with the current fields; the result is shown in green (OK) or red (failed). |

## Shared vault

Used with a shared database only; disabled while *Local vault* is chosen.

![Settings, Shared vault: vault key protection, schema auto-upgrade, sync interval and presence timings.](../../../assets/screenshots/settings-vault.png)

| UI | JSON property | Default | Description |
|---|---|---|---|
| Vault key protection | `RemoteKeyScheme` | `sign-in` | `sign-in` (*Not protected*: key stored unencrypted in the database), `dpapi-ng` (AD group) or `passphrase`. Used when the shared database has no vault key yet. |
| Convert the existing shared vault to this protection | `RemoteKeyConvert` | `false` | One-time: on the next start, re-protect the existing vault key with the chosen protection; cleared afterwards. See [Vault key protection](../../team/vault-key-protection/). |
| (descriptor box) | `RemoteKeyDescriptor` | — | DPAPI-NG protection descriptor, e.g. `SID=S-1-5-21-…`. Required for `dpapi-ng`. |
| Create / upgrade schema automatically | `RemoteAutoMigrate` | `true` | Apply schema migrations at startup. Needs DDL rights. |
| Sync interval (s) | `RemoteSyncIntervalSeconds` | `60` | How often the local copy is refreshed. Minimum 10. |
| Presence timeout (s) | `PresenceTtlSeconds` | `120` | Lifetime of a presence record without heartbeat. |
| Presence heartbeat (s) | `PresenceHeartbeatSeconds` | `45` | Refresh interval; must be ≤ half the timeout. |

## Sign-in

![Settings, Sign-in with “No sign-in” and a name.](../../../assets/screenshots/settings-signin.png)

| UI | JSON property | Default | Description |
|---|---|---|---|
| Windows account / Microsoft Entra ID / No sign-in | `AuthMode` | `Windows` | `Windows` (recommended), `EntraId` or `Anonymous`. Who you are for presence and audit; independent of storage and of the database sign-in. |
| Application (client) ID | `EntraClientId` | — | Required for Entra ID. See [Entra ID sign-in](../../team/entra-id/). |
| Tenant ID or domain | `EntraTenantId` | `organizations` | Tenant ID, domain, or `organizations`. |
| Your name | `AnonymousName` | — | Required for *No sign-in*. Shown to others as “*name* (not signed in)” and in “Last changed by”. Not verified. |

## Remote Desktop

| UI | JSON property | Default | Description |
|---|---|---|---|
| Keep the password in Windows Credential Manager after connecting | `KeepCredentialAfterLaunch` | `false` | Off: credential removed ~30 s after launch and never survives logoff. On: kept, so reconnects work without the app. |
| Open connections in a Harbor window | `ConnectInHarborWindow` | `false` | On: Connect opens [Harbor's resizable Remote Desktop window](../../guides/connecting/#harbors-remote-desktop-window), whose resolution follows the window. Off: Remote Desktop Connection (mstsc). |
| Ask before connecting to a production (PROD) entry | `ConfirmProductionConnect` | `true` | Connecting to an entry in a *Production*/*Prod*/*PRD*/*Live* folder asks first. See [Production entries](../../guides/connecting/#production-entries). |

## SSH

| UI | JSON property | Default | Description |
|---|---|---|---|
| Open SSH connections in | `SshTerminal` | `Harbor` | `Harbor`: Harbor's own terminal (every Windows version, hands over the password itself; no ssh config, jump hosts or agent). `OpenSsh`: Windows OpenSSH (`ssh.exe`). Entries using Agent / default keys always use OpenSSH. Applies without a restart. |
| SSH client | `SshClientPath` | empty | `ssh.exe` used to open [SSH connections](../../guides/ssh/). Empty: Windows OpenSSH (`%SystemRoot%\System32\OpenSSH\ssh.exe`), then `ssh.exe` on the `PATH`. OpenSSH 8.4 or newer receives the password automatically. |

## Appearance

![Settings, Appearance: the theme choice System, Light and Dark.](../../../assets/screenshots/settings-appearance.png)

| UI | JSON property | Default | Description |
|---|---|---|---|
| Theme: System / Light / Dark | `Theme` | `System` | *System* follows the Windows light/dark setting, also when it changes (on Windows 8.1 / Server 2012 R2, which have no such setting, it is Light). The theme changes as soon as you pick it; **Save** keeps it without a restart, **Cancel** goes back. |
| Text and icon size: 100 % / 110 % / 125 % / 150 % | `UiScale` | `1.0` | Makes the text, icons and controls of all Harbor windows larger, on top of the Windows display scale. Applies to the open windows as soon as you pick it (windows opened later also open larger, within the screen); **Save** keeps it without a restart, **Cancel** goes back. The [entry list size](../../guides/managing-entries/) applies on top of it. |

## About

Read-only. The app version and, when known, the build commit; links to the
[GitHub repository](https://github.com/BartK1990/remote-desktop-harbor) and this documentation; and the data folder — where the app stores its data,
with “(portable mode)” when [portable mode](../../getting-started/portable-mode/) is active. **Open** shows it in
Explorer.

## Remembered by the main window

| UI | JSON property | Default | Description |
|---|---|---|---|
| Folder arrows in the entry tree | `CollapsedFolders` | `[]` | Folders collapsed in the entry tree, restored at start. Written when the app closes. |
| − / + above the entry tree (<kbd>Ctrl</kbd>+<kbd>Plus</kbd> / <kbd>Minus</kbd> / <kbd>0</kbd>) | `TreeZoom` | `1.0` | Size of the entry tree rows, `0.8` to `1.6`; values outside the range are read as the nearest valid size. |
| Divider between the list and the details pane (double-click resets) | `ListPaneWidth` | `0.4` | Width of the entry list as a share of the list and details panes, `0.1` to `0.9`. Written when the app closes. |
| Tree context menu → New smart group… | `SmartGroups` | `[]` | Your [smart groups](../../guides/smart-groups/): id, name, folder, `All`/`Any` and rules (field, operator, value). Personal: never written to the shared database. |
| Smart group arrows in the entry tree | `CollapsedSmartGroups` | `[]` | Ids of the smart groups collapsed in the entry tree. Written when the app closes. |
| Pin (star, <kbd>Ctrl</kbd>+<kbd>D</kbd>) | `PinnedEntryIds` | `[]` | Ids of the entries you pinned. Personal: never written to the shared database. |
| (connecting) | `RecentEntryIds` | `[]` | Ids of the last 10 entries you connected to, most recent first. Personal. |
| Tree context menu → Order | `TreeOrder` | `"Name"` | `"Name"` sorts the entry tree by name, `"Manual"` uses your own order (`ManualOrder`). |
| Move up / Move down (<kbd>Alt</kbd>+<kbd>↑</kbd> / <kbd>Alt</kbd>+<kbd>↓</kbd>) | `ManualOrder` | `[]` | Your own order of the entry tree: entry ids and `folder:<path>`, earlier first among siblings. Personal: never written to the shared database; kept while the tree is sorted by name. |
| Entry editor → Display: monitors, **Use my own display settings on this PC**; Local resources: **Use my own local resources on this PC** | `PersonalRdp` | `{}` | By entry id: `OwnDisplay`, `OwnResources`, `Monitors` (the monitors you pick, by position and size: `X`, `Y`, `Width`, `Height`) and the `.rdp` lines kept for you on this PC (with `OwnDisplay` the display page; with `OwnResources` remote audio, microphone, local drives, printers, clipboard and smart cards). Personal: never written to the shared database. |
| File transfer → Copy over | `TransferMethod` | `0` | `0` Remote Desktop (port 3389), `1` Network share (port 445). The last choice. |
| File transfer → Folder on the server | `TransferServerFolder` | `%USERPROFILE%\Downloads` | Folder on the server for transfers through Remote Desktop, as the server sees it. The last one used. |
| File transfer → Chunk size | `TransferChunkSizeMiB` | `4` | MB read and recorded at a time by new transfers: `1`, `2`, `4`, `8` or `16`. Bigger is usually faster over slow links; smaller loses less after a dropped connection. |
| File transfer → Files that already exist | `TransferExistingFiles` | `0` | `0` Fail, `1` Replace, `2` Skip (copy only files not there yet). The last choice. |
| File transfer → Start the copy for me | `TransferAutoStart` | `true` | Remote Desktop transfers connect in Harbor's transfer window, which starts the copy in the session; `false` opens Remote Desktop Connection and you start it. |
| File transfer → Folder on the host | `TransferRemoteFolder` | `C$\Users\Public\Downloads` | Folder that [file transfers](../../guides/file-transfer/) start in: relative to `\\<host>\`, or a full UNC path. The last one used. |

## Validation

The dialog refuses to save when:

- shared storage is selected without a server, database name or (for a SQL login) user name — or, when editing the
  raw string, without a connection string,
- the database should be created but that fails (untick the option to save anyway),
- AD-group protection is selected without a descriptor,
- Entra ID is selected without a client ID,
- *No sign-in* is selected without a name,
- the heartbeat is more than half of the presence timeout.

## Example `settings.json`

```json
{
  "StorageMode": "Remote",
  "RemoteProvider": "SqlServer",
  "RemoteConnectionStringProtected": "AQAAANCMnd8BFdERjHoAwE/Cl+sBAAAA…",
  "RemoteKeyScheme": "dpapi-ng",
  "RemoteKeyConvert": false,
  "RemoteKeyDescriptor": "SID=S-1-5-21-1004336348-1177238915-682003330-5126",
  "RemoteAutoMigrate": false,
  "RemoteSyncIntervalSeconds": 60,
  "AuthMode": "Windows",
  "EntraClientId": null,
  "EntraTenantId": "organizations",
  "AnonymousName": null,
  "PresenceTtlSeconds": 120,
  "PresenceHeartbeatSeconds": 45,
  "KeepCredentialAfterLaunch": false,
  "ConfirmProductionConnect": true,
  "ConnectInHarborWindow": false,
  "Theme": "System",
  "UiScale": 1.0,
  "CollapsedFolders": [ "Lab" ],
  "TreeZoom": 1.0,
  "ListPaneWidth": 0.4,
  "SmartGroups": [
    {
      "Id": "0f6d8a52-3b1e-4c1a-9d55-7c2f4e8b1a90",
      "Name": "SQL servers",
      "Folder": "Production",
      "Match": "All",
      "Rules": [ { "Field": "Host", "Operator": "StartsWith", "Value": "sql-" } ]
    }
  ],
  "CollapsedSmartGroups": [],
  "PinnedEntryIds": [ "5b0c3f0e-2f63-4a5e-9a4f-1f0c2a8e7d11" ],
  "RecentEntryIds": [ "5b0c3f0e-2f63-4a5e-9a4f-1f0c2a8e7d11", "c2a1f1d4-8e0b-4f7e-b7a1-3b6d2c9e4a20" ]
}
```
