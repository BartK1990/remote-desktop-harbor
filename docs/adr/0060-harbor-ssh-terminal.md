# ADR-0060: Harbor's own SSH terminal: the exe as a console process that joins SSH.NET to a VT console

* Status: Accepted
* Date: 2026-12-09
* Requirements: FR-79, FR-83, NFR-07, NFR-12

## Context

ADR-0059 opens SSH connections in Windows OpenSSH and hands the password over with `SSH_ASKPASS`. That needs
`SSH_ASKPASS_REQUIRE`, i.e. OpenSSH 8.4+; the OpenSSH that comes with Windows 10 is 8.1, so there the user has to type
or paste the password. Shipping or downloading a newer ssh.exe is a binary to keep up to date and a supply-chain risk.

## Options considered

1. Type the password into ssh's console (`AttachConsole` + `WriteConsoleInput` once a prompt is seen) — keeps ssh.exe,
   but depends on reading the screen and on timing.
2. A terminal emulator in a WPF window — full control, but a VT parser and renderer is a large, risky component.
3. **The console as the terminal:** since Windows 10 1809 the console (conhost, and Windows Terminal through ConPTY)
   interprets VT sequences on output and produces them for keys on input. The app only has to pump bytes between the
   console and an SSH.NET shell channel and forward size changes.

## Decision

Option 3, as the default (`SshTerminal = Harbor`); OpenSSH stays available in Settings and is always used for
**Agent / default keys**, which SSH.NET cannot serve.

* Connect starts `RemoteDesktopHarbor.exe` with two environment variables (pipe name, one-time token). Seeing them,
  `Program.Main` runs the terminal instead of WPF: `AllocConsole`, fetch the launch (host, port, user, options, secret)
  over the current-user-only pipe, SSH.NET sign-in, `CreateShellStream("xterm-256color", cols, rows, …)`, then two
  loops (console input bytes → channel; channel → console output) and a size poll (`ChangeWindowSize`).
* The console: code page 65001, `ENABLE_VIRTUAL_TERMINAL_PROCESSING` on output; on input
  `ENABLE_VIRTUAL_TERMINAL_INPUT` without line input, echo or processed input, so Ctrl+C reaches the server.
* Host keys: the app checks and asks (ADR-0059) before starting the process; the process accepts only a key that the
  known hosts files then hold, so a key swapped in between is refused.
* A separate process per session: a process has one console, and a crash in one session never takes the app down.

## Consequences

* The password is handed over on every supported Windows, no ssh.exe needed. Windows 8.1 / Server 2012 R2 consoles do
  not understand VT sequences (NFR-07, best effort): there OpenSSH should be chosen.
* No `~/.ssh/config`, jump hosts, port forwarding or agent in Harbor's terminal; those users choose OpenSSH.
* Behaviour that needs hands-on checks on Windows: special keys (function keys, Alt combinations), resizing and wide
  characters in both conhost and Windows Terminal.
