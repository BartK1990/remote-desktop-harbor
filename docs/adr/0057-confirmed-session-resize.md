# ADR-0057: Harbor's Remote Desktop window confirms each session resize and asks again

* Status: Accepted
* Date: 2026-12-09
* Requirements: FR-67, FR-74

## Context

ADR-0045 resizes the session to the window with the control's `UpdateSessionDisplaySettings` once the window has kept
its size for 1.5 s. Users reported that a resize sometimes never reached the session, or only after resizing a few
times or reconnecting. Two causes:

* The method returning without an error does not mean the session follows it. A request made right after sign-in
  (before the display control channel is up) or while the server still applies the previous resize is dropped
  silently, yet the window recorded the requested size as the session's, so nothing asked again.
* A request the control refused (`COMException`) was retried three times one second apart, after which the window
  gave up resizing for good — smart sizing until the window was closed, even across **Reconnect**. Right after sign-in
  a slow session easily refuses for longer than three seconds.

## Options considered

1. **Resize again on a timer regardless** — simple, but every repeat makes the server redraw and move windows.
2. **Read `DesktopWidth` / `DesktopHeight` back after a delay** — the properties are not reliably updated by a resize.
3. **Use the control's `OnRemoteDesktopSizeChange` event (dispid 12) as the confirmation** — the control raises it
   when the session's desktop really changes size, also after a reconnection.

## Decision

Option 3. The window sends one request at a time and waits for the size event; the reported size, not the requested
one, is the session's size. A request not confirmed within 4 s, or answered with another size, is sent again, up to
6 times for one window size; a new window size starts the count again. A size event with another size than the
window's (e.g. after an automatic reconnection) also leads to a resize. A refused request is retried after 1, 2, 4
and 8 s. While the session keeps another size, the picture is scaled to the window (smart sizing), and the entry's
own smart sizing comes back as soon as the session has the window's size. Only a control that lacks the method
turns resizing off for the window. A request for the size the session already has (only the scale changed) gets no
size event and is taken as done; so is every request on a control without events.

## Consequences

* Resizes that the session dropped are repeated within seconds instead of being lost.
* A server that keeps refusing costs at most a handful of requests per window size.
* The event's dispid comes from the control's type library (`IMsTscAxEvents`); behaviour can only be checked
  manually on Windows.
