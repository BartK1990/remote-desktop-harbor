---
title: Connecting
description: What happens when you launch an entry, and how credentials reach Remote Desktop safely.
---

Activate an entry with **Connect as &lt;account&gt;**, a double-click, or <kbd>Enter</kbd> in the list. The button
names the account it connects with. For an entry with
[several accounts](../managing-entries/#several-accounts-per-entry), activate an account row — or pick the account
from the arrow next to the button — to connect as that account; the entry row connects with the default account. By
default the standard Windows Remote Desktop client (`mstsc.exe`) opens as **its own normal window**, so you can move,
full-screen or close it like any other Remote Desktop session. Connections can also open in
[Harbor's own window](#harbors-remote-desktop-window), which you can maximize without full screen.

## Harbor's Remote Desktop window

Harbor can open a connection in a window of its own, like the one used for
[file transfers](../file-transfer/): a normal window you can resize, snap or **maximize without going full screen**
(the taskbar and your other windows stay where they are). The **remote resolution follows the window**: when you resize
or maximize it, the remote desktop is resized to exactly the window's size once the window has settled: nothing changes
while you drag the border, and about 1.5 seconds after you let go (or maximize or restore it) the desktop takes the new
size, so a few quick changes cause one resize. Moving the window to a screen with another scale keeps text the same
size. Harbor checks that the session really took the new size and asks again when it did not (a session that has just
signed in, or is still busy with the previous resize, can ignore a request); while it keeps another size, the picture
is scaled to fit the window until it catches up.

- **Shift+Enter** in the list, or **Connect in Harbor window** in the right-click menu or the **More** menu, opens the
  selected entry there once.
- To use it for every connection, turn on **Settings → Remote Desktop → Open connections in a Harbor window**. Connect,
  double-click and <kbd>Enter</kbd> then open Harbor's window, and the same menu item reads
  **Connect in Remote Desktop Connection** for when you want mstsc.

The window uses the entry's host, port, account and password (handed to the Remote Desktop control in memory only;
no credential is written to Credential Manager), and these of its RDP settings: fixed desktop size, dynamic
resolution, smart sizing, colour depth, audio and recording, clipboard, printers, smart cards, *all* drives, where
Windows key combinations apply, automatic reconnection, server authentication and administrative session. The
entry's full screen and multiple monitors settings are ignored — it opens as a window, and you switch it to full
screen when you want (below). A selection of single drives is not shared in this window;
use mstsc for that.

- With **dynamic resolution off** and a fixed size in the entry, the desktop keeps that size (scaled to the window if
  the entry turns smart sizing on).
- Servers older than Windows 8.1 / Server 2012 R2 cannot change the size of a session: the picture is scaled to the
  window instead, and the next connection starts at the window's size. A server that refuses for a while is asked
  again the next time you resize the window.
- **Full screen and back.** Once signed in, press <kbd>Ctrl</kbd>+<kbd>Alt</kbd>+<kbd>Break</kbd>, or open the window
  menu (<kbd>Alt</kbd>+<kbd>Space</kbd>, or right-click the title bar) and choose **Full screen**. The session fills
  the screen the window is on, with the usual Remote Desktop bar at the top of the screen; click **Restore** on that
  bar, or press <kbd>Ctrl</kbd>+<kbd>Alt</kbd>+<kbd>Break</kbd> again, to get the window back. With dynamic
  resolution the remote desktop takes the screen's size, and the window's size again when you come back.
- Closing the window disconnects; the session stays on the server, as with mstsc. Signing out in the session closes
  the window. After a dropped connection the window shows the reason and a **Reconnect** button.
- Entries behind a **Remote Desktop Gateway**, and PCs without the Remote Desktop control, always open in mstsc.
- Presence and the takeover and production questions work as for mstsc.

## Quick connect

Press <kbd>Ctrl</kbd>+<kbd>K</kbd> (or click **Quick connect…** in the middle of the title bar) and type a few
letters. Every word must match the
name, host, user or folder, so `prod sql` finds the SQL servers in a *Production* folder. Results include each
additional account of an entry, show the environment tag and who is connected, and list pinned and recently used
entries first; with nothing typed, the palette shows your pinned and recent entries.

- <kbd>↑</kbd>/<kbd>↓</kbd> pick a result, <kbd>Enter</kbd> (or a double-click) connects with it.
- <kbd>Shift</kbd>+<kbd>Enter</kbd> only selects it in the list.
- <kbd>Ctrl</kbd>+<kbd>Shift</kbd>+<kbd>C</kbd> / <kbd>U</kbd> / <kbd>H</kbd> copy its password / user name / host,
  <kbd>F2</kbd> edits it — without connecting.
- <kbd>Esc</kbd> or a click outside closes the palette.

![Quick connect palette over the main window: the query "app0" with matching entries, one account row, environment tags and an in-use marker.](../../../assets/screenshots/quick-connect.png)

## Production entries

Connecting to an entry tagged **PROD** (a folder named *Production*, *Prod*, *PRD* or *Live*, see
[environment tags](../managing-entries/#the-folder-tree)) asks first, naming the entry, its folder and the account,
so a slip of <kbd>Enter</kbd> never opens a production server: in this question (and in the one about taking over
a session, or deleting an entry) **Cancel** is the default, so <kbd>Enter</kbd> and <kbd>Esc</kbd> cancel — click
**Connect** or press <kbd>Tab</kbd> to it. If the connection would also take over someone's session, that question
mentions production instead — you are asked once. Turn it off under
**Settings → Remote Desktop → Ask before connecting to a production (PROD) entry**.

## What happens under the hood

1. **A temporary `.rdp` file is built** in the data folder's `tmp` directory from:
   - the app's defaults (below),
   - the entry's own RDP settings (RDP connections only),
   - the app-managed keys `full address` and `username`.

   Password keys are always stripped — the file never contains a secret. The file is named after the entry, e.g.
   `Web 01.rdp`, because Remote Desktop Connection titles its window with the file name and the host — *Web 01 -
   10.0.0.5 - Remote Desktop Connection* — so you can tell the windows apart. (Dots in the name are written as a
   look-alike character, as Remote Desktop Connection would cut the name at a dot.)
2. **The password goes to Windows Credential Manager** as a domain credential named `TERMSRV/<host>`, which is where
   `mstsc.exe` looks for saved credentials. It is never passed on a command line (where other processes could read
   it) and never written to the `.rdp` file.
3. **`%SystemRoot%\System32\mstsc.exe <file>.rdp` is started.**
4. **After 30 seconds** the temporary file is deleted and — unless you chose to keep it — the credential is removed
   again. The credential is stored with *session* persistence, so even if Harbor crashes it never survives logoff.
   Leftover `.rdp` files from a crash are swept at the next start.

All accounts of one host share the `TERMSRV/<host>` credential. Connecting as a second account within those
30 seconds is safe: an earlier connection's cleanup never removes the newer credential, and connecting as an account
without a stored password first removes the credential just written for another account, so Remote Desktop
prompts instead of signing you in as the wrong user.

### Default RDP settings

| Setting | Value | Meaning |
|---|---|---|
| `screen mode id` | `2` | Full screen |
| `use multimon` | `0` | Single monitor |
| `prompt for credentials` | `0` | Use the saved credential |
| `authentication level` | `2` | Warn if server authentication fails |
| `redirectclipboard` | `1` | Clipboard redirection on |
| `autoreconnection enabled` | `1` | Reconnect automatically after network drops |

An RDP connection entry can override any of these in its **RDP settings**.

## Keeping the credential

**Settings → Remote Desktop → Keep the password in Windows Credential Manager after connecting**

| | Off (default) | On |
|---|---|---|
| Credential lifetime | Removed ~30 s after launch; never survives logoff | Kept (local-machine persistence) |
| Reconnect from the mstsc window later | May prompt for the password | Works without Harbor |
| Exposure | Minimal | Password stays in your Credential Manager |

With the credential kept, an entry's accounts still share one `TERMSRV/<host>` credential: connecting as an account
that has no stored password may reuse the kept credential of another account. Store a password for every account,
or leave the setting off.

## Connecting to an entry that is in use

With a shared database, an entry another team member is connected to shows a dot and their name in the list. Connecting
with the **same account** asks for confirmation first, because your connection would take over their session.
Connecting with another account of the entry does not ask — Windows Server runs the sessions side by side. See
[Session presence](../../team/session-presence/).

![Confirmation dialog "Connection in use" naming the other user, their machine and start time, with Yes and No buttons.](../../../assets/screenshots/inuse.png)

## When Remote Desktop still asks for a password

Windows Defender Credential Guard does not stop the app from signing you in. Some environments still block saved
credentials for Remote Desktop through the *Allow delegating saved credentials* group policy; Remote Desktop then
prompts as usual — use **Copy password** (<kbd>Ctrl</kbd>+<kbd>Shift</kbd>+<kbd>C</kbd>) and paste.

Remote Desktop may also show a *“Caution: Unknown remote connection”* warning before connecting, because the
connection file is not signed. Choose the local resources to share and select **Connect**; this warning is not a
password prompt.

More in [Troubleshooting](../../reference/troubleshooting/).
