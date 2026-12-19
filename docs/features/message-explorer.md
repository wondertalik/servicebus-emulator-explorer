# Message explorer

The page of one queue or subscription: peeking, the message grid, the message panel, the URLs, the settings and copy.
Released in 1.0.0; URLs, settings and copy came in 1.1.0. The message panel under the list, opening a message by a
click on its row, select all and the copy of the properties replaced the panel on the right in 2.1.0. The write
actions on this page have their own pages:
[send](send.md), [re-send](resend.md), [purge](purge.md), [dead-letter](dead-letter.md) and
[Receive mode](receive-mode.md).

## URLs

| URL | Shows |
|---|---|
| `/queues/{queue}` | Messages tab |
| `/queues/{queue}/dead-letter` | Dead-letter tab |
| `/topics/{topic}/subscriptions/{subscription}` | Messages tab |
| `/topics/{topic}/subscriptions/{subscription}/dead-letter` | Dead-letter tab |

- `?message={sequenceNumber}` is the open message, on the tab the path names. It is in the URL only while the panel
  shows one message. Each tab keeps its checked rows, so a switch to a tab with one checked row names that message
  again.
- Back and Forward can restore an address that names another message than the checked rows show, or none. Then the
  address wins: the rows of that tab are unchecked, so the panel, the marked rows and the actions agree with it.
  The page remembers the addresses it asked for itself, because the browser tells of them later: such an address
  never unchecks a row that was clicked in between, and a click is compared with the address the browser is on its
  way to.
- The URL follows the user: a tab change adds a history entry (Back returns to the previous tab); opening or closing a
  message replaces the current entry. Nothing reloads.
- Opening a URL restores tab and message. A message no longer in that sub-queue shows the tab with the note "Message
  {n} is no longer here", not an error.
- A message opened from a URL has its row highlighted but not checked: a link never prepares a write.
- Every link is a real `<a href>`, so Ctrl/Cmd-click and middle-click open a new tab. Entity names are escaped as one
  path segment (`Components/Hrefs.cs` builds every app URL).
- Every URL from 1.0.0 still works.
- Not in the URL: sort order, page size, peek position, dialogs, the mode. Never message content: only names and
  sequence numbers.

## Peek

- Tabs: Messages (count) and Dead-letter (count).
- Peek from start, Peek next, Peek from sequence number. Page size 10, 25, 50 or 100, default 25; changing it peeks
  from the start at once. Page size is not stored.
- Grid: a checkbox column, sequence number, message ID, enqueued time, delivery count, state, body size, subject.
- Peek never changes message state or delivery count.

## Rows and checkboxes

The checked rows decide what the write actions work on and what the message panel shows. The same rules hold for the
received messages of [Receive mode](receive-mode.md).

| Checked rows | The panel shows |
|---|---|
| Two or more | "Selected {n} messages. Select one message to see its details." |
| Exactly one | That message |
| None | The message opened from a row without a checkbox or from a `?message=` URL; otherwise "Select a message to see its details." |

- **Click on a row** (anywhere but its checkbox): the message opens, every other row is unchecked (also rows checked
  on an earlier page), and this row is checked if it has a checkbox. The sequence number is plain text, not a link.
- **Click on a checkbox**: only that row changes. Unchecking down to one row shows that row's message; unchecking the
  last one shows the placeholder. There is no Close button: unchecking closes.
- **Select all** (the checkbox in the header, "Select all messages" for screen readers) checks or unchecks every row
  of the page shown that has a checkbox. It shows as checked when all of them are, is disabled when the page has
  none, and leaves rows checked on an earlier page alone.
- A row has no checkbox when the tab has no action for it: a scheduled message on the Messages tab, every row in
  read-only mode. Such a row still opens on a click.
- Checked rows and the row of the message shown are highlighted.
- Checked rows survive Peek next and count in "Selected {n} messages". The reload after an action unchecks them and
  closes the open message, so the panel never says "no longer here" about a message just moved.
- Keyboard: Enter or Space on a focused row does what a click does; the checkboxes are reached by Tab. Enter is the
  grid's own; Space is turned into a click by the script module. After the row opens, the focus does not always stay
  on it (the grid draws its rows again).

## Message panel

- Under the list, over the full width, pinned to the bottom of the window at about 40% of its height. The list
  scrolls above it.
- In a low window the pinned panel is lower than 40%, down to 12rem, so that the first rows stay in view above it.
- In a window narrower than 45rem or lower than 44rem the panel is not pinned: the toolbar and the header leave no
  room above it, so the first rows would start under the panel. It follows the list in the page, and its header
  wraps so that Copy and the chevron stay in view.
- Only while the list of the shown tab has rows (in Receive mode: received rows). An empty list shows no panel (it
  keeps its chosen tab and Fit meanwhile) and no divider under "No messages.", which stands clear of the header; rows
  checked on an earlier page and a `?message=` URL still show the panel over an empty list.
- Header: the tabs **Message Body** and **Message Properties**; at the right the **Fit message body** switch (Body
  tab only), **Copy** with its status text, and the chevron. Tab reaches the chosen tab; the arrow keys, Home and End
  choose the other one.
- The chevron collapses the panel to its header and opens it again ("Hide the message" / "Show the message"). The
  browser remembers it; opening a message does not expand a collapsed panel. A panel stored as collapsed is drawn
  collapsed from the first paint, as the theme is.
- The chosen tab stays when another message opens. Body is the tab when the page opens, and Fit is off.
- With the note or the placeholder the tabs stay; Fit and Copy are hidden.
- **Message Body**: a line that says what the body is ("JSON, 1.0 KB"), then the body: pretty-printed when valid JSON,
  raw text otherwise, hex when not valid UTF-8. The display stops at 64 KB with "Show all". Long lines wrap.
  - Fit off: the body fills the panel and scrolls inside it.
  - Fit on: the body box is as tall as the body and the panel as tall as its content, no longer pinned; a body taller
    than the window makes the page scroll.
- **Message Properties**: the groups Dead-letter (reason, description, source; only for a dead-lettered message),
  System properties and Application properties, side by side while there is room.
- A message without its own time to live shows that the entity's default applies, with that default and the expiry it
  gives (from the admin API); never "Never" for a message the entity will expire.
- The Send and Receive side panels lie over the right edge of the page, over this panel too.

## Copy

- On Message Body, Copy copies the whole body, also when the display is truncated: the pretty-printed JSON, the text,
  or the base64 of the bytes when not valid UTF-8 (the button then reads "Copy as base64"). An empty body has no
  button.
- On Message Properties, Copy copies every property as one indented JSON document (`Services/MessagePropertiesJson.cs`):
  the objects `deadLetter` (only for a dead-lettered message), `system` and `application`.
  - The names are the ones the tab shows ("Message ID", "Time to live"); application properties are sorted by name.
  - Times are ISO 8601 in UTC with milliseconds, whatever the Time setting. `Sequence number` and `Delivery count`
    are numbers; application property values are text, as shown.
  - A property without a value is `null`: also `Scheduled enqueue` for a message that was not scheduled, `Time to
    live` for a message without its own, `Source` for a message dead-lettered on this entity, and `Expires` for a
    message that never expires or whose entity default is not known. `Expires` is otherwise the time the tab shows,
    also when it comes from the entity's default.
- It confirms with "Copied" for about two seconds. When the browser refuses (the clipboard needs `localhost` or
  HTTPS), it says "Copy is not available on this address".
- What is copied never goes into a log line.

## Settings

The Settings button in the bar opens a panel with two settings:

- **Theme**: System (default), Light, Dark.
- **Time**: Local (default, the browser's time zone, not the server's) or UTC. It applies to every time shown; the
  other form is in the hover text.

Stored the same way, without a place in that panel: whether the message panel is collapsed
(`explorer.detail-collapsed`, `true` or `false`; anything else means open).

Rules:

- A change applies at once and is stored in the browser's local storage under the prefix `explorer.`. Fluent UI also
  keeps the theme under `fluentui-blazor:theme-settings`. Nothing is stored on the server; settings are per browser.
- Unknown or damaged values fall back to the defaults. A value stored as `explorer.page-size` by an earlier build is
  ignored and left alone.
- The theme is applied before the first paint, so there is no light flash. Until Fluent's script has defined its
  elements, the prerendered page is hidden behind a placeholder (grey bars with a shimmer, still under reduced motion,
  hidden from screen readers, shown only after 150 ms); the page shows after three seconds at the latest.
- JavaScript is one small module (`wwwroot/explorer.js`): local storage, theme before first paint, time zone,
  clipboard, and the keys that must not also scroll the page (Space on a focused message row, the keys of the
  panel's tabs). No framework, no build step. The key handling has its own tests, run by Node without packages
  (`tests/explorer-js/`). A JavaScript dependency or a server-side setting needs the maintainer's
  approval.
