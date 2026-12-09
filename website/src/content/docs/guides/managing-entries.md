---
title: Managing entries
description: Create, edit, organise, search, copy and delete connection entries.
---

Every item in the catalog is an **entry**. The main window shows the entries on the left in a compact folder tree,
and the details of the selected entry on the right.

![Main window: search box and toolbar at the top, compact folder tree of entries on the left, details and actions of the selected entry on the right, status bar at the bottom.](../../../assets/screenshots/main.png)

## Entry kinds

| Kind | Stores | Connecting uses |
|---|---|---|
| **RDP connection** | Host, port, credentials **and** additional `.rdp` settings | Default settings + the entry's own `.rdp` settings |
| **Credentials only** | User name and password, optional host | Default settings only |
| **Other** | User name and password, optional host and port of a system you don't reach with Remote Desktop (VNC, web portal, VPN…) | Never launched — copy the host, user name and password instead |

Pick the kind with the switch at the top of the editor's **General** section. You can switch it later; the RDP
settings sections (**Display**, **Local resources**, **Connection**) are only shown for RDP connections.

## Fields

The editor lists its sections on the left: **General** for the fields below, **Accounts** for
[additional accounts](#several-accounts-per-entry), and **Display**, **Local resources** and **Connection** for the
[RDP settings](#rdp-settings) (<kbd>Ctrl</kbd>+<kbd>Tab</kbd> moves between them). **Save**
(<kbd>Ctrl</kbd>+<kbd>S</kbd>) checks the entry first: a problem is shown at the bottom, and the editor opens the
section with the problem and puts the cursor in the field.

![The entry editor, General section: Type, Name and Folder, Host and Port, Domain and User name, Password and Notes.](../../../assets/screenshots/editor.png)

| Field | Notes |
|---|---|
| **Name** | Required. Shown in the list. |
| **Folder** | Optional. Type a new name or pick an existing one. Use `/` (or `\`) for sub-folders, e.g. `Production/Web`. |
| **Host** / **Port** | Host name or IP address (IPv6 literals like `[fe80::1]` work). Port defaults to `3389`. Paste `host:port` into **Host** and it is split into both fields when you save (unless you typed another port). An entry without a host cannot be launched, but you can still copy its credentials. |
| **Domain** / **User name** | Combined as `DOMAIN\user`. Type `DOMAIN\user` into **User name** with **Domain** empty and it is split into both fields when you save. If the user name contains `@` (UPN), the domain is not added. |
| **Password** | Optional. Encrypted before it is written to any database. An entry that already has a password shows **Stored, encrypted** with **Replace…** (type a new one) and **Remove** (save without a password); **Keep stored password** undoes either. |
| **Notes** | Free text. Searchable. |
| **Accounts** section | Optional. More users for the same host — see [Several accounts per entry](#several-accounts-per-entry). |
| **Display**, **Local resources**, **Connection** sections | RDP connections only. The common Remote Desktop settings as form fields — see [RDP settings](#rdp-settings). |
| **Other .rdp settings** | RDP connections only, in the **Connection** section under *advanced*. Any other `.rdp` lines in `key:type:value` format, e.g. `gatewayhostname:s:gw.contoso.com`. |

## The details pane

Selecting an entry shows, from top to bottom:

- its folder and kind, the name and the host (with the port when it is not 3389);
- **Connect as &lt;account&gt;** — the account Connect uses. For an entry with several accounts, the arrow next to it
  lists them: pick one to connect with it. Then **Copy password**, **Copy user**, **Edit**, and **⋯** for
  **Copy host** and **Delete…**. Each button shows its [shortcut](../keyboard-shortcuts/);
- the **active sessions** on the entry, with a note whether connecting would take one over
  ([Session presence](../../team/session-presence/));
- **Connection** — host, port, user and password, each with a copy button;
- **RDP profile** — how the connection opens: display, redirected devices, server authentication, admin session
  and how many other `.rdp` settings it has (RDP connections only);
- **Notes**, and who changed the entry last, when, and its version.

## Several accounts per entry

Windows Server lets several people — or one person with several accounts — be connected at once. Instead of
copying an entry for each account, add the accounts to one entry:

1. Open the entry in the editor. The **Domain**, **User name** and **Password** in the **General** section are the
   entry's **default account**.
2. In the **Accounts** section, click **Add account** and fill in the **User name** (required), an optional
   **Domain** — left empty, the entry's domain is used — and an optional **Password**. Each account takes one row;
   add as many as you need. **Remove** deletes one.
3. Save.

![The entry editor, Accounts section: one additional account "ops" with Domain, User name, a stored password ("Stored") with Replace…, Remove, and an Add account button.](../../../assets/screenshots/editor-accounts.png)

In the tree, an entry with additional accounts gets an arrow: expand it to see one row per account, the default
account first. Select an **account row** and **Connect**, **Copy user** or **Copy password** use that account;
with the **entry row** selected they use the default account. The arrow next to **Connect as …** in the details pane
connects with any account without expanding the entry. Double-click or <kbd>Enter</kbd> on an account row
connects as that account.

Every account's password is encrypted on its own, exactly like the default one. In a shared database the accounts
are shared and synced with their entry; deleting the entry deletes its accounts too.

## RDP settings

For an RDP connection the editor shows the usual Remote Desktop options as fields in three sections, like the
*Show options* tabs of the Remote Desktop client:

![The entry editor, Display section: Mode "Window", Resolution 1920 × 1080, Colour depth, and the monitor, resize and smart sizing check boxes.](../../../assets/screenshots/editor-display.png)

| Tab | Settings |
|---|---|
| **Display** | **Mode** (full screen or window), **Resolution** (*Match local screen*, common sizes such as 1920 × 1080, or *Custom…* with a width and height of 200–8192 pixels), **Colour depth**, **Use several monitors** with the monitors to use (see below), update the resolution when the window is resized, scale to fit the window (smart sizing) |
| **Local resources** | **Remote audio** (play here, on the remote computer, or not at all), where **Windows key combinations** apply, microphone, **Clipboard**, **Printers**, **Smart cards**, **All local drives** |
| **Connection** | What to do **if server authentication fails**, reconnect automatically, connect to the administrative (console) session, **Other .rdp settings (advanced)** |

New entries start with the defaults (full screen, clipboard on, warn on authentication problems, …); only the
settings you change are stored. Anything else — a Remote Desktop Gateway, specific drives, … — goes into
**Other .rdp settings (advanced)** in the **Connection** section as ordinary `.rdp` lines; it opens by itself when the entry has such lines.
Settings imported from an `.rdp` file land in the matching fields.

**Full screen on some of your monitors.** With three monitors you can, for example, let a session cover two of them
and keep the third for your own work. Turn on **Use several monitors (full screen)** in the **Display** section;
one check box per monitor of this PC appears, all checked (= all monitors), each named by size, place and Remote
Desktop's number, e.g. *1920 × 1080 · 1st right · no. 5*, left to right as they stand. Uncheck the ones the session
should leave free, and pick monitors that are next to each other. Below them a box lists your monitors the way
Remote Desktop Connection's `mstsc /l` does (e.g. `5: 1920 x 1080; (1920, 0, 3839, 1079)`), so you can see which
number is which screen without leaving the editor.

Those numbers are not fixed — they can jump (e.g. 0, 4, 5) when you plug a monitor into another port or dock — so
Harbor remembers the monitors you picked **by position and size** and looks their numbers up again every time you
connect. If a picked monitor is not there (say, on the road), it is left out; if none is, the session uses all
monitors. The choice applies when the entry opens in Remote Desktop Connection (mstsc); Harbor's own window always
uses one screen. It is **kept for you on this PC**, not in the entry: with a shared database each colleague picks
their own monitors.

**Your own display settings on this PC.** Turn on **Use my own display settings on this PC** at the top of the
**Display** section to keep the whole page — full screen or window, resolution, monitors, dynamic resolution and
smart sizing — for yourself on this PC. The entry keeps its own display settings for everyone else; your other edits
(local resources, connection) are saved in the entry as usual. The details pane then shows *(this PC)* next to the
display summary.

**Your own local resources on this PC.** Likewise, **Use my own local resources on this PC** at the top of the
**Local resources** section keeps remote audio, the microphone, local drives, printers, the clipboard and smart cards
for yourself on this PC (e.g. sound, drives, printers and your smart card reader on your desk PC, nothing on a
laptop). Windows key combinations stay in the entry. These personal settings live in your settings file, so they are not in a backup and do not follow
you to another PC.

See
[RDP settings format](../importing-rdp-files/#rdp-settings-format).

## The folder tree

Each folder and entry is one low row with an icon and its name; folders also show how many entries they contain.
Entry rows show the host on the right in a monospace font, with the port when it is not the default 3389. An entry
in use shows a dot and the name of who is connected instead (hover it for the details). Hover an entry for its user
and host. Entries with
[several accounts](#several-accounts-per-entry) can be expanded to one row per account.

- **Environment tags.** A folder whose name contains *Production*/*Prod*/*Live*, *Staging*/*UAT*/*PreProd*,
  *Test*/*QA*, *Dev* or *Lab*/*Sandbox* gets a **PROD**, **STG**, **TEST**, **DEV** or **LAB** tag; entries in it
  show the tag in the details pane and in quick connect. Rename a folder to change its tag — nothing else to set up.
- **All / In use / ★ Pinned / Recent** above the tree show every entry, only entries someone is connected to, only
  your pinned (favourite) entries, or the last 10 you connected to. With a shared database, **This PC** shows only the
  [entries kept on this PC](../../team/local-entries/). Click the active filter again to go back to **All**. Pin the selected entry with the star in the details pane,
  the context menu or <kbd>Ctrl</kbd>+<kbd>D</kbd>; pinned entries get a small star in the list. Pins and the recent
  list are personal (kept in your settings, not in a shared database); pins are included in a
  [backup](../backup-and-restore/).
- **Smart groups.** Right-click the tree and choose **New smart group…** for a group that lists every entry
  matching your rules (e.g. *host starts with `sql-`* and *environment is PROD*), like smart groups in RDCMan.
  Entries stay in their folders. See [Smart groups](../smart-groups/).
- Click the arrow next to a folder, double-click it, or press <kbd>←</kbd>/<kbd>→</kbd> to collapse or expand it.
- Right-click the tree for **Expand all** and **Collapse all** (and the actions for the selected entry).
- **Your own order.** The tree is sorted by name. To put entries and folders in your own order, right-click the tree
  and choose **Order → Manual** (the menu item shows the order in use: **Order: By name** or **Order: Manual**). Then
  **drag** an entry or folder to where you want it — a line shows where it goes — or select it and use the **↑ / ↓**
  buttons above the tree, <kbd>Alt</kbd>+<kbd>↑</kbd> / <kbd>Alt</kbd>+<kbd>↓</kbd>, or **Move up** / **Move down**
  in the context menu. An entry moves among the entries of its folder, a folder among its sibling folders; folders
  stay before entries, and smart groups first. (To put an entry in another folder, edit its folder.) Moving works
  while no search or filter (other than **All**) narrows the list. Entries you never moved — such as new ones —
  follow by name. **Order → Reset manual order…** puts everything back in name order. The order is personal (kept in
  your settings, not in a shared database) and stays when you switch back to **Order → By name**.
- Folders are matched regardless of case; entries without a folder are listed at the root, after the folders.
- Collapsed folders are remembered the next time you start the app.
- **Row size.** The **−** and **+** buttons above the tree (or <kbd>Ctrl</kbd>+<kbd>Plus</kbd> /
  <kbd>Ctrl</kbd>+<kbd>Minus</kbd>, or <kbd>Ctrl</kbd>+mouse wheel over the tree) make the rows smaller or larger,
  from 80 % to 160 %. The size is shown between the buttons; click it, or press <kbd>Ctrl</kbd>+<kbd>0</kbd>, to go
  back to 100 %. The size is remembered the next time you start the app.
- **List width.** Drag the divider between the list and the details pane to make the list wider or narrower. The
  width is remembered the next time you start the app; double-click the divider to go back to the default width.

## Create

Click **New** (<kbd>Ctrl</kbd>+<kbd>N</kbd>). The new entry starts in the selected folder, or in the folder of the
selected entry.

## Duplicate

To create an entry like an existing one, select it and choose **Duplicate…** in the context menu or the details pane
**⋯** menu (<kbd>Ctrl</kbd>+<kbd>Shift</kbd>+<kbd>D</kbd>). The editor opens on a copy named *&lt;name&gt; (copy)*
with everything of the original — host, port, account and its password, additional accounts and their passwords,
RDP settings and notes — in the same folder. Change what differs (typically the name and host) and save; nothing is
stored if you cancel. With a shared database the copy is shared, like the original, unless you choose
**This PC only** in the editor's **Stored in** choice (its passwords are then encrypted for this PC). In manual order
it is placed right after the original.

## Edit

Select an entry and click **Edit** (<kbd>F2</kbd>). If saving fails because of a validation or database error, the editor reopens
with your input and the error message.

:::note[Concurrent edits]
In a shared database, if someone else saved the same entry after you opened it, your save is rejected with
**Not saved** rather than silently overwriting their change. The app syncs automatically; open the entry again and
re-apply your edit.
:::

## Delete

Select an entry and choose **⋯ → Delete…** in the details pane (or press <kbd>Del</kbd> in the tree), then
confirm. In a shared database the entry is removed for everyone.

To delete **many entries at once**, narrow the list first — type a search or pick a filter such as **This PC** —
then right-click the tree and choose **Delete shown entries…**, and confirm once. The action is disabled while the
tree shows everything, so the whole catalog is never deleted by accident.

With a [shared database](../../team/shared-database/) it **never deletes shared entries**: only the shown
[entries kept on this PC](../../team/local-entries/) are deleted, and the confirmation says how many shared entries
are kept. Shared entries are removed for everyone, so they can only be deleted one at a time. In local mode every
shown entry is deleted. If an entry was changed meanwhile, the rest are still deleted and the app tells you which
were kept.

## Search

Type in the search box (<kbd>Ctrl</kbd>+<kbd>K</kbd> or <kbd>Ctrl</kbd>+<kbd>F</kbd>). The tree is filtered as you type, by **name, host, user
(any account), folder and notes**, and every folder with matches is expanded; the status bar shows how many entries match.
<kbd>Esc</kbd> clears the search, <kbd>↓</kbd> moves into the tree. Filtering happens in memory, so it stays
instant with thousands of entries.

## Copy user name, password and host

User name and password act on the selected account row, or on the entry's default account when the entry row is
selected. The **Connection** card in the details pane has a copy button next to each value.

- **Copy user** (<kbd>Ctrl</kbd>+<kbd>Shift</kbd>+<kbd>U</kbd>) copies the qualified user name (`DOMAIN\user`).
- **Copy host** (<kbd>Ctrl</kbd>+<kbd>Shift</kbd>+<kbd>H</kbd>) copies the host, as `host:port` when the port is not
  3389.
- **Copy password** (<kbd>Ctrl</kbd>+<kbd>Shift</kbd>+<kbd>C</kbd>) decrypts the password and puts it on the
  clipboard. After **30 seconds** the clipboard is cleared — but only if it still contains that password, so
  anything you copied in between is left alone.

Copying works offline too, and is the fallback when a policy prevents Remote Desktop from using saved credentials.

## Read-only while offline

When the app uses a shared database that is currently unreachable, **New**, **Import .rdp…**, **Import RDM…**, **Edit** and
**Delete** are disabled. See [Offline mode](../../team/offline-mode/).

## Light or dark theme

Choose **System** (follows the Windows light/dark setting, the default), **Light** or **Dark** in
**Settings → Appearance**. The theme changes as soon as you pick it; **Save** keeps it (no restart needed) and
**Cancel** goes back to the previous one. It is remembered for the next start.
Harbor's own colours (the in-use dot, offline and error messages) switch with it, also when Windows changes between
light and dark while **System** is chosen.
