# Send

Sends one test message to a queue or topic, from the UI and through the MCP tool `send_message`. Released in 1.0.0;
the generated message ID and the JSON error position came in 1.1.0.

## The dialog

- Target: the queue, or the topic (from the topic page, or a subscription's explorer: its topic). A message sent to a
  topic reaches every subscription whose rules match; the dialog says so.
- Fields: body, content type (default `application/json`), subject, message ID, correlation ID, session ID,
  application properties as key/value rows, time to live, scheduled enqueue time (UTC).
- Required, and marked with a red star: the session ID on a session-enabled queue, and the body while the content type
  is JSON (an empty body is not valid JSON). Nothing else is required.

## Checks before the broker is called

Made by the [write guard](write-guard.md), the same for the dialog and the tool:

- At most 256 KB, counted as the UTF-8 bytes of the body and the properties (`TooLarge`).
- A time to live above 0 and at most 1 hour, the emulator's maximum (`InvalidTimeToLive`).
- With a JSON content type (`application/json` or `+json`), a valid JSON body (`InvalidJson`). The refusal gives the
  line and byte of the error, not the parser's text, which can quote the body.
- On a session-enabled queue, a session ID (`SessionIdRequired`).

A refusal by the broker is shown with its text.

## Message ID

A message sent without a message ID gets a new GUID from the explorer, so the sender learns it. The log line of a send
does not contain the message ID, because an agent can later use it as a selector.

## MCP tool

`send_message` takes `queue` or `topic`, `body` and the optional fields; `applicationProperties` are strings,
`timeToLiveSeconds` a number, and `scheduledEnqueueTimeUtc` ISO 8601 with `Z` or an offset only (anything else is
refused, naming the format). It returns the message ID, and the sequence number when the message was scheduled. See
[`docs/mcp-server.md`](../mcp-server.md).
