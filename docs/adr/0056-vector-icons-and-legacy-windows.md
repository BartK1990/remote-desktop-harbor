# ADR-0056: Vector icons instead of an icon font; best-effort support for Windows 8.1 / Server 2012 R2

* Status: Accepted
* Date: 2026-12-09
* Requirements: NFR-07, FR-08, FR-47, FR-52

## Context

Users run the app on Windows Server 2012 R2 (the server edition of Windows 8.1) jump hosts. There it had two faults:

* **No icons.** Every icon was a glyph of the Segoe Fluent Icons font (Windows 11) with Segoe MDL2 Assets (Windows 10)
  as the fallback (ADR-0025, ADR-0029). Neither font exists before Windows 10, so toolbar, title-bar and copy buttons were
  blank. The fonts' licence does not let the app ship them.
* **A broken System theme.** With `ThemeMode.System` the WPF Fluent theme relies on Windows 10+ system settings; on 8.1
  the controls came out half-styled with faded text. `ThemeMode.Light` and `ThemeMode.Dark` look right.

## Options considered

1. **Leave it** — 2012 R2 is outside the supported platform. Usable via tooltips and shortcuts, but looks broken.
2. **Bundle an open-licence icon font and switch to it before Windows 10** — fixes 2012 R2, but two sets of code points
   to keep in step and OS-specific switching.
3. **Draw the icons as vector outlines everywhere** — one set of icons on every Windows version, no font dependency. Small
   outlines are not hinted like font glyphs, so they can be a little softer at 10–13 px; the icons differ slightly from
   Windows' own on Windows 11.

## Decision

* **Icons (option 3).** Icons are drawn by `Harbor.App.Controls.SymbolIcon` from frozen, shared outlines in
  `SymbolGeometry`, taken from Microsoft's Fluent UI System Icons (MIT licence, `@fluentui/svg-icons`, 20 px regular
  variants) — the same design language as Segoe Fluent Icons. The icon inherits the text colour (`TextElement.Foreground`)
  as a glyph did, `Size` replaces the font size, and layout rounding / pixel snapping keep it crisp. Styles
  `Harbor.Icon` (secondary colour) and `Harbor.ButtonIcon` (colour of the surrounding text) replace `Harbor.Text.Icon`;
  the `Harbor.IconFont` resource is gone. Outlines are parsed once on first use; the cost per icon is that of one
  `DrawGeometry`.
* **System theme.** On Windows 10 and later, **System** still hands `ThemeMode.System` to WPF (unchanged behaviour,
  including high contrast and accent colour). Before Windows 10, the app resolves System to `ThemeMode.Light` or
  `ThemeMode.Dark` itself (8.1 has no dark app mode, so Light) — `WindowsAppMode.FluentFollowsSystem`.
* **Platform.** Windows 10 1809+ / 11 stays the supported platform; Windows 8.1 / Server 2012 R2 is **best effort**
  (NFR-07): it should look and work right, but is not tested on every release.

## Consequences

* Icons no longer depend on fonts installed with Windows; adding an icon means adding a `SymbolKind` and its outline.
* Glyphs drawn by the WPF Fluent theme's own control templates (check marks, combo box arrows and the like) still use
  Segoe Fluent Icons and may stay blank before Windows 10; restyling those controls is follow-up work if needed.
* Updates ADR-0025 (icon font token) and ADR-0029 (caption button glyphs).
