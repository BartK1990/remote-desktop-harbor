# ADR-0058: App-wide text and icon size with one shared layout transform

* Status: Accepted
* Date: 2026-12-09
* Requirements: FR-77, FR-08, FR-55

## Context

Users want all text and icons a bit larger without changing the Windows display scale (which changes every app). The
views use fixed sizes in many places (`Harbor.FontSize.*` tokens, icon `Size` values, paddings), and the Fluent theme
has its own font sizes, so scaling the fonts alone would leave icons, paddings and controls at their size.

## Options considered

1. **Font size tokens multiplied by a factor** — every hard-coded size in the views and the Fluent theme's own sizes
   would need a dynamic resource; icons and paddings would not follow.
2. **A `LayoutTransform` (`ScaleTransform`) on each window's content** — everything grows together and text stays
   sharp (WPF lays out and renders at the scaled size); pop-ups follow the element they open from.
3. **Per-monitor DPI override** — not available to a WPF app for its own windows.

## Decision

Option 2. `UiScaleService` holds one shared `ScaleTransform`; every window calls `UiScaleService.Attach(this)` right
after `InitializeComponent`, which sets it as its content's layout transform, scales the WindowChrome caption height
(so the custom title bar's drag area matches) and the minimum size, and, before the window is shown and centred,
its designed size (never beyond the work area). Changing the setting updates the transform, so open windows follow at
once; their size is left alone. The levels are 100 %, 110 %, 125 % and 150 % (`Core/Model/UiScale`, OS-neutral and
unit tested), stored as `UiScale` in the personal settings and previewed like the theme (Cancel reverts). The entry
list zoom (ADR-0034) applies on top. Harbor's Remote Desktop and transfer windows (WinForms) are not scaled: the
session's own scale applies there.

## Consequences

* One place applies the size; a new window only has to call `Attach` (checked by `ViewSourceTests`).
* At 150 % on a small screen windows are limited to the work area, so some content scrolls sooner.
* Scroll bars grow with the content too (unlike the entry list zoom, which avoids that on purpose).
