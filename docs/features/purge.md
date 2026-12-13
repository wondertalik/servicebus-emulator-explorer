# Purge

Removes every receivable message of a queue, a subscription or a dead-letter queue. From the explorer and through the
MCP tool `purge`. Released in 1.0.0.

- The confirmation names the entity, the sub-queue and the current peek-based count (with its `+` when capped).
- Receives and completes in batches of 100 with a 2-second receive wait, until a receive comes back empty. An empty
  receive while messages are still there is retried up to a stall limit, because the emulator lags after heavy work.
  Then the number removed is shown and the counts are read again.
- Scheduled and deferred messages cannot be received this way and stay.
- Cancellation (leaving the page, a client that disconnects) stops it, closes the receiver and reports what was
  removed so far. Messages received but not completed come back when their lock is released.
- An emulator error after messages were removed returns the number removed with the error text; before anything was
  removed it is thrown.
- Refused on session-enabled entities; hidden and refused in read-only mode (see [write guard](write-guard.md)).
- The tool has no default sub-queue: the caller names `active` or `dead-letter`. It returns the number removed and
  `complete`, false when the emulator lagged or the call was stopped.
