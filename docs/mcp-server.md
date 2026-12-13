# MCP server

The explorer serves the [Model Context Protocol](https://modelcontextprotocol.io) at `/mcp`, so an AI coding agent on your machine can inspect and replay messages on the local Service Bus emulator. This page is the reference: settings, registration, every tool with its parameters, results and errors, and the limits. The README has the short version.

## Turning it on

| Setting | Environment variable | Default | Purpose |
|---|---|---|---|
| `Explorer:McpEnabled` | `EXPLORER_MCP_ENABLED` | `false` | Maps the endpoint. When false, every request to `/mcp` gets 404. |
| `Explorer:McpToken` | `EXPLORER_MCP_TOKEN` | (empty) | When set, every request needs `Authorization: Bearer <token>`. At least 32 characters and no whitespace at either end, or the explorer does not start. |
| `Explorer:McpAllowedHosts` | `EXPLORER_MCP_ALLOWED_HOSTS` | `localhost;127.0.0.1;[::1]` | Host names accepted in the `Host` and `Origin` headers, separated by `;`. The port is not compared. |

Generate a token with `openssl rand -hex 32`. Keep it in the environment or in user secrets; `appsettings.json` keeps the key empty, and the config guard refuses a value there. [Keeping the token in your shell](#keeping-the-token-in-your-shell) shows where to store it for Claude Code.

With the repository's compose stack, add the variables to the hand-made `.env` file (see the README); `docker-compose.explorer.yaml` passes them to the explorer. In your own compose file, add them to the explorer service:

```yaml
    environment:
      EXPLORER_MCP_ENABLED: "true"
      EXPLORER_MCP_TOKEN: ${EXPLORER_MCP_TOKEN}
```

From source: `EXPLORER_MCP_ENABLED=true dotnet run --project src/ServiceBusEmulatorExplorer` serves it on <http://localhost:8390/mcp>.

## Registering it in Claude Code

```bash
# without a token
claude mcp add --transport http servicebus-explorer http://localhost:8390/mcp

# with a token
claude mcp add --transport http servicebus-explorer http://localhost:8390/mcp --header "Authorization: Bearer <token>"
```

The URL is the same from source and in compose; use your port instead if you set `EXPLORER_HTTP_PORT`. Remove it again with `claude mcp remove servicebus-explorer`.

The header value is the word `Bearer`, a space, and the token; the bare token gets 401.

### In every project, or only in one

Without a scope, `claude mcp add` registers the server for the folder you run it in (scope `local`), so a session started in another folder does not see it. To have it in all your projects, register it once with `-s user`:

```bash
claude mcp add -s user --transport http servicebus-explorer http://localhost:8390/mcp --header "Authorization: Bearer <token>"
```

A folder's own entry takes priority over the user-wide one. After changing the port or the token, remove a stale entry from inside that folder with `claude mcp remove servicebus-explorer -s local`. `claude mcp get servicebus-explorer` shows which scope and URL a folder uses and whether it connects.

### Adding it by hand

A `.mcp.json` file at the repository root registers the server for everyone who works in the repository. It can be committed, because it only names the variables and never holds the token:

```json
{
  "mcpServers": {
    "servicebus-explorer": {
      "type": "http",
      "url": "http://localhost:${EXPLORER_HTTP_PORT:-8390}/mcp",
      "headers": { "Authorization": "Bearer ${EXPLORER_MCP_TOKEN}" }
    }
  }
}
```

- Claude Code replaces `${VAR}` with the value of the variable, and `${VAR:-default}` with the default when the variable is not set. This works in `url`, `headers`, `command`, `args` and `env`.
- Never write the token itself into the file.
- Without a token, leave out the `headers` block.
- The first time Claude Code sees a project server, it asks you to approve it.
- `claude mcp add --scope project ...` writes the same file for you.
- `claude mcp list` and `claude mcp get servicebus-explorer` show the `${...}` references by name, not their values.

For your own machine only, there is the same entry in the `local` or `user` scope (see "In every project, or only in one" above). Your shell expands a variable inside double quotes before `claude` runs, so the token would be stored as plain text in `~/.claude.json`. To keep the reference instead, use single quotes:

```bash
claude mcp add -s user --transport http servicebus-explorer http://localhost:8390/mcp --header 'Authorization: Bearer ${EXPLORER_MCP_TOKEN}'
```

Run `claude mcp get servicebus-explorer` afterwards. If it shows `${EXPLORER_MCP_TOKEN}` by name, the reference was kept. The `.mcp.json` file is the simpler choice when the repository has one.

### Keeping the token in your shell

Claude Code reads the variables from the shell it is started from. Generate the token once, with `openssl rand -hex 32`, give the same value to the explorer, and add it to the file your shell reads at start-up:

```bash
# zsh: in ~/.zshrc
export EXPLORER_MCP_TOKEN=<token>

# bash: in ~/.bashrc (on macOS, ~/.bash_profile for login shells)
export EXPLORER_MCP_TOKEN=<token>
```

- fish: `set -Ux EXPLORER_MCP_TOKEN <token>`, or a line `set -gx EXPLORER_MCP_TOKEN <token>` in `~/.config/fish/config.fish`.
- PowerShell: `[Environment]::SetEnvironmentVariable('EXPLORER_MCP_TOKEN', '<token>', 'User')`, or a line `$env:EXPLORER_MCP_TOKEN = '<token>'` in the file `$PROFILE` points to.

Then open a new terminal (or `source` the file), start `claude` from it again, and run `claude mcp get servicebus-explorer`.

To keep the token per project instead of in your global shell setup, use [direnv](https://direnv.net): put `export EXPLORER_MCP_TOKEN=<token>` in a `.envrc` at the repository root and run `direnv allow`. Keep `.envrc` out of git. direnv's `dotenv` command can load the compose env file instead, so Docker Compose and Claude Code share one value; it loads every line of the file, not only the token.

The explorer needs the same value. Set `EXPLORER_MCP_ENABLED=true` and `EXPLORER_MCP_TOKEN` in the compose environment or env file, as described in [Turning it on](#turning-it-on) and the README's [MCP server](../README.md#mcp-server) section, and restart the explorer after a change.

### Other agents

Any client that speaks Streamable HTTP can use the endpoint. Most take an entry of this shape in their MCP configuration; the file and the exact field names differ per client, so check its documentation:

```json
{
  "mcpServers": {
    "servicebus-explorer": {
      "type": "http",
      "url": "http://localhost:8390/mcp",
      "headers": { "Authorization": "Bearer <token>" }
    }
  }
}
```

### When it does not connect

| What you see | Cause | Fix |
|---|---|---|
| 401 | A token is set and the request has none, a wrong one, or the header lacks `Bearer`; or the explorer and Claude Code hold different values | Compare both values, and register again with `--header "Authorization: Bearer <token>"`, or fix `.mcp.json`. `claude mcp get servicebus-explorer` shows the entry |
| Missing environment variables: `EXPLORER_MCP_TOKEN` (in `claude mcp list` or `/mcp`) | The variable is not exported in the shell that started `claude`; the server loads with the text `${EXPLORER_MCP_TOKEN}` unexpanded | Export it, see [Keeping the token in your shell](#keeping-the-token-in-your-shell), and start `claude` again |
| 403 | The `Host` or `Origin` of the request is not in the allowed hosts | Add the name to `EXPLORER_MCP_ALLOWED_HOSTS` |
| 404 | The endpoint is off | Set `EXPLORER_MCP_ENABLED=true` and restart the explorer |
| Connection reset or refused | Nothing, or another program, listens on that port: for example another emulator already uses 8390 | Give the explorer a free port with `EXPLORER_HTTP_PORT` and register the new URL |
| Works in one folder only | The server was registered without `-s user` | See "In every project, or only in one" |

From source, the settings can also go into .NET user secrets instead of environment variables. Use the configuration keys there (`Explorer:McpEnabled`, `Explorer:McpToken`, `Explorer:HttpPort`), not the flat variable names.

### From another container

Call it by the explorer's compose service name, and add that name to the allowed hosts, because the `Host` header then carries it. For a service named `servicebus-emulator-explorer`, in its `environment`:

```yaml
      EXPLORER_MCP_ALLOWED_HOSTS: "localhost;127.0.0.1;[::1];servicebus-emulator-explorer"
```

The URL is `http://servicebus-emulator-explorer:8390/mcp`, or the port you set in `EXPLORER_HTTP_PORT`.

### Calling it without a client

The endpoint speaks stateless Streamable HTTP: one `POST` per request, no session and no handshake needed. GET and DELETE answer 405. For example, listing the tools:

```bash
curl -s http://localhost:8390/mcp \
  -H "Content-Type: application/json" \
  -H "Accept: application/json, text/event-stream" \
  -H "Authorization: Bearer $EXPLORER_MCP_TOKEN" \
  -d '{"jsonrpc":"2.0","id":1,"method":"tools/list"}'
```

The answer is one server-sent event whose `data:` line holds the JSON-RPC result. Leave out the `Authorization` header when no token is set.

The server reports the explorer's release version as its version. A build from source between releases reports the previous release.

## Security

- **No login.** Publishing the port on `127.0.0.1` keeps other machines out, but any program on your machine can reach it; that is not authentication. Set the token whenever the endpoint is on; without one the explorer logs a warning at start-up.
- **Token.** Accepted only in the `Authorization` header, never in the query string, compared in constant time whatever its length (SHA-256 digests of both sides are compared), never logged and never returned. A missing or wrong token gets 401 with `WWW-Authenticate: Bearer`.
- **Host and Origin.** A `Host` that is not an allowed host gets 403. An `Origin` that is present and whose host is not allowed, including `Origin: null`, gets 403; a request without `Origin`, as command-line agents send, passes. This is the DNS-rebinding protection the MCP specification asks for. It applies to `/mcp` only: the UI and the health endpoints answer behind any host name. Only the host of the `Origin` is compared, not its port; a page on another local port still cannot call a tool, because the endpoint takes `application/json` only and a browser asks for permission (a preflight, which gets none) before it sends that type across origins.
- **Read-only mode.** With `EXPLORER_READONLY=true` the server does not know `send_message`, `resend_dead_letter` and `purge`: they are absent from the tool list, and calling one is the protocol error -32602 "Unknown tool". The explorer's message service refuses writes on its own as well.
- **Hints are not controls.** Each tool tells the client whether it is read-only, destructive or idempotent, so the client can ask you before a change. Clients should not trust such hints from servers they do not know; the explorer's own protection is the token and read-only mode.
- **No message content in logs.** Tool calls are logged with the tool name, entity, counts and outcome. Message bodies, application property values, message IDs given as selectors and body-field values are never logged, at any level, and never put into an error message.
- **Emulator only.** No tool takes a host, port or connection string; everything goes to the emulator the explorer is configured for.

## Tools

Every tool takes the entity as `queue`, or as `topic` together with `subscription` (`send_message` takes `queue` or `topic`). Parameter and result field names are camelCase. Every tool returns its result both as structured content, described by an output schema, and as the same JSON in a text block. Every result field listed below is always present: a field without a value is `null`, never left out, as the output schema requires. All six are closed world: they touch only the local emulator.

### `list_entities` (read-only)

Lists the queues, and the topics with their subscriptions, with status and whether each requires sessions.

| Parameter | Type | Default | Meaning |
|---|---|---|---|
| `includeCounts` | boolean | `true` | Count the messages of every queue and subscription by peeking, one entity at a time. False is faster and returns names and status only. |

Result: `queues[]` with `name`, `status`, `requiresSession`, `counts`; `topics[]` with `name`, `status` and `subscriptions[]` (`name`, `status`, `requiresSession`, `counts`). `counts` has `active`, `scheduled` and `deadLetter`, each `{ count, atLeast }`; `atLeast` is true when counting stopped at 1000, so counts are lower bounds. `counts` is null when `includeCounts` is false.

Example: `{}` returns, among others, `{"name":"orders","status":"Active","requiresSession":false,"counts":{"active":{"count":7,"atLeast":false},"scheduled":{"count":1,"atLeast":false},"deadLetter":{"count":3,"atLeast":false}}}`.

### `peek_messages` (read-only)

Reads messages or dead letters without locking, removing or changing them, and without raising a delivery count. Works on session-enabled entities without a session.

| Parameter | Type | Default | Meaning |
|---|---|---|---|
| `queue`, or `topic` and `subscription` | string | | The entity |
| `subQueue` | string | `active` | `active` or `dead-letter` |
| `maxCount` | integer | `10` | 1 to 100 |
| `fromSequenceNumber` | integer | the start | Start here; pass the previous page's `nextSequenceNumber` |
| `maxBodyBytes` | integer | `16384` | 1 to 262144 |

Result: `entity` (for example `queue orders`), `subQueue`, `nextSequenceNumber` (null at the end) and `messages[]` with `sequenceNumber`, `messageId`, `state`, `enqueuedTime`, `deliveryCount`, `contentType`, `subject`, `correlationId`, `sessionId`, `timeToLive`, `applicationProperties`, `deadLetterReason`, `deadLetterErrorDescription`, `deadLetterSource` and the body. `timeToLive` is a duration written `hh:mm:ss`, for example `00:30:00` (a part of a second, when there is one, follows as `.fffffff`).

The body comes in exactly one of three fields: `bodyJson` when the whole body is valid JSON nested at most 48 levels deep, `bodyText` when it is UTF-8 text, `bodyBase64` otherwise. A body that is the JSON literal `null` comes as `bodyText` "null", so that one field is always set. `bodyBytes` is the full size; `bodyTruncated` is true when the body was cut at `maxBodyBytes`, in which case a JSON body comes as text, cut at a character boundary.

Example: `{"queue":"orders","subQueue":"dead-letter","maxCount":5}`.

### `send_message` (changes data, not idempotent)

Sends one message. A message to a topic reaches every subscription whose rules match.

| Parameter | Type | Default | Meaning |
|---|---|---|---|
| `queue` or `topic` | string | | Where to send |
| `body` | string | | Required |
| `contentType` | string | `application/json` | A JSON content type requires a valid JSON body |
| `subject`, `correlationId`, `sessionId` | string | | `sessionId` is required by a session-enabled queue |
| `replyTo`, `to`, `replyToSessionId` | string | | Carried with the message for the receiver; Service Bus does not act on them |
| `messageId` | string | a new GUID | |
| `applicationProperties` | object | | Names with string, number or boolean values, each sent with its type: a string as `string`, a whole number in the `long` range as `long`, any other number, such as `1.0` or `1e2` (a fraction or an exponent), as `double`, `true`/`false` as `bool`. A date is sent as the string it is written as. Before 2.0.0 numbers and booleans were sent as their text |
| `timeToLiveSeconds` | integer | the entity's | At most 3600 |
| `scheduledEnqueueTimeUtc` | string | | To schedule the message: ISO 8601 with `Z` or an offset, `yyyy-MM-ddTHH:mm:ssZ` or `yyyy-MM-ddTHH:mm:ss+hh:mm`, for example `2026-12-02T10:30:00Z`. Seconds and fractions may be left out. A time without `Z` or offset, a date alone and any other notation are refused |

Refused before anything is sent, as in the UI: more than 256 KB (body and properties as UTF-8), a time to live of 0 or more than an hour, invalid JSON with a JSON content type (the message gives line and byte, never the body), and a session-enabled queue without a session ID.

Result: `target`, `messageId`, and for a scheduled message `sequenceNumber` and `scheduledEnqueueTimeUtc`.

Example: `{"queue":"orders","body":"{\"orderId\":\"ORD-10450\"}","subject":"order-created","applicationProperties":{"priority":"high"}}`.

### `resend_dead_letter` (changes data, not idempotent)

Re-sends dead letters of a queue or subscription and removes them from the dead-letter queue. Each copy keeps the body, content type, subject, correlation ID, session ID and application properties, without the dead-letter reason and description. The copy is sent first, and the dead letter is removed only after the send succeeded. From a subscription the copy goes to the topic, so every subscription whose rules match receives it. Refused on session-enabled entities.

| Parameter | Type | Default | Meaning |
|---|---|---|---|
| `queue`, or `topic` and `subscription` | string | | The entity whose dead-letter queue is read |
| `messageId` | string | | Selector: the dead letter with this message ID |
| `sequenceNumber` | integer | | Selector: the dead letter with this sequence number |
| `bodyField` and `bodyValue` | string | | Selector: a dot-separated path into a JSON body, such as `order.id` (a number selects an array element), and the value it must have, compared as text (numbers and booleans as written in JSON). `bodyValue` "null" matches a JSON `null` as well as the string "null" |
| `allMatches` | boolean | `false` | Re-send every match when several match |
| `newMessageId` | boolean | not given | The message ID rule below |

Give exactly one selector. Matches are found by peeking the whole dead-letter queue, which locks nothing. When nothing matches, the result has `notFound` true and `scanned`, the number of dead letters examined. When several match and `allMatches` is false, nothing is re-sent and `matches` lists their sequence numbers. Dead letters read but not selected, and selected ones that stay dead-lettered (`failed`, `droppedAsDuplicate`), are held until the call ends and released before it returns, so a second call right after finds nothing locked. If the emulator fails in the middle of a call, the result still lists what was done: `note` says the call stopped on an error and the rest are `notProcessed`. Only an error before anything was handled is returned as an error.

**Message ID rule.** On an entity with duplicate detection, a copy that keeps the dead letter's message ID is dropped silently by the broker while the send succeeds, as long as the ID is inside the detection window. Removing the dead letter after such a send would lose the message. So:

- `newMessageId` not given (automatic): the copy gets a new ID when the target (the queue, or the subscription's topic) has duplicate detection, and keeps the ID otherwise.
- `true`: always a new ID.
- `false`: keep the ID. On a queue with duplicate detection the dead letter is removed only after the copy was seen on the queue by a peek within 10 seconds. If it is not seen, the dead letter stays and the outcome is `droppedAsDuplicate`: either the broker dropped the copy as a duplicate, or a consumer (your running app) already received it. Check which before re-sending with `newMessageId` true, which would otherwise process the message twice. If the check cannot run before the send, nothing is sent (`failed`); if it fails after the send, the dead letter stays and the outcome is `resentOriginalKept`, because the queue may now hold the copy. On a topic with duplicate detection, `false` is refused: a copy sent to a topic cannot be checked by a peek.
- Whenever the copy gets a new ID, the original ID is kept in the application property `OriginalMessageId`; a copy of a copy keeps the first ID.

Result: `entity`, `target` (where the copies went), `resent` (the number of copies sent: outcomes with status `resent` and those with `resentOriginalKept`), `notFound`, `scanned`, `matches`, `messageIdMode` (`automatic`, `new` or `keep`), `newMessageIds`, `note` (how to go on, when nothing was re-sent, the call was stopped or stopped on an error, or messages were left unprocessed) and `outcomes[]` with `sequenceNumber`, `status`, `originalMessageId`, `newMessageId` and `error`. A status is one of:

| Status | Meaning |
|---|---|
| `resent` | The copy was sent and the dead letter removed |
| `resentOriginalKept` | The copy was sent, but the dead letter could not be removed, or the copy could not be verified: it may now be on the entity and still in the dead-letter queue |
| `failed` | Nothing was sent and the dead letter stays, with the cause in `error`. The one exception: when handling the message failed unexpectedly, `error` says that it is not known how far it got and to check the queue and the dead-letter queue before re-sending |
| `notFound` | The dead letter is no longer in the dead-letter queue: the call did not receive it, and a peek at its sequence number did not find it either |
| `notProcessed` | Nothing was sent for this message. Either the call was stopped or stopped on an error before it, or the message could not be received although it is still dead-lettered (locked by another receiver, or the call took longer than the message locks); `error` says which. Call again to re-send it |
| `droppedAsDuplicate` | The copy kept its ID and was not seen on the queue within 10 seconds; the dead letter stays |

Example: `{"queue":"orders","bodyField":"order.id","bodyValue":"ORD-10421"}`.

### `dead_letter_message` (changes data, not idempotent)

Moves active messages of a queue or subscription to its dead-letter queue, with a reason and description you choose. It is meant for testing dead-letter handling and the re-send without a hand-written client. From a subscription only that subscription's copy is dead-lettered. Refused on session-enabled entities.

**Only the messages at the front of the queue can be dead-lettered.** The broker hands out messages in order and cannot receive one chosen message, so the selected messages must be the entity's first active ones. Scheduled and deferred messages do not count as being in front, and cannot be selected. When other messages are in front, the call is an error that says how many, and nothing is changed: select them too (`allMatches`), or receive or purge them first.

| Parameter | Type | Default | Meaning |
|---|---|---|---|
| `queue`, or `topic` and `subscription` | string | | The entity whose active messages are read |
| `messageId` | string | | Selector: the message with this message ID |
| `sequenceNumber` | integer | | Selector: the message with this sequence number |
| `bodyField` and `bodyValue` | string | | Selector: a dot-separated path into a JSON body and the value it must have, as for `resend_dead_letter` |
| `allMatches` | boolean | `false` | Dead-letter every match when several match |
| `reason` | string | `DeadLetteredByExplorer` | The dead-letter reason, at most 4096 characters |
| `description` | string | none | The dead-letter description, at most 4096 characters |

Give exactly one selector. Matches are found by peeking the active messages, which locks nothing. When nothing matches, the result has `notFound` true and `scanned`, the number of messages examined. When several match and `allMatches` is false, nothing is changed and `matches` lists their sequence numbers. Exactly as many messages are received as were selected, never more.

Result: `entity`, `deadLettered` (the number moved), `notFound`, `scanned`, `matches`, `forwardedTo` (when messages were selected for dead-lettering: the entity the dead letters go to if this entity forwards them; otherwise `null`; they are then not in this entity's dead-letter queue), `released` (sequence numbers of messages that were received without being selected and put back at once; normally empty), `note` (how to go on, when there is something to say) and `outcomes[]`, each with `sequenceNumber`, `status`, `messageId` and `error`.

| Status | Meaning |
|---|---|
| `deadLettered` | The message is in the dead-letter queue with the reason and description |
| `notFound` | The message was gone before it was received, for example because your running app consumed it |
| `failed` | The broker refused to dead-letter it; it stays active, and `error` names the cause. After a timeout `error` says instead that the outcome is not known: peek the dead-letter queue before trying again |
| `notProcessed` | The message was not changed: the call was stopped or stopped on an error before it, or it was not received although it is still in the queue; `error` says which. Call again |

`released` is not empty only when the queue changed between the check and the receive, so that the broker handed out a message that was not selected. That message goes back at once; on Azure Service Bus this raises its delivery count by one, and a message that was at its last allowed delivery (the entity's max delivery count) is then dead-lettered by the broker. The call then receives nothing more, so the message is not taken a second time: the selected messages it had not reached are `notProcessed`. The same holds after a `failed` message.

The reason and the description are shown by `peek_messages` with `subQueue` `dead-letter` (`deadLetterReason`, `deadLetterErrorDescription`). `resend_dead_letter` brings the message back.

Example: `{"queue":"orders","messageId":"order-10421","reason":"ValidationFailed","description":"price is missing"}`.

### `purge` (destructive, idempotent)

Removes every message that can be received from one sub-queue of a queue or subscription. The other sub-queue is not touched; scheduled and deferred messages stay. Refused on session-enabled entities.

| Parameter | Type | Default | Meaning |
|---|---|---|---|
| `queue`, or `topic` and `subscription` | string | | The entity |
| `subQueue` | string | required | `active` or `dead-letter`; purge never picks one for you |

Result: `entity`, `subQueue`, `removed`, `complete` and `note`. `complete` is false when the emulator stopped handing out messages that a peek still finds, when the call was stopped (the client gave up), and when the emulator failed after some messages were removed; `note` says which, `removed` is what was removed until then, and calling `purge` again removes the rest. An error before anything was removed is returned as an error.

Example: `{"queue":"orders","subQueue":"dead-letter"}`.

## Errors

| What happened | What the agent gets |
|---|---|
| A wrong or missing argument | A tool result with `isError` true, naming the argument and what it must be |
| A refusal (limits, session-enabled entity, keeping the ID on a topic with duplicate detection, messages that are not at the front of the queue) | `isError` true with the cause and, where there is one, the fix |
| An entity that does not exist | `isError` true: "That queue, topic or subscription does not exist on the emulator. list_entities shows the names." |
| The emulator does not answer | `isError` true, naming the host and ports and the settings to check |
| Anything unexpected | `isError` true with the SDK's generic message; the detail goes to the explorer's log |
| A tool that does not exist, including a write tool in read-only mode | Protocol error -32602 "Unknown tool" |
| Endpoint off / wrong method / foreign host or origin / missing token | HTTP 404 / 405 / 403 / 401 |

A call the client gives up on (it disconnects) stops the tool: `purge` stops between messages, `resend_dead_letter` finishes the message it had started and leaves the rest dead-lettered, and `dead_letter_message` finishes the messages it has already received.

## Limits

- **Large queues.** `dead_letter_message` peeks all active messages of the entity, with their bodies, to find matches, whatever the selector, and its front-of-queue check peeks past every scheduled or deferred message in front of the selected ones (it stops only after 1000 active messages that were not selected). `resend_dead_letter` peeks the whole dead-letter queue to find matches, and a kept message ID re-peeks the whole queue every half second for up to 10 seconds per message. All are unbounded by design; on a very large queue they take long. `list_entities` counts at most 1000 messages per sub-queue.
- **10 seconds per kept-ID message.** With `newMessageId` false on a queue with duplicate detection, each message can take up to 10 seconds while its copy is looked for, and dead letters are received one at a time. Messages the call holds are locked for the entity's lock duration (a minute by default); when a call outlasts that, a held message comes round again, the call ends, and the messages it did not reach are `notProcessed`. Select fewer messages per call then.
- **The emulator's limits apply:** 256 KB per message, a time to live of at most an hour, no persistence across a restart, and duplicate detection windows of at most 5 minutes.
- **Tools only.** No resources, prompts or notifications; the endpoint is stateless.
