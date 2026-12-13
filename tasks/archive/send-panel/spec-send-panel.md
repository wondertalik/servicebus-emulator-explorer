# Spec: Send panel

Status: approved 2026-12-13. Changes the [send](../../../docs/features/send.md) feature; its page is rewritten when
this ships.

## Assumptions

1. The Send panel is a non-modal panel on the right side of the page, like the Receive panel (`ReceivePanel.razor`,
   `.side-panel`): the page behind it stays visible and is not dimmed. Escape and the close button close it.
2. It replaces `SendDialog` everywhere: the queue explorer, a subscription's explorer (which sends to the topic) and the
   topic page. No modal send dialog is left.
3. As today, closing the panel throws away what was typed. A successful send closes the panel and confirms with a
   toast, like the portal, in place of today's message bar on the page.
4. The body stays a plain text area (with a monospace font). A line-numbered, highlighted editor like the portal's would
   need a package (Monaco or similar) and is out of scope.
5. The file is read on the server through Blazor's built-in `InputFile` stream, with a 256 KB cap. Reading it in
   JavaScript and passing the text over interop would hit SignalR's 32 KB message limit.
6. The resize handle needs a small pointer-events helper in `wwwroot/explorer.js`. No new package.
7. The MCP tool `send_message` gets the new string fields (`replyTo`, `to`, `replyToSessionId`) as optional
   parameters, and `applicationProperties` sends JSON numbers and booleans typed instead of as text. That second change
   is **breaking** (see [MCP](#mcp)). Repeat send stays UI-only.
8. The emulator accepts Reply To, To, Reply To Session ID and typed AMQP application properties: they are ordinary AMQP
   message properties. An integration test proves each one survives a round trip (send, then peek).

## Objective

Make sending a test message from the explorer as convenient as the Azure portal's Send panel, so that a developer can
paste or load a real payload, set all the broker properties the portal offers, and send it once or several times
without leaving the entity page.

User stories:
- As a developer, I click **Send** and a wide panel opens on the right, so that I can still see the message list and
  the page behind it.
- As a developer, I drag the panel's left edge to make it wider for a long JSON body, and it opens at that width next
  time.
- As a developer, I choose the content type from a list (text/plain, application/xml, application/json) or type my own.
- As a developer, I click **Browse**, pick a file, and its content fills the body.
- As a developer, I set every broker property the portal has: Correlation ID, Message ID, Reply To, Reply To Session ID,
  Subject (label), To, Session ID, time to live and scheduled enqueue time.
- As a developer, I give each custom property a type (String, Number, Boolean or Date), so that a consumer that reads typed
  properties gets the type it expects.
- As a developer, I send the same message several times with an interval between sends, to test a consumer under
  repeated input.

Out of scope:
- A line-numbered, syntax-highlighted body editor.
- Binary bodies. A file is read as UTF-8 text.
- Repeat send on the MCP tool: an agent calls `send_message` in a loop and sets the pace itself. One call would
  otherwise block for up to 100 minutes and write up to 100 messages.
- A Date type on the MCP tool: JSON has no date, so a date is sent as a string.
- A resize handle on other panels (Receive, message detail).
- Keeping a draft after the panel is closed.

## Behaviour

### Panel

- Opens from the existing **Send** button. Its title is "Send messages to <target>". For a topic it keeps the note that
  every subscription whose rules match gets a copy.
- Layout from top to bottom: content type, file upload, body (with the byte counter), a **Broker properties** section,
  a **Custom properties** section, repeat send, then the Send and Cancel buttons and the refusal or error bar. The
  buttons stay visible at the bottom while the body area scrolls.
- **Broker properties** and **Custom properties** are sections that can be folded. Broker properties starts folded
  unless the queue requires a session (the Session ID is required then, so it must be visible). Custom properties
  starts open.
- Opening the panel moves focus to the panel itself (not reachable by Tab, no outline), so no field shows a focus ring
  until the user acts; a screen reader announces the panel's title, Escape closes it, and Tab goes on in page order
  (resize handle, close button, then the content type). Closing it moves focus back to the Send button. (Changed at Checkpoint C: focusing Content type drew its focus
  ring and Fluent's blue underline as soon as the panel opened.)

### Width and resizing

- Default width 44rem (the Receive panel's is 26rem), never wider than the window.
- A handle on the left edge: dragging it changes the width between 26rem and 90% of the window. The handle can take
  focus and responds to the Left and Right arrow keys (steps of 2rem), with `role="separator"` and
  `aria-orientation="vertical"` and its current value announced.
- The width is stored in local storage (`explorer.sendPanelWidth`) and used the next time the panel opens. A stored
  value outside the limits is clamped. If storage cannot be used, the default applies.
- On a window narrower than 26rem the panel fills it and has no handle.

### Content type

- A dropdown with `text/plain`, `application/xml`, `application/json` and **Other…**. The default is
  `application/json`.
- **Other…** shows a text field where any value can be typed, for example `application/cloudevents+json`. JSON
  validation still applies to any `+json` type, as the write guard does today.
- An empty custom value sends no content type.
- An open dropdown list (here and anywhere in the explorer) closes when the window is resized or the panel's resize
  handle is dragged, so that it never floats away from its field.

### Load the body from a file

- An **Upload file** row with a **Browse** button. The file picker offers the files of the chosen content type
  (`.json`, `.xml` or `.txt`, with their MIME types); for **Other…** it offers any file. This is a filter in the
  picker only: a file of another kind chosen through "All files" is still read as described below.
- On selection the file's content replaces the body, and its name is shown beside the button with a clear (×) button.
  Clearing removes the name only. The body stays.
- The extension sets the content type: `.json` → `application/json`, `.xml` → `application/xml`, `.txt` →
  `text/plain`. Any other extension keeps the current content type.
- Refused, with a warning in the panel and the body left as it was:
  - a file larger than 256 KB ("larger than the emulator's 256 KB limit");
  - a file that is not valid UTF-8 ("not a UTF-8 text file").
- A UTF-8 byte order mark is removed.
- Neither the file name nor its content is logged.

### Message body tools

- Under the body, beside its size: a **Fit message body** switch (Off by default) and a **Copy** button, as in the
  portal. On, the body grows to fit its whole content; Off, it keeps its 16rem height and scrolls.
- **Copy** puts the whole body on the clipboard and says "Copied", or "Copy is not available on this address" when
  the browser refuses (the clipboard needs localhost or HTTPS). It is disabled while the body is empty. The body is
  not logged.

### Broker properties

| Field | Notes |
|---|---|
| Correlation ID | as today |
| Message ID | optional; a new GUID when empty, as today |
| Reply To | **new** |
| Reply To Session ID | **new** |
| Subject (label) | as today, labelled "Label / Subject" |
| To | **new** |
| Session ID | shown on a session-enabled queue only, and required there (as today) |
| Time to live | behind a **Set time to live** checkbox; hh:mm:ss, at most 01:00:00 |
| Scheduled enqueue time | behind a **Set scheduled enqueue time** checkbox; UTC |

A ticked **Set time to live** or **Set scheduled enqueue time** with no value is refused before anything is sent
("…, or untick Set time to live"); sending without it would quietly drop what the box asks for.

Empty text fields are not sent, as today.

### Custom properties

- **Add custom property** (a + link) adds a row of Key, Type and Value, as the portal does. The column headings Key,
  Type and Value sit above the rows, and each row ends with a delete (trash) icon button labelled "Remove property
  <key>".
- Type is a dropdown with the portal's four types, String by default:

  | Type | Value field | Sent as |
  |---|---|---|
  | String | text | `string` |
  | Number | text | `long` when the value is a whole number in range, otherwise `double` |
  | Boolean | text, `true` or `false` (any case) | `bool` |
  | Date | text, ISO 8601 with `Z` or an offset (for example `2026-12-13T10:00:00Z`) | `DateTimeOffset` |

- Changing a row's type keeps the text that was typed.
- A value is parsed with the invariant culture when Send is clicked. A value that does not parse is refused before the
  broker is called, naming the key and the expected format, for example `The property "retries" is not a number`. The
  refusal does not repeat the value. An empty Number, Boolean or Date value is refused the same way.
- A duplicate key is refused, as today.
- The 256 KB size check counts the value as text, as today.

### Repeat send

- A **Repeat send** checkbox. When it is ticked, two number fields appear side by side, as in the portal:
  **Number of messages** (1 to 100, default 1) and **Interval between messages in ms** (0 to 10000, default 0).
  A value outside these limits is refused before the first send, naming the field.
- Sends one after another. A message without a message ID gets a new GUID for **each** send. With a message ID set,
  the panel warns that on an entity with duplicate detection only the first copy will arrive (see
  [emulator limits](../../../docs/features/emulator-limits.md)).
- The write guard checks the message once before the first send, as the first copy goes out (with its message ID).
- While sending, the panel shows progress ("Sent 4 of 10") and a **Stop** button. Stop ends the run after the current
  send. The panel stays open. During a run the close button and Escape act as Stop, so a run is not cut short without
  its toast; a second Send click while a run is going is ignored.
- At the end, or on Stop, the panel closes and a toast confirms the count (see [After sending](#after-sending)). A
  broker error stops the run, keeps the panel open, and shows the error together with the number already sent; if any
  went out, the page behind the panel reloads so its list and counts show them.
- With a scheduled enqueue time, every copy is scheduled for that time.

### After sending

- A successful send closes the panel, reloads the page's counts and messages as today, and shows a **success toast**
  at the top right, like the portal's notification:
  - title "Message sent", text "Sent a message to queue orders." (or "topic …");
  - scheduled: title "Message scheduled", text with the time in UTC, or local time with UTC beside it, as today;
  - repeat send: title "Messages sent", text "Sent 10 messages to queue orders." On Stop: "Sent 7 of 10 messages to
    queue orders."
- The toast closes by itself after 7 seconds (Fluent UI's default), pauses while the pointer is over it, and has a
  dismiss button. It is announced politely to screen readers.
- The toast text names the target and the count, never the body, a property or the message ID.
- A refusal by the write guard or an error from the broker is **not** a toast: the panel stays open and shows it, as
  today, so that the message can be fixed and sent again.
- The page's own message bar no longer reports sends. It still reports the other actions (purge, re-send,
  dead-letter).

### MCP

- `send_message` gets the optional parameters `replyTo`, `to` and `replyToSessionId` (strings).
- `applicationProperties` sends each JSON value with its own type. Today numbers and booleans are sent as their text
  (`3` as `"3"`):

  | JSON value | Sent as |
  |---|---|
  | string | `string` (as today; an ISO 8601 date stays a string) |
  | whole number in the range of `long` | `long` |
  | any other number | `double` |
  | `true` / `false` | `bool` |
  | `null`, object or array | refused, naming `applicationProperties` and the key, never the value |

- **Breaking change**: a call that passes a number or boolean now puts a `long`, `double` or `bool` on the wire, where
  it used to put a string. A call with strings only behaves as before. The maintainer accepted the break because the
  tool has no users yet. The commit is marked `!`, so the release is 2.0.0, and the changelog says what changed.
- `docs/mcp-server.md` and the tool tests are updated. The tool stays thin: the parse lives in `ToolArguments`, and the
  same typed map goes to `MessageService` as from the panel.

## Tech Stack

- .NET 11 Blazor Server, Microsoft.FluentUI.AspNetCore.Components 5.1.0 (already used), `InputFile` from ASP.NET Core.
- Toasts: Fluent UI's `INotificationService` (`ShowSuccessToastAsync`) with its toast provider in the layout, position
  `TopEnd`. The current v5 docs describe this API. Docs for 5.1.0 itself were not available, so the first task checks
  that it exists in 5.1.0.
- Azure.Messaging.ServiceBus 7.21.0: `ServiceBusMessage.ReplyTo`, `To`, `ReplyToSessionId`, and typed
  `ApplicationProperties` values.
- No new package, base image or `global.json` change.

## Commands

```bash
dotnet build ServiceBusEmulatorExplorer.slnx
dotnet test tests/ServiceBusEmulatorExplorer.UnitTests --filter "FullyQualifiedName~Send"
dotnet test tests/ServiceBusEmulatorExplorer.UnitTests
dotnet test tests/ServiceBusEmulatorExplorer.IntegrationTests       # Docker; round trip of the new fields
dotnet test ServiceBusEmulatorExplorer.slnx --filter "FullyQualifiedName~Mcp"
scripts/format-csharp.sh -p "ServiceBusEmulatorExplorer"
scripts/inspect-code.sh
dotnet run --project src/ServiceBusEmulatorExplorer                 # manual check against the compose stack
```

## Project Structure

| Path | Change |
|---|---|
| `Components/Shared/SendPanel.razor` | new; replaces `SendDialog.razor` (removed) |
| `Components/Pages/Explorer.razor`, `Topic.razor` | open `SendPanel` |
| `Models/OutgoingMessage.cs` | `ReplyTo`, `To`, `ReplyToSessionId`; typed application properties |
| `Services/MessageService.cs` | maps the new fields and typed values |
| `Services/WriteGuard.cs` | size check counts typed values as text |
| `Mcp/WriteTools.cs` | three new optional parameters |
| `wwwroot/explorer.js` | resize helper (pointer and keyboard), width in local storage |
| `wwwroot/app.css` | wide resizable panel, handle, sections |
| `tests/.../SendPanelTests.cs` | replaces `SendDialogTests.cs` |
| `docs/features/send.md`, `docs/mcp-server.md`, README screenshots | updated when it ships |

## Code Style

As in `CLAUDE.md`. For example, the property type parse is one switch, invariant culture, and a refusal that names the
key and never the value:

```csharp
private static object ParseValue(string key, PropertyType type, string text)
{
    return type switch
    {
        PropertyType.String => text,
        PropertyType.Boolean => bool.TryParse(text, out bool value)
            ? value
            : throw new FormatException($"The property \"{key}\" is not true or false."),
        // ...
    };
}
```

## Testing Strategy

- **bUnit** (`SendPanelTests`): the panel opens and closes (Escape, ×, Cancel). The content type presets and Other…
  work. The Broker properties section starts unfolded on a session queue. A file load fills the body and sets the content
  type. Oversized and non-UTF-8 files are refused and the body is kept. A typed property that does not parse is refused
  and the refusal does not contain the value. Repeat send calls `SendAsync` N times with distinct message IDs, Stop
  ends the run, and an error stops the run with the count. A successful send closes the panel and shows a success
  toast with the target and count (`INotificationService` is mocked); a refusal or broker error shows no toast and keeps
  the panel open. The JS module is mocked for the stored width.
- **Unit**: `MessageService` mapping of `ReplyTo`, `To`, `ReplyToSessionId` and typed values. Width clamping. `WriteTools`
  passes the new parameters through. `ToolArguments` maps JSON string, whole number, fractional number and boolean
  values to their types. It refuses `null`, an object and an array, naming the argument and the key without the value.
  A strings-only call still sends strings. The existing test that expects `"3"` is changed to expect `3L`, which is
  this change's intent, not removing a failing test.
- **Integration** (emulator): a message with Reply To, To, Reply To Session ID and one property of each type (whole and fractional Number) is peeked
  back with the same values and CLR types. Uses the test class's own entities.
- **Trace-level log test**: no body, file content, file name or property value appears in a log line.
- **Manual**: resize with mouse and keyboard, reload keeps the width, light and dark theme.

## Boundaries

- Always: format, build and run the affected tests before calling a task done. Keep one AMQP connection. Keep all text
  fields optional except the ones the write guard requires.
- Ask first: any package (for example a code editor), a change to CI, adding repeat send or a Date type to the MCP
  tool, or any MCP change that renames or removes a parameter or result field.
- Never: log message content, property values, the file name or the file content. Bypass the write guard. Send binary
  bodies.

## Success Criteria

1. Clicking Send on a queue, a subscription and a topic page opens the right-hand panel, 44rem wide by default, with the
   page behind it visible. No modal send dialog remains.
2. The panel can be resized with the mouse and the keyboard between 26rem and 90% of the window, and keeps its width
   across a reload.
3. The content type is a dropdown with three presets and Other…. A custom value is sent as typed.
4. Choosing a ≤ 256 KB UTF-8 file fills the body (and the content type for .json, .xml and .txt). Larger or binary files
   are refused and the body is unchanged.
5. Reply To, To and Reply To Session ID are sent from the panel and from `send_message`, and read back from the emulator.
   A `send_message` call with a number and a boolean property sends them as `long`/`double` and `bool`.
6. Typed custom properties arrive with their CLR type. A value that does not parse is refused before the broker is
   called.
7. Repeat send sends N messages with distinct IDs at the interval, shows progress, and can be stopped.
8. After a successful send the panel closes and a success toast at the top right names the target (and the count for
   repeat send). Refusals and errors stay in the open panel.
9. Format check, inspection, unit and integration tests pass. `docs/features/send.md` and `docs/mcp-server.md` describe
   the new behaviour.

## Open Questions

None. Decided: repeat send is capped at 100 messages and 10000 ms between them. 100 copies of a 256 KB message
(25.6 MB) fit in the emulator's 100 MB entity limit and stay under the 1000-message count, and the longest run is
about 17 minutes.
