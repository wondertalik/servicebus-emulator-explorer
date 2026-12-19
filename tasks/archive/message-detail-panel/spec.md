# Spec: Message detail panel at the bottom

Status: approved 2026-12-18, shipped 2026-12-19. Changes the [message explorer](../../../docs/features/message-explorer.md)
and the grid of [Receive mode](../../../docs/features/receive-mode.md); their pages describe it now.

## Assumptions

1. The change is on the explorer page (`Components/Pages/Explorer.razor`), so it applies to queues and subscriptions,
   to the Messages and Dead-letter tabs, and to Peek mode and Receive mode alike. No right-hand detail panel is left.
2. "Fit message body" works as in the portal: off, the body box has the height of the panel and scrolls inside; on,
   the box is exactly as tall as the body (shorter for a small one, taller for a big one) and the page scrolls when it
   does not fit the window. It is off every time the page opens.
3. The panel is always on the page, also before a message is open (it then shows the placeholder "Select a message to see its details.").
   There is no Close button any more; the chevron collapses the panel.
4. Checkboxes exist where they exist today: not in read-only mode, not on an entity that requires sessions, in Peek
   mode on the Messages tab only for Active messages, in Receive mode only for Locked messages. A row without a checkbox
   can still be clicked and opens its message.
5. "Select all" covers the rows of the page shown, not the whole queue.
6. Checked rows are never in the URL. `?message={sequenceNumber}` stays and still names the open message.
7. No new package and no JavaScript dependency. The grid's own row-click and selection support (Fluent UI Blazor) is
   checked against its current documentation in the plan; if it does not fit, plain markup in the template columns
   does the same.
8. The README screenshots that show the right-hand panel are retaken (light and dark, 1440x900, invented data).

## Objective

Make reading messages on the explorer page work like the Azure portal's Service Bus Explorer: click a row, read the
whole body across the full width at the bottom, and keep the list in view above it.

User stories:
- As a developer, I click anywhere on a message row and see that message, instead of aiming at the sequence number.
- As a developer, I read a long JSON body over the full width of the window, not in a narrow column on the right.
- As a developer, I switch between **Message Body** and **Message Properties** without losing the message.
- As a developer, I copy the whole body, or all properties, with one click.
- As a developer, I collapse the panel to get the full height for the list, and open it again.
- As a developer, I check several messages and the panel tells me how many are selected instead of showing one of
  them.
- As a developer, I check every message of the page with one checkbox, then dead-letter or re-send them.

Out of scope:
- Dragging the panel's top edge to resize it.
- Selecting messages beyond the page shown ("select all 4,000").
- Selecting a range with Shift-click.
- New grid columns (message text, dead-letter reason) and export or download of bodies.
- A syntax-highlighted body.
- Any change to the MCP tools, the services or what the actions do.

## Behaviour

### Rows and checkboxes

The **checked rows** are what Dead-letter, Re-send, Complete and Abandon act on, and they also decide what the panel
shows:

| Checked rows | The panel shows |
|---|---|
| Two or more | "Selected {n} messages. Select one message to see its details." |
| Exactly one | That message |
| None | The message opened from a row without a checkbox or from a `?message=` URL; otherwise the placeholder "Select a message to see its details." |

Checked rows are highlighted, as is the row of the message shown.

- The sequence number is plain text; the link button is gone.
- **Click on a row** (anywhere but its checkbox): the message opens, every other row is unchecked (also rows checked
  on an earlier page), and this row is checked if it has a checkbox.
- **Click on a checkbox**: only that row changes; the others stay.
  - The panel follows the table above: a second checked row replaces the message with the "Selected {n} messages"
    note, unchecking down to one row shows that row's message, unchecking the last one shows the placeholder.
- **Select-all checkbox** in the header of the select column, labelled "Select all messages" for screen readers:
  - Checking it checks every row of the page shown that has a checkbox. Unchecking it unchecks those rows.
  - It shows as checked when every such row is checked, and is disabled when the page has none.
  - It leaves rows checked on an earlier page alone. The panel follows the table above, so with two or more rows
    checked it shows the note.
- Rows checked on an earlier page count in "Selected {n} messages"; when the only checked row is on an earlier page,
  the panel shows that message.
- `?message=` is in the URL only while the panel shows one message; with the note or the placeholder it is removed
  (the history entry is replaced, as today).
- As today, checked rows survive Peek next, and a reload after an action clears them. The open message closes with
  them, so the panel shows the placeholder and not "Message {n} is no longer here" for a message just moved.
- Opening a URL with `?message=` opens the message and highlights its row but checks nothing: a link never prepares
  a write. Checking any row afterwards puts the panel under the table above.
- Keyboard: a row can be focused, and Enter or Space on it does what a click does. Checkboxes are reachable by Tab.
- The action buttons and their counts ("Dead-letter selected (3)") work from the checked rows, as today.

### Bottom panel

- Pinned to the bottom of the window, full width of the content area, about 40% of the window's height (with a
  minimum so that tabs and a few lines always fit). The list scrolls above it and is never hidden under it.
  Added on 2026-12-19: in a low window the pinned panel is lower than 40%, down to that minimum, and in a window
  narrower than 45rem or lower than 44rem it is not pinned but follows the list in the page, so that the first rows
  never start under it.
- Header, left to right: the tabs **Message Body** and **Message Properties**; at the right the **Fit message body**
  switch with its On/Off text (Body tab only), **Copy** with its status text, and the chevron.
- The chevron collapses the panel to its header and opens it again (`aria-expanded`, title "Hide the message" /
  "Show the message"). Collapsed or open is remembered in the browser (`explorer.detail-collapsed`). Opening a message
  does not expand a collapsed panel.
- The chosen tab stays when another message opens; it resets to Message Body when the page is opened.
- States inside the panel, as today: loading spinner, the read error, and "Message {n} is no longer here. It may have
  been received, moved or expired."
- With the "Selected {n} messages" note or the placeholder, the tabs stay and the text is centred in the panel on
  either tab; the Fit switch and Copy are hidden.
- Side panels (Send, Receive) still lie over the right edge of the page, over this panel too.

**Message Body** tab
- The line above the body says what it is, as today ("JSON, 1.0 KB", "Not valid UTF-8, shown as hex, …", "Empty
  body.").
- The body as today: pretty-printed JSON, text, or hex; rendered as text only; cut at 64 KB with "Show all".
- Long lines wrap in both states; nothing scrolls sideways.
- Fit off (default): the body box fills the panel and scrolls inside.
- Fit on: the box is exactly as tall as the body, with no scrollbar of its own. The panel is then as tall as its
  content instead of 40% of the window: a small body leaves the list more room, and a body taller than the window
  makes the page scroll, with the panel's header staying in reach at the bottom of the list. The switch applies to
  the Body tab; the Properties tab keeps the pinned height.

**Message Properties** tab
- The three groups of today's panel, unchanged in content: Dead-letter (reason, description, source; only when
  present), System properties, Application properties ("None." when empty). On a wide window the groups sit side by
  side.
- The time-to-live and expiry wording stays as it is.

### Copy

- On Message Body: copies the whole body, as today (also when the display is cut; "Copy as base64" for bytes that are
  not UTF-8; no button for an empty body).
- On Message Properties: copies all properties as one indented JSON document with the objects `deadLetter` (only when
  present), `system` and `application`. Names are the ones the tab shows; times are ISO 8601 in UTC, whatever the Time
  setting; a property without a value is `null`.
- Confirms with "Copied" for about two seconds, or "Copy is not available on this address".
- What is copied never goes into a log line.

## Tech stack

Unchanged: Blazor Server on .NET 11, Fluent UI Blazor (the version in `Directory.Packages.props`), one JS module
(`wwwroot/explorer.js`), plain CSS in `wwwroot/app.css`.

## Commands

```bash
dotnet build ServiceBusEmulatorExplorer.slnx
dotnet test tests/ServiceBusEmulatorExplorer.UnitTests
dotnet test tests/ServiceBusEmulatorExplorer.UnitTests --filter "FullyQualifiedName~Explorer"
scripts/format-csharp.sh -p "ServiceBusEmulatorExplorer"
scripts/inspect-code.sh
dotnet run --project src/ServiceBusEmulatorExplorer      # manual check against the emulator
```

## Project structure

| File | Change |
|---|---|
| `Components/Pages/Explorer.razor` | Layout: list above, panel below; the open message and the checked rows of both modes |
| `Components/Shared/MessageGrid.razor` | Row click, select-all, no link button |
| `Components/Shared/ReceivedGrid.razor`, `ReceiveView.razor` | The same for received messages |
| `Components/Shared/MessageDetailPanel.razor` | Tabs, Fit switch, per-tab Copy, collapse; no Close |
| `Services/` (new small class) | Builds the properties JSON for Copy, so it is unit-tested without a component |
| `Services/UiSettings` (or where the stored settings live) | The collapsed flag |
| `wwwroot/app.css` | Bottom panel layout; the `.with-detail` two-column rule goes |
| `tests/ServiceBusEmulatorExplorer.UnitTests/Pages`, `Shared`, `Services` | See Testing |
| `docs/features/message-explorer.md`, `receive-mode.md`, `README.md`, `docs/images/` | When it ships |

## Code style

As in `CLAUDE.md`. Selection rules live in one place per grid, as small methods with a fact for a name, not spread
over event handlers:

```csharp
/// <summary>
/// A click on a row opens its message and leaves it as the only checked row.
/// </summary>
private async Task OpenOnlyAsync(MessageSummary message)
{
    _checked.Clear();
    if (CanBeChecked(message))
    {
        _checked.Add(message.SequenceNumber);
    }

    await OnCheckedChanged.InvokeAsync(_checked.ToArray());
    await OnSelect.InvokeAsync(message);
}
```

## Testing strategy

bUnit and xUnit v3 in the unit test project; no integration test is needed (no service changes).

- Grid (both grids): `Row_click_opens_the_message_and_checks_only_that_row`,
  `Checkbox_click_keeps_the_other_rows_checked`, `Two_checked_rows_show_the_selected_count_instead_of_a_message`,
  `Unchecking_down_to_one_row_shows_that_message`, `Unchecking_the_last_row_shows_the_placeholder`,
  `Row_without_checkbox_opens_but_checks_nothing`, `Select_all_checks_every_checkable_row_of_the_page`,
  `Select_all_of_several_rows_shows_the_selected_count`, `Enter_on_a_row_opens_it`, `Read_only_grid_has_no_checkboxes_and_rows_open`.
- Panel: tabs switch and keep the message; Fit switch changes the body box and the panel from pinned to content height; Copy on each tab passes the expected text
  to `BrowserScript`; the chevron collapses, stores the flag and restores it; placeholder without a message.
- Properties JSON: groups, names, UTC times, `null` values, no `deadLetter` object for a live message.
- Page: `?message=` opens without checking and leaves the URL when two rows are checked; the action counts follow the checked rows; a row click replaces the
  history entry as before.
- The Trace-level log tests still prove that no body or property value reaches a log line, now including Copy of
  properties.
- Existing tests that click `.link-button` are rewritten to click the row; none is removed or skipped.
- Manual check in the browser, light and dark, at 1440x900 and at a narrow window, with keyboard only once.

## Boundaries

- Always: format, build, run the affected tests and `scripts/inspect-code.sh` before a task is called done; keep every
  existing URL working; render bodies and property values as text only.
- Ask first: a package or JavaScript dependency; a change to a service, an MCP tool or anything that changes data in
  the emulator; anything outside this spec (resize handle, new columns).
- Never: message content in a log line, an exception message or the URL; remove or skip a failing test; commit on
  `main`, push or switch branches.

## Success criteria

1. A click anywhere on a row opens its message in the bottom panel, on both tabs and in both modes; the sequence
   number is no longer a link.
2. Row click, checkbox click and select-all behave as written under [Rows and checkboxes](#rows-and-checkboxes), the
   action buttons act on exactly the checked rows, and with several rows checked the panel says "Selected {n}
   messages. Select one message to see its details."
3. No detail panel appears on the right at any window width; the body uses the full content width.
4. The panel has the two tabs, the Fit message body switch, Copy on both tabs and a chevron that collapses and
   restores it; the collapsed state survives a reload.
5. `?message=` URLs from earlier releases open the same message.
6. All unit tests pass, the format check and the code inspection are clean, and the feature pages and screenshots
   describe the new page.

## Open questions

None.
