---
title: SSH and SFTP
description: Keep SSH hosts next to your Remote Desktop entries, open them in Windows OpenSSH and browse their files over SFTP.
---

Linux servers, network devices and anything else you reach with SSH can live in the same catalog as your Remote
Desktop entries. An **SSH connection** is its own kind of entry, with a terminal icon in the list; it is never opened
with Remote Desktop.

## Creating an SSH entry

Click **New**, choose **SSH** as the type, and fill in the host, the port (22 by default — switching the type between
SSH and Remote Desktop swaps 22 and 3389 while the port still has the other default), the user name and the password.
SSH user names have no domain: `DOMAIN\user` is kept as typed. Additional [accounts](../managing-entries/) work as for
any entry.

The **SSH** tab chooses how you sign in:

| Authentication | What is used |
|---|---|
| **Password** (default) | The entry's (or account's) password. |
| **Private key file** | An OpenSSH or PEM private key on this PC (**Browse…**). The password, if you store one, is the key's passphrase. |
| **Agent / default keys** | Your SSH agent and the keys in `%USERPROFILE%\.ssh`; the password is not used. The file explorer uses the default key files (it cannot reach the agent). |

Harbor stores only the **path** of a key file, never the key itself. Keep key files protected with a passphrase.

## Opening a terminal

**Connect** (the button, a double-click or <kbd>Enter</kbd>) opens **Harbor's terminal** by default: a console window —
Windows Terminal, if that is your default terminal — that Harbor itself connects. It works on every Windows version with
a modern console (Windows 10 1809 or newer) and needs no `ssh.exe`. The password never goes on a command line or to
disk: the terminal fetches it from Harbor over a connection only your Windows account can open, protected by a one-time
token. Every key, <kbd>Ctrl</kbd>+<kbd>C</kbd> included, goes to the server, and the window follows the size of the
console. Any other question (a one-time code, the password again after a wrong one) is asked in the console. When the
session ends the window says so and closes on a key press.

Harbor's terminal has no `~/.ssh/config`, jump hosts, port forwarding or SSH agent. For those, choose **OpenSSH
(ssh.exe)** under **Settings → SSH → Open SSH connections in** (it applies at once). Entries set to **Agent / default
keys** always open in OpenSSH. On **Windows 8.1** or Server 2012 R2 the console does not understand terminal sequences:
choose OpenSSH there.

With OpenSSH, **Windows OpenSSH** (`ssh.exe`) opens in its own console window. The host, port, user name and key file are
passed as arguments; **the password never is**. Instead, ssh runs Harbor as its *askpass* helper: Harbor answers the
password or passphrase prompt from memory over the same kind of protected connection. Any other question appears in a
Harbor input box. This needs **OpenSSH 8.4 or newer** (Windows 11 24H2 ships 9.5). The OpenSSH of Windows 10 (8.1) asks
for the password in the console instead: use **Copy password** (<kbd>Ctrl</kbd>+<kbd>Shift</kbd>+<kbd>C</kbd>) and paste
it with a right-click. To use another ssh client, set **Settings → SSH → SSH client** to its `ssh.exe` (for example from
a newer Win32-OpenSSH release).

Connecting to a production entry asks first, and the entry shows as in use while the terminal window is open — but there is
no takeover question, since SSH servers run sessions side by side.

## Host keys

Before the terminal or the file explorer signs in, Harbor reads the server's **host key** and looks it up in its own
`ssh\known_hosts` (in the [data folder](../../reference/data-and-files/)) and in your `%USERPROFILE%\.ssh\known_hosts`.

- A **known** key connects without a question.
- An **unknown** host asks *Trust this host?* with its key type and `SHA256:` fingerprint; compare it with the one the
  server's administrator gives you (`ssh-keygen -lf /etc/ssh/ssh_host_ed25519_key.pub` on the server). **Trust and
  connect** adds the key to Harbor's file.
- A **changed** key is refused with a warning that names the old and new fingerprints. It can mean the server was
  reinstalled — or that someone is intercepting the connection. Only replace the key when you know why it changed.

Harbor's terminal accepts only a key those files hold, and OpenSSH runs with `StrictHostKeyChecking=yes` and both files, so both trust exactly the keys Harbor does.

## Browsing files (SFTP)

**Browse files (SFTP)…** in the details pane, the **More** menu or the right-click menu (or
<kbd>Ctrl</kbd>+<kbd>Shift</kbd>+<kbd>T</kbd> on an SSH entry) opens a file explorer window for the selected entry and
account:

- Type a path and press <kbd>Enter</kbd>, or use **Up**, **Home** and **Refresh**. Double-click a folder to open it.
- **Upload files…**, **Upload folder…** or drop files and folders from Explorer to copy them into the current folder.
- Select files or folders and click **Download…** to copy them, with their contents, to a folder on this PC.
- **New folder…**, **Rename…** (<kbd>F2</kbd>) and **Delete** (<kbd>Del</kbd>, asks first) change the server. A symbolic link is renamed or deleted itself, never what it points to.
- **If a file exists** chooses **Fail**, **Skip** or **Replace**, as in [file transfer](../file-transfer/).
- The **−** and **+** buttons next to the path (or <kbd>Ctrl</kbd>+<kbd>Minus</kbd> / <kbd>Ctrl</kbd>+<kbd>Plus</kbd>,
  or <kbd>Ctrl</kbd>+mouse wheel over a list) make the items smaller or bigger, from 70 % to 150 %. Click the size
  between them, or press <kbd>Ctrl</kbd>+<kbd>0</kbd>, to go back to 100 %. The size applies to every file explorer
  window and is remembered.

Copies are listed at the bottom with their progress and speed. Each file is written as `<name>.harbor-part` and renamed
when complete. When the connection drops, Harbor reconnects and continues from where the partial file ends, for up to
10 minutes; **Cancel** deletes the partial file. Right-click a copy and choose **Open location in File Explorer** to
see its file on this PC (the downloaded file, or the file you uploaded).
