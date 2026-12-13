# Message explorer

The page of one queue or subscription: peeking, the message grid, the detail panel, the URLs, the settings and copy.
Released in 1.0.0; URLs, settings and copy came in 1.1.0. The write actions on this page have their own pages:
[send](send.md), [re-send](resend.md), [purge](purge.md), [dead-letter](dead-letter.md) and
[Receive mode](receive-mode.md).

## URLs

| URL | Shows |
|---|---|
| `/queues/{queue}` | Messages tab |
| `/queues/{queue}/dead-letter` | Dead-letter tab |
| `/topics/{topic}/subscriptions/{subscription}` | Messages tab |
| `/topics/{topic}/subscriptions/{subscription}/dead-letter` | Dead-letter tab |

- `?message={sequenceNumber}` is the open message, on the tab the path names.
- The URL follows the user: a tab change adds a history entry (Back returns to the previous tab); opening or closing a
  message replaces the current entry. Nothing reloads.
- Opening a URL restores tab and message. A message no longer in that sub-queue shows the tab with the note "Message
  {n} is no longer here", not an error.
- Every link is a real `<a href>`, so Ctrl/Cmd-click and middle-click open a new tab. Entity names are escaped as one
  path segment (`Components/Hrefs.cs` builds every app URL).
- Every URL from 1.0.0 still works.
- Not in the URL: sort order, page size, peek position, dialogs, the mode. Never message content: only names and
  sequence numbers.

## Peek

- Tabs: Messages (count) and Dead-letter (count).
- Peek from start, Peek next, Peek from sequence number. Page size 10, 25, 50 or 100, default 25; changing it peeks
  from the start at once. Page size is not stored.
- Grid: sequence number, message ID, enqueued time, delivery count, state, body size, subject.
- Peek never changes message state or delivery count.

## Detail panel

- Body: pretty-printed when valid JSON, raw text otherwise, hex when not valid UTF-8. The display stops at 64 KB with a
  "Show all" toggle.
- System properties, application properties, and the dead-letter reason, description and source.
- A message without its own time to live shows that the entity's default applies, with that default and the expiry it
  gives (from the admin API); never "Never" for a message the entity will expire.

## Copy

- A Copy button next to the body copies the whole body, also when the display is truncated: the pretty-printed JSON,
  the text, or the base64 of the bytes when not valid UTF-8 (the button then reads "Copy as base64").
- It confirms with "Copied" for about two seconds. When the browser refuses (the clipboard needs `localhost` or
  HTTPS), it says "Copy is not available on this address".

## Settings

The Settings button in the bar opens a panel with two settings:

- **Theme**: System (default), Light, Dark.
- **Time**: Local (default, the browser's time zone, not the server's) or UTC. It applies to every time shown; the
  other form is in the hover text.

Rules:

- A change applies at once and is stored in the browser's local storage under the prefix `explorer.`. Fluent UI also
  keeps the theme under `fluentui-blazor:theme-settings`. Nothing is stored on the server; settings are per browser.
- Unknown or damaged values fall back to the defaults. A value stored as `explorer.page-size` by an earlier build is
  ignored and left alone.
- The theme is applied before the first paint, so there is no light flash. Until Fluent's script has defined its
  elements, the prerendered page is hidden behind a placeholder (grey bars with a shimmer, still under reduced motion,
  hidden from screen readers, shown only after 150 ms); the page shows after three seconds at the latest.
- JavaScript is one small module (`wwwroot/explorer.js`): local storage, theme before first paint, time zone,
  clipboard. No framework, no build step. A JavaScript dependency or a server-side setting needs the maintainer's
  approval.
