# Re-send from dead-letter

Sends a copy of selected dead-lettered messages back to their entity, then removes the originals. From the Dead-letter
tab and through the MCP tool `resend_dead_letter`. Released in 1.0.0; the message ID rule came in 1.1.0 as a bug fix.

## What is sent

- The copy keeps the body bytes, content type, subject, correlation ID, session ID and application properties. The
  dead-letter reason and description are removed. The message ID follows the rule below.
- From a subscription the copy goes to its topic, so every subscription whose rules match receives it. The
  confirmation and the tool description say so.

## The pass

Service Bus cannot receive a non-deferred message by sequence number, so the explorer lock-receives from the
dead-letter queue in batches, sends and completes the selected messages, and abandons the others when the pass ends.

- **Send first.** A message is completed only after its copy was sent. After a failed send it stays dead-lettered.
- **Kept locks.** A selected message that stays dead-lettered (failed, dropped as a duplicate, not verifiable) keeps
  its lock and is abandoned when the pass ends, like the unselected ones. Abandoned at once it would come round in the
  next batch and end the pass early.
- **Completion fails.** When the copy was sent but completing the original fails (lock lost, connection drop), the
  outcome is "re-sent with the original kept": the message is on the entity and still dead-lettered. The pass goes on.
- **Cancellation.** Once a copy is being sent, its send and completion finish on their own timeout, not the caller's
  cancellation, so leaving the page cannot leave a duplicate. Cancellation is honoured between messages; the rest are
  not processed and stay dead-lettered.
- **End.** The pass stops when every selected message was handled, the dead-letter queue was read to the end, or a
  message comes round again.
- **Not found or not processed.** A selected message the pass did not receive is "not found" only when an exact peek
  at its sequence number no longer finds it. If it is still there (locked elsewhere, or the pass ended early) it is
  "not processed", with a text saying nothing was sent and it can be re-sent again; if that peek fails, "not
  processed" saying the check failed.
- **Errors mid-pass.** An emulator error after messages were handled stops the pass and keeps the outcomes; the result
  carries the error text and the rest are not processed. An error before anything was handled is thrown, so an unknown
  entity or an unreachable emulator is reported as such. An unexpected exception while one message is handled marks it
  failed ("not known how far its handling got; check the queue and the dead-letter queue"), names only the exception
  type, releases it with the others, and leaves the rest not processed.
- **Verified copies one at a time.** When a kept ID must be verified (below), dead letters are received one at a time,
  because each can take 10 seconds or more and a batch of locks would expire.
- **Delivery count.** Abandoned messages get their delivery count raised by one on Azure Service Bus; emulator 2.0.1
  does not count abandons in the dead-letter sub-queue. The confirmation says both.
- Every received message that was not selected, and every selected one that stays dead-lettered, is released before
  the call returns, so a second call right after finds nothing locked.

Outcomes per selected message: re-sent, re-sent with the original kept (with the reason), failed (with the reason),
not found, not processed (with the reason, unless cancelled).

## Message ID rule

The emulator honours duplicate detection and drops a duplicate silently while the send succeeds. A copy that keeps the
ID of a dead letter inside the detection window would be dropped, and completing the original would lose the message.

- **Automatic** (the UI, and the tool's default): when the target (the queue, or a subscription's topic) has duplicate
  detection, the copy gets a new message ID; otherwise it keeps the ID. The setting is read once per re-send through
  `IEntityService`; if it cannot be read, the re-send is refused before anything is received.
- **New** (tool, `newMessageId` true): always a new ID.
- **Keep** (tool, `newMessageId` false) on an entity with duplicate detection: the original is completed only after
  the copy was seen on the target by a peek within 10 seconds. If not, the original stays and the outcome says the copy
  was not seen: dropped as a duplicate or already taken by a consumer; check that before re-sending with a new ID. A
  topic cannot be peeked, so this combination is refused there. If the peek before the send fails, nothing is sent; if
  the check after the send fails, the outcome is "re-sent with the original kept" and says the copy could not be
  verified.
- Whenever the copy gets a new ID, the original ID goes into the application property `OriginalMessageId`; an existing
  value is kept, so it names the first ID.
- The UI confirmation says when copies get new IDs, and each outcome shows "re-sent as" with the new ID.

## UI

- The confirmation reads the target's duplicate detection before it opens. Meanwhile the action buttons are disabled
  and a second click is ignored. The previous result stays visible until the re-send is confirmed, so cancelling the
  dialog loses nothing. Open issue #9 reports a double click that reads the target twice, and a cancel that clears
  the previous result.
- Disabled on session-enabled entities; hidden in read-only mode.

## MCP tool

`resend_dead_letter` selects by exactly one of `messageId`, `sequenceNumber`, or `bodyField` with `bodyValue` (a
dot-separated path into a JSON body, compared as a string). Several matches without `allMatches` change nothing and
list the matches; no match returns `notFound` with `scanned`. `messageIdMode` is `automatic`, `new` or `keep`. See
[`docs/mcp-server.md`](../mcp-server.md).
