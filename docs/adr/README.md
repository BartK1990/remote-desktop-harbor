# Architecture Decision Records

Each ADR captures one significant decision: its context, the options considered, the choice and its consequences.
ADRs are immutable once accepted; to change a decision, write a new ADR that supersedes the old one.
Process: see [spec/README.md](../spec/README.md).

| ADR | Title | Status |
|---|---|---|
| [0001](0001-record-architecture-decisions.md) | Spec-driven development with ADRs | Accepted |
| [0002](0002-ui-framework-wpf-net10.md) | UI framework: WPF on .NET 10 | Accepted |
| [0003](0003-portable-self-contained-distribution.md) | Distribution: portable self-contained win-x64 exe, no install | Accepted |
| [0004](0004-data-access-ado-dapper-providers.md) | Data access: ADO.NET + Dapper with pluggable SQL providers | Accepted |
| [0005](0005-secret-encryption-envelope.md) | Secret encryption: AES-GCM envelope, DEK bound to user + machine with DPAPI | Accepted |
| [0006](0006-shared-vault-key-protection.md) | Shared vault key: DPAPI-NG to an AD group, passphrase fallback | Accepted, amended by 0016 |
| [0007](0007-remote-store-with-offline-cache.md) | Remote store as source of truth with local read-only offline cache | Accepted |
| [0008](0008-launch-mstsc-with-credential-manager.md) | Launch mstsc.exe, hand credentials over via Credential Manager | Accepted (amended by 0035, 0045) |
| [0009](0009-identity-windows-and-entra-id.md) | Identity: Windows account by default, Entra ID via WAM broker | Accepted |
| [0010](0010-session-presence-heartbeat-ttl.md) | Session presence: heartbeat records with server-clock TTL | Accepted |
| [0011](0011-ci-release-pipeline.md) | CI and release on GitHub Actions, win-x64 | Accepted (signing added by 0036) |
| [0012](0012-microsoft-store-readiness.md) | Microsoft Store readiness via MSIX packaging later | Accepted |
| [0013](0013-documentation-site-starlight.md) | Documentation site: Astro Starlight on GitHub Pages | Accepted |
| [0014](0014-database-connection-form.md) | Shared database configured by form fields via the provider; optional database creation | Accepted |
| [0015](0015-anonymous-named-mode.md) | Optional no-sign-in mode with a user-entered name | Accepted |
| [0016](0016-sign-in-vault-key-protection.md) | Shared vault key protected by verified sign-in (no passphrase); one-time conversion | Accepted |
| [0017](0017-compact-folder-tree.md) | Compact folder tree for the entry list | Accepted |
| [0018](0018-database-sign-in-opens-vault.md) | Database sign-in alone opens a `sign-in` vault (no app sign-in required) | Accepted |
| [0019](0019-multiple-accounts-per-entry.md) | Several user accounts per entry in a child table; the entry's own account stays the default | Accepted |
| [0020](0020-wpf-ui-library.md) | Fluent look with WPF UI (lepoco) instead of the built-in WPF Fluent theme | Superseded by 0021 |
| [0021](0021-keep-built-in-fluent-theme.md) | Keep the built-in WPF Fluent theme (WPF UI reverted) | Accepted |
| [0022](0022-rdp-settings-form.md) | RDP settings edited as a form over the stored `.rdp` text | Accepted |
| [0023](0023-tabbed-settings-dialog.md) | Settings dialog on tabs with compact, paired fields | Accepted (amended by 0027) |
| [0024](0024-tabbed-entry-editor.md) | Entry editor on tabs with compact, paired fields | Accepted (amended by 0027) |
| [0025](0025-theme-tokens.md) | Harbor colour and type tokens on top of the built-in Fluent theme | Accepted |
| [0026](0026-main-window-layout.md) | Main window laid out for keyboard-driven engineers | Accepted |
| [0027](0027-side-navigation-dialogs.md) | Side navigation in the editor and Settings; theme chosen in Settings | Accepted |
| [0028](0028-quick-connect-tags-pins.md) | Quick connect palette, environment tags from folder names, personal pins and recents | Accepted |
| [0029](0029-app-title-bar.md) | The app draws its own narrow title bar; production entries ask before connecting | Accepted |
| [0030](0030-app-message-box.md) | The app's own message box; risky confirmations default to Cancel | Accepted |
| [0031](0031-screenshots-from-ci.md) | Documentation screenshots captured from the real app in CI | Accepted |
| [0032](0032-import-remote-desktop-manager-csv.md) | Import from a Remote Desktop Manager CSV export | Accepted |
| [0033](0033-other-entry-kind.md) | A third entry kind, Other, for credentials of non-RDP systems | Accepted |
| [0034](0034-entry-list-zoom.md) | Entry list size: zoom the tree rows, with a reset to 100 % | Accepted |
| [0035](0035-generic-termsrv-credential.md) | Password handed to mstsc as a generic `TERMSRV/<host>` credential (works under Credential Guard) | Accepted |
| [0036](0036-code-signing-signpath.md) | Release exes code-signed through SignPath Foundation | Superseded by 0037 |
| [0037](0037-code-signing-withdrawn.md) | Code signing withdrawn: releases stay unsigned for now | Accepted |
| [0038](0038-local-only-entries-in-shared-mode.md) | Entries kept on this PC only while using a shared database, movable both ways | Accepted |
| [0039](0039-resumable-file-transfer.md) | Built-in file transfer over SMB that resumes after dropped connections | Accepted |
| [0040](0040-smart-groups.md) | Smart groups: rule-based virtual groups in the entry tree, kept in personal settings | Accepted |
| [0041](0041-file-transfer-through-remote-desktop.md) | File transfer through the Remote Desktop connection (port 3389 only) | Accepted |
| [0042](0042-transfer-window-starts-the-copy.md) | Harbor's transfer window (Remote Desktop ActiveX) starts the copy in the session; 1 MiB chunks | Accepted |
| [0043](0043-version-in-code.md) | The version lives in `Directory.Build.props`; the release tag must match it | Accepted |
| [0044](0044-transfer-window-confirms-the-start.md) | The transfer window confirms that the copy started in its own session (nested full-screen Remote Desktop) | Accepted |
| [0045](0045-resizable-harbor-rdp-window.md) | Connections can open in Harbor's resizable Remote Desktop window; resolution follows the window | Accepted |
| [0046](0046-encrypted-backup-file.md) | Backups are one passphrase-encrypted file (PBKDF2 + AES-256-GCM), restored like an import | Accepted |
| [0047](0047-own-sessions-always-listed.md) | The app always lists its own Remote Desktop sessions as active, also in local mode and offline | Accepted |
| [0048](0048-delete-shown-entries.md) | Several entries are deleted by deleting the entries the tree shows (search and filter), not by multi-selection | Accepted |
| [0049](0049-bulk-delete-never-shared.md) | Deleting the shown entries never deletes from the shared database; shared entries go one at a time | Accepted |
| [0050](0050-transfer-progress-of-the-whole.md) | Transfers of several files are one row with the progress, speed and time left of the whole | Accepted |
| [0051](0051-faster-resumable-copies.md) | Resumable copies save progress every second or two, not after every chunk, and read ahead | Accepted |
| [0052](0052-personal-manual-tree-order.md) | The manual order of the entry tree is personal and kept in the settings, not in the database | Accepted |
| [0053](0053-harbor-window-full-screen.md) | Harbor's Remote Desktop window goes full screen with the control's own full screen, as mstsc | Accepted |
| [0054](0054-personal-display-settings.md) | Monitors (by position, not number), and optionally display and local resources, are kept per user and PC | Accepted |
| [0055](0055-framework-dependent-build-without-readytorun.md) | The framework-dependent (`-requires-dotnet10`) build is published without ReadyToRun | Accepted |
| [0056](0056-vector-icons-and-legacy-windows.md) | Icons are vector outlines, not an icon font; Windows 8.1 / Server 2012 R2 are best effort, with System resolved to Light/Dark there | Accepted |
| [0057](0057-confirmed-session-resize.md) | Harbor's Remote Desktop window confirms each session resize and asks again | Accepted |
| [0058](0058-app-wide-text-and-icon-size.md) | App-wide text and icon size with one shared layout transform | Accepted |
| [0059](0059-ssh-entries-with-openssh-and-sftp.md) | SSH entries open Windows OpenSSH with an askpass hand-off; files go through SSH.NET SFTP | Accepted |
| [0060](0060-harbor-ssh-terminal.md) | Harbor's own SSH terminal: the exe as a console process that joins SSH.NET to a VT console | Accepted |
