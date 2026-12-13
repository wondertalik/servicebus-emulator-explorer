# MCP server

Lets an AI coding agent on the developer's machine inspect and replay messages on the local emulator through the
running explorer. Released in 1.1.0; `dead_letter_message` came in 1.2.0. The tool reference and client setup are in
[`docs/mcp-server.md`](../mcp-server.md); this page is the design.

## Transport

- `ModelContextProtocol.AspNetCore` (the official C# SDK), Streamable HTTP on one endpoint, `POST /mcp`, stateless:
  no sessions, no `Mcp-Session-Id`, no legacy SSE endpoints. One stateless server serves current and older protocol
  revisions; tests pin one client to 2026-07-28 and one to 2025-06-18.
- Off by default. When off, `/mcp` answers 404 for every method; when on, GET and DELETE answer 405 with
  `Allow: POST`. (The explorer answers these itself, because the Razor catch-all route would otherwise take the path.)
- The tools call `IEntityService`, `IMessageService` and `WriteGuard`. No second `ServiceBusClient`.
- Tools only: no resources, prompts, sampling, elicitation, stdio transport or OAuth.

## Settings

| Setting | Environment variable | Default |
|---|---|---|
| `Explorer:McpEnabled` | `EXPLORER_MCP_ENABLED` | `false` |
| `Explorer:McpToken` | `EXPLORER_MCP_TOKEN` | empty |
| `Explorer:McpAllowedHosts` | `EXPLORER_MCP_ALLOWED_HOSTS` | `localhost;127.0.0.1;[::1]` |

- A token shorter than 32 characters, or one that starts or ends with white space (the HTTP stack trims header values,
  so it could never match), stops the explorer naming the setting, never the value.
- `Explorer:McpToken` stays empty in `appsettings.json`; the config guard treats it as sensitive.

## Security

The SDK validates neither `Origin` nor `Host` and has no authentication, and in stateless mode a bare `tools/call` is
executed. The explorer's own endpoint filter on `/mcp` is the only gate. It runs, in order:

1. **Host**: a `Host` not among the allowed hosts gets 403.
2. **Origin**: an `Origin` present whose host is not allowed, including `Origin: null`, gets 403. No `Origin` (what
   command-line agents send) is accepted. The port is not compared.
3. **Token**: when set, a missing or wrong `Authorization: Bearer` gets 401 with `WWW-Authenticate: Bearer`. Both sides
   are hashed with SHA-256 and the digests compared, so the check is constant-time for content and length. Only the
   header is accepted, never the query string.

The checks apply to `/mcp` only. More rules:

- No content-type check is needed: the SDK maps `POST /mcp` for `application/json` only, so `text/plain` and form
  posts a browser could send across origins are refused before the guard. A regression test proves it. If an SDK
  upgrade accepts them, a 415 check goes after the token check.
- With the endpoint on and no token, one start-up warning names the setting.
- From source the explorer listens on localhost only; the README snippet and the compose overlay publish on
  `127.0.0.1`. Binding to localhost is not authentication; the token is recommended.
- No tool takes a connection string, host or port; connection strings carry `UseDevelopmentEmulator=true`.
- Tool annotations are hints, not controls. The protection is read-only mode and the token.

## Logging

Tool calls are logged with tool name, entity, counts and outcome; never bodies, property values, selector values,
reasons, descriptions or the token. At Trace the SDK logs complete results, so the `ModelContextProtocol.*` categories
are capped at Debug by a decorator in the logger factory (a logging filter could be lowered by configuration). No
exception message contains message content, because the SDK logs exception messages. Tests at Trace assert this.

## Tools

| Tool | Hints |
|---|---|
| `list_entities` | read-only |
| `peek_messages` | read-only |
| `send_message` | changes state, not destructive, not idempotent |
| `resend_dead_letter` | changes state, not destructive, not idempotent |
| `dead_letter_message` | changes state, not destructive, not idempotent |
| `purge` | destructive, idempotent |

- Every tool sets all four hints explicitly (the SDK sends only those set, and the protocol defaults are destructive
  and open world); open world is always false.
- Names snake_case through `Name`; parameters and result fields camelCase as written in C# (the SDK sends parameter
  names unchanged). Every parameter is optional with a default and validated by the tool through `ToolArguments`,
  naming the offending argument, because the SDK reports a bad argument only generically.
- An entity is `queue`, or `topic` with `subscription`; exactly one form.
- In read-only mode the four write tools are removed from the tool collection when the options are built (a list
  filter alone left a hidden tool callable). Clients then see two tools.
- Server identity: `servicebus-emulator-explorer` with the release version from `version.txt`.
- Renaming or removing a tool, a parameter or a result field is a breaking change.

## Results and errors

- Structured content with an output schema, plus the same JSON as text. Every result field is always present; nulls
  are written (`DefaultIgnoreCondition = Never`), because the generated schema marks every member required and a
  validating client (Claude Code) rejects a missing one. Tests check every result against its schema.
- A refusal or failure the agent can act on is a result with `isError` true and a short message naming the cause and
  the fix. One call-tool filter maps `WriteRefusedException`, `ToolArgumentException` and the emulator-unreachable
  case to such results.
- Anything unexpected stays generic for the client and is logged on the server. An unknown tool is protocol error
  -32602.
- A disconnected client cancels the call; purge reports what it removed, re-send finishes the message it started.

## Peek bodies

`peek_messages` returns exactly one of `bodyJson` (valid JSON nested at most 48 levels; deeper made the call fail),
`bodyText` (strict UTF-8; the JSON literal `null` is text "null") or `bodyBase64`, with `bodyBytes` and
`bodyTruncated` (cut at `maxBodyBytes`, default 16384, at most 262144; a truncated JSON body is text).

## Needs approval

Adding a tool or a transport, any tool that receives or removes messages beyond re-send, purge and dead-letter, and a
new major version of the MCP SDK. Never: enable the endpoint by default, accept the token outside the `Authorization`
header, or reach anything but the configured emulator.
