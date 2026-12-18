# Receive mode

The Receive Mode of the Azure portal's Service Bus Explorer: receive the next messages of a queue or subscription,
under a lock or by removing them, and settle the locked ones by hand. UI only. Released in 1.2.0 (issue #29).

## The mode switch

- A select in the explorer toolbar: **Peek mode** (default) and **Receive mode**. No visible label; "Mode" is its
  accessible name. It applies to the open tab, Messages or Dead-letter.
- Not rendered in read-only mode; disabled on session-enabled entities.
- Not in the URL and not stored: opening a link never receives anything. In Receive mode an open message does not set
  `?message=`.
- In Receive mode the grid shows only what this page received. Peek-mode actions (Purge, Re-send, the front-of-queue
  Dead-letter, Peek from start, paging) are not shown, so they never meet the page's own locks. Send and Refresh stay.
- Switching to Peek mode, switching the tab, opening another entity and leaving the page end the receive, with no
  confirmation: nothing is lost.

## Receiving

- **Receive messages** opens a side panel at the right edge (not a modal; it closes by Close, its cross, or a receive):
  - Receive mode: **PeekLock** (default every time the panel opens) or **ReceiveAndDelete**.
  - Number of messages: 1 to 100, default 1. Max wait: 1 to 60 seconds, default 10. These two are remembered while
    the page lives.
- For PeekLock the panel shows the entity's lock duration, says every receive counts as a delivery (at the max
  delivery count the broker dead-letters the message), and that held messages are not delivered to the application's
  consumers. For ReceiveAndDelete it says the messages are removed and exist only on this page; the button reads
  "Receive and delete". That button and its text are the only confirmation.
- A receive returns what arrived within the wait, possibly nothing: "No messages received within {n} s" is not an
  error.
- Invalid values show under the fields and disable Receive; the [write guard](write-guard.md) checks the same limits.
- Receiving again keeps the locked messages held and adds the new ones; settled, expired and Removed rows are cleared.
  A row whose action failed is kept while its lock time has not passed. At most 100 locked messages are held.
- A receive cancelled while it waits releases what it had received.

## Received messages

- Columns as in Peek mode, plus **Status** and, for PeekLock, **Locked until** (in the time setting). Status: Locked,
  Completed, Abandoned, Dead-lettered, Lock expired, Removed, Failed.
- A click on a row shows the received message itself in the message panel under the list, so it works after removal;
  Copy works. Rows and checkboxes follow the rules of the
  [message explorer](message-explorer.md#rows-and-checkboxes): a row click checks only that row, two or more checked
  rows show "Selected {n} messages", and an action closes the open message. Nothing of this is in the URL.
- Locked rows have a checkbox, and select all covers the locked rows; a row that is no longer locked loses its check
  mark and still opens on a click. Actions: **Complete**, **Abandon**, **Dead-letter** (the dialog of the
  [dead-letter action](dead-letter.md) without the front-of-queue line; not offered on the Dead-letter tab).
- One outcome per message; the counts are read again. A lost lock turns the row to Lock expired and says the message
  is back on the entity. The emulator reports a lost lock for Complete and Dead-letter but accepts an Abandon after the
  lock ran out; that is reported as abandoned.
- A lock that runs out while idle turns the row to Lock expired from the message's `LockedUntil`, without a broker
  call. No action is retried; after a timeout the row is Failed and the outcome is unknown.
- Delivery count: the received message shows the count including this delivery; a peek shows it once the message was
  abandoned or its lock ran out (the emulator counts as Azure does).

## Holding and releasing locks

- A PeekLock receive keeps its `ServiceBusReceiver` open over the single AMQP connection until everything it holds is
  settled or released.
- The held messages belong to the page. Other tabs, users and the MCP server see them as locked messages that a receive
  skips and a peek still shows; counts do not change.
- Ending the receive, and disposing the page for any reason, abandons every message still locked and closes the
  receiver, on its own timeout. If that fails, the locks expire after the lock duration. A vanished browser is released
  when Blazor disposes the circuit; a stopped process leaves the locks to expire.
- `IMessageService` returns a handle (`IReceivedBatch`, `IAsyncDisposable`) with the messages and Complete, Abandon and
  Dead-letter by sequence number. The page owns and disposes it; nothing lives in a singleton.

## Not there

Defer (a deferred message could not be received again), lock renewal, choosing which messages to receive, session
entities, scheduled and deferred messages, re-sending a received message, export, and an MCP tool (a lock held between
tool calls would need per-client server state). Lock renewal, Defer, holding locks outside the page, and raising the
cap of 100 need the maintainer's approval.
