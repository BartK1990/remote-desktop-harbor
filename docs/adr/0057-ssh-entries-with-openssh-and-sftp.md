# ADR-0057: SSH entries open Windows OpenSSH with an askpass hand-off; files go through SSH.NET SFTP

* Status: Accepted
* Date: 2026-12-09
* Requirements: FR-03, FR-77, FR-78, FR-79, FR-80, FR-81, NFR-12

## Context

Users keep Linux servers and network devices next to their Windows hosts and want them in the same catalog: open
an SSH terminal with the stored credentials, and browse, upload and download files over SFTP. Until now such hosts
could only be kept as **Other** entries (ADR-0033), which are never opened.

Constraints: no installation and no admin rights (NFR-02), no plaintext secret on a command line or on disk (NFR-12),
`Harbor.Core` stays OS-neutral and testable on Linux, and no schema change if it can be avoided (old clients share the
database).

## Options considered

1. **A fourth entry kind** vs. a flag on RDP entries. A flag would mix two protocols in one item and every RDP code
   path (`.rdp` file, transfer window, Harbor window) would need to skip it. A separate kind (`Kind` = 3) is a separate
   item in the tree, as asked, needs no schema change, and RDP code keeps using `CanLaunch`, which stays false for SSH.
2. **Terminal:** embed a terminal emulator (SSH.NET shell + a VT renderer) — large, and never as good as Windows
   Terminal / conhost; **PuTTY** `-pw` — puts the password on the command line, and PuTTY is not on every PC;
   **Windows OpenSSH `ssh.exe`** — ships with Windows 10 1809+ / 11, runs in the user's default terminal, but only
   reads the password from the console or from an `SSH_ASKPASS` program.
3. **Password hand-off to ssh.exe:** typing into the console (fragile, may type into the wrong window); a temporary
   askpass script holding the password (plaintext on disk); **the app as its own askpass helper** that fetches the
   secret over a named pipe restricted to the current user, authenticated with a random one-time token passed in the
   child's environment (not the command line). The token is not a secret worth anything once the launch is over.
4. **Host keys:** let ssh.exe ask on first connect (TOFU in a console; but the SFTP explorer, using a library, would
   have its own, different trust store), or **check in the app first** with the same files ssh uses, then run ssh with
   `StrictHostKeyChecking=yes`, so both see the same keys and the question is the app's own dialog with Cancel as the
   default (FR-53).
5. **SFTP:** reuse the SMB copier (`ResumableFileCopier`, ADR-0039) through `ITransferFileSystem` — its paths are
   Windows paths on both sides and its journal ties into the share connector; or a **small SFTP copier** over
   **SSH.NET** (MIT, pure managed, cross-platform) that keeps the `.harbor-part` convention and resumes from the
   partial file's length after a reconnect.

## Decision

* `EntryKind.Ssh = 3`, default port 22. SSH options are `ssh …` lines in the existing settings text column. Private
  keys are referred to by path, never imported or stored by the app.
* Connect runs `ssh.exe` (configurable path) with arguments from `SshCommandLine` (pure, tested) and
  `SSH_ASKPASS=<RemoteDesktopHarbor.exe>`, `SSH_ASKPASS_REQUIRE=force` and the pipe name and token. Started that way, the
  exe does not start the UI: it sends `{token, prompt}` over the pipe, prints the answer for ssh and exits. The app
  answers one password/passphrase prompt with the stored secret, asks the user for any other prompt, and closes the
  pipe when ssh exits or after 2 minutes. ssh older than 8.4 ignores `SSH_ASKPASS_REQUIRE` and asks in its console.
* Before signing in, `SshHostKeyCheck` (SSH.NET, `none` authentication so no credential is sent) reads the host key and
  checks it with `KnownHosts` (pure, tested) against the app's `ssh\known_hosts` and `~/.ssh/known_hosts`. New keys are
  appended to the app's file only.
* A new OS-neutral project **`Harbor.Ssh`** holds the SSH.NET code (host key check, SFTP session and copier), so
  `Harbor.Core` keeps no third-party dependency and the library is only loaded when SSH is used.

## Consequences

* SSH needs no installation on Windows 10 1809+ / 11. With the inbox OpenSSH of Windows 10 (8.1) the password is typed
  in the console (Copy password helps); a newer OpenSSH (Windows 11 24H2, or one named in Settings) gets it
  automatically.
* Older Harbor versions read `Kind` 3 as an unknown kind and would try to open it with Remote Desktop; teams sharing a
  database should update together. Backups restore unknown kinds as *Other* (FR-68), so a backup of a newer version
  stays readable.
* SFTP copies do not survive an app restart (no journal); they survive dropped connections. A journal like FR-61 can be
  added later.
* `BouncyCastle.Cryptography` comes with SSH.NET; both are MIT and listed in `THIRD-PARTY-NOTICES.md`.
