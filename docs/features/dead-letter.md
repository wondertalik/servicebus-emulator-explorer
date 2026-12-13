# Dead-letter action

Moves the messages at the front of a queue or subscription to its dead-letter queue with a reason and description, so
dead-letter handling and the re-send can be tested without a hand-written client. From the Messages tab and through
the MCP tool `dead_letter_message`. Released in 1.2.0 (issue #21).

## The front-of-queue rule

Service Bus cannot receive one chosen active message; a receive hands out the next ones.

- The action works on the active sub-queue of a queue or subscription. From a subscription only that subscription's
  copy moves.
- **The selected messages must be the first receivable messages of the entity.** Receivable means Active: scheduled
  and deferred messages are skipped when the front is determined, as a receive skips them. With N selected, they must
  be exactly the first N receivable ones.
- The service checks this by peeking before anything is received. Otherwise it refuses with `NotAtFront` (the text
  gives the number of unselected messages in front and says to select them too, or receive or purge them first), or
  with `NotReceivable` for a selected scheduled or deferred message (naming its sequence number and state).
- A selected message gone at the check is reported as not found; the others must still be the front.
- The rule lives in `IMessageService`; the UI and the tool do not check it themselves.
- Dead-lettering from the middle of a queue is out of scope: the messages in front would have to be received and put
  back, raising their delivery counts. It can be added later without a breaking change. It needs the maintainer's
  approval.

## The pass

- After the check the service receives exactly as many messages as were selected, in batches of at most 100, and
  dead-letters each selected one with the reason and description. It never receives more than were selected.
- The queue can change between check and receive (a consumer takes a message). A received message that was not
  selected is put back at once and reported as released; on Azure Service Bus its delivery count rises by one, and at
  its last allowed delivery the broker dead-letters it. This is the only way the action touches an unselected message.
- A selected message the receive does not return is not found when an exact peek no longer finds it, and not processed
  otherwise. An empty receive while a peek still finds a selected message is retried up to the stall limit.
- Cancellation is honoured before a batch is received. A received batch is finished on its own timeout, so no message
  is left locked.
- When the dead-letter call fails for a message (lock lost, for example), it is failed, put back and stays active; the
  rest of its batch is still handled. The text names the reason or exception type, never the exception's text, which
  could repeat the reason. After a timeout it says the outcome is not known. After a batch in which a message was put
  back, no further batch is received: that message is at the front again and would be received once more. The rest
  are then not processed. An error of the receive itself stops the pass and keeps the outcomes.
- When the entity forwards dead-lettered messages (`ForwardDeadLetteredMessagesTo`), the result names the target.

Outcomes per selected message: dead-lettered, not found, failed (with the reason), not processed (with the reason).

## Reason and description

- Reason: required, 1 to 4096 characters, not only white space; default `DeadLetteredByExplorer`, one constant for
  UI and tool.
- Description: optional, at most 4096 characters.
- 4096 is the Service Bus SDK's limit for both. Checked in the [write guard](write-guard.md) as
  `InvalidDeadLetterReason`; the text names which field and the limit, not the value.
- Both are message content: never in a log line or an exception message.

## UI

- The Messages tab has a checkbox column, as the Dead-letter tab does; scheduled and deferred rows have none. The
  selection survives paging.
- A **Dead-letter** button next to Purge, enabled when a message is checked.
- The confirmation names the entity and the number of messages, has Reason (prefilled, required) and Description, and
  says in one line that only messages at the front can be dead-lettered. It names the forwarding target when there is
  one. Invalid values show under the fields as typed, and Confirm stays disabled.
- A refusal is shown with its text and the selection is kept. After the action: the outcomes, both grids peek from the
  start, the counts are read again.
- Hidden in read-only mode. On a session-enabled entity there are no checkboxes and the button is disabled.

## MCP tool

`dead_letter_message`: changes state, not destructive (a re-send brings the message back), not idempotent, closed
world. Same selectors as `resend_dead_letter`, applied to the active sub-queue, plus `allMatches`, `reason` and
`description`. Matches are found by peeking; then the rules above apply through the same service method. Result fields:
`entity`, `deadLettered`, `notFound`, `scanned`, `matches`, `forwardedTo`, `released`, `note`, `outcomes`. See
[`docs/mcp-server.md`](../mcp-server.md).
