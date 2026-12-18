# Features

How the explorer behaves today, feature by feature, with the rules and decisions behind it. These pages replace
the specification the project was built from; that specification, its plan and its task list are archived in
[`tasks/archive/`](../../tasks/archive/main/spec.md) and are no longer updated.

The [README](../../README.md) is the user's view of the same features. These pages are the maintainer's view: what a
change must keep, and why.

| Page | Covers |
|---|---|
| [Entity lists](entity-lists.md) | Navigation bar, Queues and Topics lists, topic page, message counts, entity properties |
| [Message explorer](message-explorer.md) | Peek, the message grid, rows and checkboxes, the message panel, URLs, settings, copy |
| [Write guard and read-only mode](write-guard.md) | The one guard every write passes, refusals, `EXPLORER_READONLY`, session entities |
| [Send](send.md) | The send panel, repeat send and `send_message` |
| [Re-send from dead-letter](resend.md) | The re-send pass, the message ID rule, outcomes |
| [Purge](purge.md) | Emptying a queue, subscription or dead-letter queue |
| [Dead-letter action](dead-letter.md) | Dead-lettering the messages at the front of a queue |
| [Receive mode](receive-mode.md) | PeekLock and ReceiveAndDelete, locks held by the page |
| [MCP server](mcp-server.md) | Design and security of the `/mcp` endpoint; the tool reference is [`docs/mcp-server.md`](../mcp-server.md) |
| [Configuration](configuration.md) | Settings, sources and validation |
| [Health and container](health-and-container.md) | Health endpoints, the image, the local compose stack |
| [Emulator limits](emulator-limits.md) | What the emulator does differently, and how the explorer deals with it |
| [Releases](releases.md) | Versioning, breaking changes, the project page |

Other guides: [Aspire](../aspire.md), [agent secret access](../agent-secret-access.md),
[config secret guard](../config-secret-guard.md).

## Rules for every feature

- Local development only: the explorer talks to the Service Bus emulator, never to a real Azure namespace, and has no
  authentication of its own.
- One emulator namespace per explorer, and exactly one AMQP connection to it for the whole process.
- The explorer never creates, changes or deletes queues, topics, subscriptions or rules. Entities come from the
  emulator's `Config.json`.
- Message content (bodies, application property values, dead-letter reasons and descriptions, selector values) never
  goes into a log line or an exception message, at any level.
- Every host and port is configurable.

## Out of scope

- Metrics and charts (the emulator produces none).
- Creating, editing or deleting entities.
- Real Azure namespaces, Entra ID or any authentication beyond the optional MCP token.
- Session-aware receive, scheduled-message cancellation, deferred-message retrieval, Defer, lock renewal.
- Export of messages to files.

## Adding or changing a feature

A new feature gets its own board in `tasks/`: `spec-<feature>.md`, `plan-<feature>.md` and `todo-<feature>.md`.
When it ships, its page here is written or updated to describe the result, and the board moves to
`tasks/archive/<feature>/`. A decision that changes later is changed on its page here.
