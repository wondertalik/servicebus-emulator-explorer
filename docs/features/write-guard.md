# Write guard and read-only mode

Every action that changes messages goes through one guard in the service layer. The UI hides or disables controls,
but the guard's refusal is what the tests prove.

## The guard

- Every write method of `IMessageService` passes `WriteGuard` first. It refuses with a typed `WriteRefusedException`
  before the broker is called.
- Refusals (`WriteRefusal`):

| Refusal | When |
|---|---|
| `ReadOnly` | Any write in read-only mode |
| `SessionEntity` | A receive-based action on a session-enabled entity |
| `SessionIdRequired`, `TooLarge`, `InvalidTimeToLive`, `InvalidJson` | [Send](send.md) checks |
| `DuplicateDetectionUnknown` | Re-send cannot read whether the target has duplicate detection |
| `KeptIdNotVerifiable` | Re-send keeping the ID on a topic with duplicate detection, where the copy cannot be peeked |
| `NotAtFront`, `NotReceivable` | The [dead-letter action](dead-letter.md)'s front-of-queue rule |
| `InvalidDeadLetterReason` | Reason or description outside the limits |
| `InvalidReceiveOptions` | [Receive mode](receive-mode.md) number or wait outside the limits |
| `AlreadyDeadLettered` | Dead-letter of a message received from the dead-letter sub-queue in Receive mode |
- A refusal's text names the argument and the limit, never a value, and never message content.
- The UI and the MCP tools call the same service methods and the same guard. There is no tool-only or UI-only write
  path.

## Read-only mode

`EXPLORER_READONLY=true` (default `false`), for a team that shares an emulator.

- The UI does not render Send, Re-send, Dead-letter, Purge or the Receive mode switch.
- The MCP server does not know its four write tools: they are removed from its tool collection when its options are
  built, so `tools/list` shows two tools and a call to a write tool is the protocol error "Unknown tool". There is no
  separate MCP write switch.
- The guard refuses every write with `ReadOnly`, whatever calls it.

## Session-enabled entities

- Peek works without a session. Send works with a session ID and requires one on a session-enabled queue.
- Re-send, purge, dead-letter and Receive mode need a receive, which needs a session there. They are disabled with a
  tooltip that says why, and the guard refuses them with `SessionEntity`. Session-aware receive is out of scope.

## Senders and receivers

- Created per operation over the single `ServiceBusClient` and disposed afterwards.
- One exception: a PeekLock receive in Receive mode keeps its receiver until its messages are settled or released.
  That adds an AMQP link, not a connection.
