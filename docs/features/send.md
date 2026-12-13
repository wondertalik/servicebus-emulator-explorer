# Send

Sends a test message to a queue or topic, once or several times, from the UI's send panel and through the MCP tool
`send_message`. Released in 1.0.0; the generated message ID and the JSON error position came in 1.1.0. The panel
replaced the modal dialog in 2.0.0, with the file load, the portal's broker properties, typed custom properties and
repeat send, and `send_message` started sending numbers and booleans typed (a breaking change).

## The panel

- Opened by the page's Send button: on a queue, on a subscription (it sends to the topic) and on the topic page. A
  message sent to a topic reaches every subscription whose rules match; the panel says so. Its title is "Send
  messages to <target>".
- A non-modal panel on the right, like the Receive panel: the page behind it stays visible and is not dimmed. Escape
  and the close button close it, and focus goes back to the Send button. Closing it throws away what was typed.
  Opening another entity closes it, including another subscription of the same topic.
- Opening it focuses the panel itself, not its first field, so no field shows a focus ring until the user acts. Tab
  goes on in page order: resize handle, close button, content type.
- Layout: content type, file upload, body with its size and tools, the **Broker properties** section (folded, open on
  a session queue, where the Session ID is required), the **Custom properties** section (open), repeat send, and the
  Send and Cancel buttons, which stay visible while the rest scrolls.

## Width

- 44rem by default, never wider than the window. A handle on the left edge resizes it between 26rem and 90% of the
  window, by dragging or with the Left and Right arrow keys (2rem steps); it is a focusable `separator` that announces
  its value.
- The width is kept in local storage (`explorer.sendPanelWidth`) and clamped to the limits when read. On a window
  narrower than 26rem the panel fills it and has no handle.
- An open dropdown anywhere in the explorer closes when the window is resized or the handle is dragged, so its list
  never floats away from its field.

## Body

- Content type: `text/plain`, `application/xml`, `application/json` (the default) or **Other…**, which takes any
  typed value. An empty custom value sends no content type.
- **Browse** loads a file into the body. The picker offers the chosen type's files (any file for Other…). The file is
  read as UTF-8 on the server, its byte order mark removed, and its extension sets the content type (`.json`, `.xml`,
  `.txt`). A file over 256 KB, one that is not UTF-8, or one that cannot be read is refused with a warning, and the
  body is kept. The file name shows beside the button; clearing it keeps the body. Neither name nor content is logged.
- **Fit message body** (Off by default) grows the body to its content; Off, it is 16rem high and scrolls. **Copy** puts
  the body on the clipboard, or says that copy is not available on this address (the clipboard needs localhost or
  HTTPS).
- A field's whole value reaches the server in one SignalR message, so the hub accepts messages up to 6 × 256 KB +
  64 KB: a 256 KB body fits even with every character escaped. Below that, the size check refuses anything over
  256 KB; a body over about 1.6 MB never reaches the server, and the panel keeps the last body it did receive.

## Broker properties

Correlation ID, Message ID (optional), Reply To, Reply To Session ID, Label / Subject, To, Session ID (on a
session-enabled queue only), time to live behind **Set time to live** and scheduled enqueue time (UTC) behind **Set
scheduled enqueue time**. Empty text fields are not sent. A ticked box without a value, or with a time to live that
does not read as hh:mm:ss, is refused before anything is sent, naming the box to untick: sending without it would
quietly drop what the box asks for.

## Custom properties

Rows of Key, Type and Value, each with a trash button. The type is String (default), Number, Boolean or Date, parsed
with the invariant culture when Send is clicked:

| Type | Accepts | Sent as |
|---|---|---|
| String | any text | `string` |
| Number | a number | `long` when written as a whole number in range, otherwise `double` (so `1.0` is a `double`) |
| Boolean | `true` or `false`, any case | `bool` |
| Date | ISO 8601 with `Z` or an offset | `DateTimeOffset` |

A value that does not parse, an empty Number, Boolean or Date, and a duplicate key are refused, naming the key and
never the value. A row without a key is not sent. The size check counts each value as text.

## Repeat send

- **Repeat send** shows **Number of messages** (1 to 100) and **Interval between messages in ms** (0 to 10000). A
  value outside the limits is refused before the first send. The caps keep a run under the emulator's limits: 100
  copies of 256 KB fit its 100 MB entity size, and the longest run is about 17 minutes.
- Each copy without a message ID gets its own GUID; with a message ID set, the panel warns that duplicate detection
  keeps only the first copy. With a scheduled time, every copy is scheduled for it.
- The panel shows "Sent 4 of 10" and a **Stop** button. Stop, Escape and the close button end the run after the
  current send; the panel takes focus as a send starts, so Escape reaches it while Send is disabled. A second Send
  click during a run is ignored. A stop before the first send sends and confirms nothing.
- A broker error ends the run and keeps the panel open with the error and the count already sent. If any went out,
  the page behind the panel reloads so that its list and counts show them. Focus goes back to Send.
- Repeat send is UI-only: an agent calls `send_message` in a loop at its own pace.

## After sending

A successful send closes the panel, reloads the page and shows a success toast at the top right, as the portal does:
"Message sent" (or "Message scheduled", with the time) and "Sent a message to queue orders."; for a run "Messages
sent" and "Sent 10 messages to …", or "Sent 7 of 10 messages to …" after a stop. It closes after 7 seconds, pauses
while the pointer is over it, and names the target and the count, never the body, a property or the message ID. A
refusal or an error is not a toast: it stays in the open panel so the message can be fixed. The page's message bar
no longer reports sends.

## Checks before the broker is called

Made by the [write guard](write-guard.md), the same for the panel and the tool; the panel checks the first copy as it
goes out, message ID included:

- At most 256 KB, counted as the UTF-8 bytes of the body, the broker properties and the property values as text
  (`TooLarge`).
- A time to live above 0 and at most 1 hour, the emulator's maximum (`InvalidTimeToLive`).
- With a JSON content type (`application/json` or `+json`), a valid JSON body (`InvalidJson`). The refusal gives the
  line and byte of the error, not the parser's text, which can quote the body.
- On a session-enabled queue, a session ID (`SessionIdRequired`).

A refusal by the broker is shown with its text.

## Message ID

A message sent without a message ID gets a new GUID from the explorer, so the sender learns it. The log line of a send
does not contain the message ID, because an agent can later use it as a selector.

## MCP tool

`send_message` takes `queue` or `topic`, `body` and the optional fields, including `replyTo`, `to` and
`replyToSessionId`. `applicationProperties` sends each JSON value with its type: a string as `string` (an ISO 8601
date stays a string), a whole number in the range of `long` as `long`, any other number as `double`, `true` and
`false` as `bool`; `null`, objects and arrays are refused, naming the key. Before 2.0.0 numbers and booleans went out
as text. `timeToLiveSeconds` is a number, and `scheduledEnqueueTimeUtc` ISO 8601 with `Z` or an offset only. It
returns the message ID, and the sequence number when the message was scheduled. See
[`docs/mcp-server.md`](../mcp-server.md).
