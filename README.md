# servicebus-emulator-explorer

[![codecov](https://codecov.io/gh/wondertalik/servicebus-emulator-explorer/branch/main/graph/badge.svg)](https://codecov.io/gh/wondertalik/servicebus-emulator-explorer)

A web UI for the [Azure Service Bus emulator](https://learn.microsoft.com/azure/service-bus-messaging/overview-emulator). It lists queues, topics and subscriptions with message counts. You can peek at messages and dead letters, receive them under a lock and complete, abandon or dead-letter them, and send, re-send and purge. It runs as a Docker image next to the emulator.

This project is not affiliated with or endorsed by Microsoft.

Project page: <https://wondertalik.github.io/servicebus-emulator-explorer/>

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/queues-and-topics-dark.png">
  <img src="docs/images/queues-and-topics.png" alt="Queues page: the navigation bar with Queues (3) and Topics (1), the name filter and refresh button, and the sample queues orders, orders-expiring and orders-sessions with their total, active, dead-letter and scheduled counts">
</picture>

## Add it to your compose file

Paste this service into the compose file that already runs your emulator, then open <http://localhost:8390>:

```yaml
  servicebus-explorer:
    image: ghcr.io/wondertalik/servicebus-emulator-explorer:2.0.0 # x-release-please-version
    ports:
      # 127.0.0.1 only: the explorer has no login, so keep it on your machine.
      - "127.0.0.1:${EXPLORER_HTTP_PORT:-8390}:${EXPLORER_HTTP_PORT:-8390}"
    environment:
      EXPLORER_HTTP_PORT: ${EXPLORER_HTTP_PORT:-8390}
      # Service name of the emulator in your compose file.
      EMULATOR_HOST: ${SERVICEBUS_EMULATOR_HOST:-servicebus-emulator}
      # Hide send, dead-letter, re-send, purge and Receive mode.
      # EXPLORER_READONLY: "true"
      # MCP endpoint for AI agents, off by default; see "MCP server" below.
      # EXPLORER_MCP_ENABLED: "true"
      # EXPLORER_MCP_TOKEN: ${EXPLORER_MCP_TOKEN}
```

- If your emulator service has another name, change `servicebus-emulator`, or set `SERVICEBUS_EMULATOR_HOST`.
- `EXPLORER_HTTP_PORT` changes the port, on your machine and in the container.
- The emulator's ports inside the compose network are the defaults (5672 and 5300). Set `EMULATOR_AMQP_PORT` or `EMULATOR_HTTP_PORT` only if your emulator listens elsewhere; its host ports do not matter here.
- The image has its own health check: `docker compose ps` shows the explorer as `healthy` once it is up.
- The explorer starts even when the emulator is not up yet. The badge in the header and `/health/ready` show whether it can reach the emulator.
- The image is published for linux/amd64 and linux/arm64. The tag is the release version; `latest` and `X.Y` tags also exist.
- To try what is on `main` before it is released, use the `preview` tag: it is rebuilt on every code change and may break. `preview-<short sha>` pins one such build; only the newest 10 are kept.

## Use it with Aspire

If [Aspire](https://aspire.dev) runs your emulator (`RunAsEmulator()`), add the explorer to the same AppHost: one function wires the image to the emulator's endpoints, and the explorer shows up in the dashboard. [`docs/aspire.md`](docs/aspire.md) has the function and its settings, and [`examples/aspire`](examples/aspire/README.md) is an AppHost you can run.

## Security

There is no login. Anyone who can reach the port can read every message body. Unless `EXPLORER_READONLY=true`, they can also send, receive, dead-letter, re-send and purge messages.

This is a local development tool for the emulator only. Do not expose its port beyond your own machine, and do not point it at anything that holds real data.

- Run from source, the explorer listens on localhost only.
- In a container it listens on every interface inside the container, so the published port decides who can reach it. The snippet above and the repository's `docker-compose.explorer.yaml` publish it on `127.0.0.1` only.

## Configuration

| Setting (`appsettings.json`) | Environment variable | Default | Purpose |
|---|---|---|---|
| `Emulator:Host` | `EMULATOR_HOST` | `localhost` | Emulator hostname |
| `Emulator:AmqpPort` | `EMULATOR_AMQP_PORT` | `5672` | Emulator AMQP port |
| `Emulator:HttpPort` | `EMULATOR_HTTP_PORT` | `5300` | Emulator management and health port |
| `Explorer:HttpPort` | `EXPLORER_HTTP_PORT` | `8390` | Port the explorer listens on |
| `Explorer:ReadOnly` | `EXPLORER_READONLY` | `false` | Hides send, dead-letter, re-send, purge and Receive mode |
| `Explorer:RefreshSeconds` | `EXPLORER_REFRESH_SECONDS` | `5` | Auto-refresh interval for message counts |
| `Explorer:McpEnabled` | `EXPLORER_MCP_ENABLED` | `false` | Maps the MCP endpoint at `/mcp`; when false it answers 404 |
| `Explorer:McpToken` | `EXPLORER_MCP_TOKEN` | (empty) | When set (at least 32 characters), every MCP request needs `Authorization: Bearer <token>` |
| `Explorer:McpAllowedHosts` | `EXPLORER_MCP_ALLOWED_HOSTS` | `localhost;127.0.0.1;[::1]` | Hosts accepted in the `Host` and `Origin` headers of MCP requests, without port |

Settings come from these sources, from lowest to highest precedence:

1. `appsettings.json`
2. user secrets (Development only)
3. environment variables

Both the flat names in the table and the standard form (`Emulator__Host`) work. The flat name wins when both are set.

- `Explorer:HttpPort` is the port Kestrel listens on. It wins over `ASPNETCORE_URLS` and `ASPNETCORE_HTTP_PORTS`.
- Settings are checked at startup:
  - The host must not be empty.
  - Every port must be in 1–65535.
  - The refresh interval must be in 1–3600 seconds.
- An invalid value stops the explorer with a message naming the setting and its variable, for example `Explorer:HttpPort (EXPLORER_HTTP_PORT) must be between 1 and 65535, got 0`.
- The explorer holds one AMQP connection to the emulator for its whole life. The emulator allows 10 connections by default, so the explorer uses one of them.
- The explorer needs direct TCP access to the emulator's AMQP port. AMQP over WebSockets is not supported by the emulator.

## Health

| Endpoint | Meaning |
|---|---|
| `GET /health/live` | The explorer process is up. It never calls the emulator. |
| `GET /health/ready` | The emulator answers on `http://{EMULATOR_HOST}:{EMULATOR_HTTP_PORT}/health` and its admin API lists queues. Returns 503 with the failing check and its error otherwise. |

Both return JSON: the overall status and one entry per check with its status, duration and description.

The image's Docker `HEALTHCHECK` runs `dotnet ServiceBusEmulatorExplorer.dll --healthcheck`, which calls `/health/live` on `EXPLORER_HTTP_PORT` and exits 0 or 1. The container stays healthy while the emulator is down; `/health/ready` reports that.

## What you see

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/queue-message-detail-dark.png">
  <img src="docs/images/queue-message-detail.png" alt="Explorer page for the orders queue, Messages tab: order messages in a grid with a select-all checkbox, one row clicked and ticked for Dead-letter selected, and under the list the message panel on its Message Body tab with the pretty-printed JSON body, the Fit message body switch, Copy and the chevron that hides the panel">
</picture>

- **Navigation bar**: the product name (it leads to the queues), Queues and Topics with their counts, the connection state, and Settings. Every page has its own address, so Back, Forward, reload and a shared link work.
- **Queues and Topics**: every queue or topic of the namespace, with counts that refresh on their own. A filter (kept in the address), Refresh and auto-refresh sit in one row. A count links to the messages it counts: a dead-letter count opens the Dead-letter tab.
- **Queue or subscription explorer**: tabs for active and dead-letter messages, and the entity's settings. A click on a row opens its message in the panel under the list, with the tabs Message Body and Message Properties; the chevron hides the panel. A click on a checkbox adds or removes that row for an action, and the checkbox in the header selects every row of the page. The tab and the open message are part of the address, for example `queues/orders/dead-letter?message=12`.
- **Body and Copy**: Fit message body makes the panel as tall as the body instead of scrolling it inside. Copy copies the whole body (as base64 when it is not text) or, on the properties tab, every property as one JSON document; the browser allows this on `localhost` and over HTTPS.
- **Topic page**: its subscriptions with their counts, and the rules of each subscription.
- **Settings**: theme (system, light or dark), times in the browser's time zone or in UTC (the other form shows on hover). They are kept in the browser. A grid's Page size selector reloads the grid at once.

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/dead-letter-reason-dark.png">
  <img src="docs/images/dead-letter-reason.png" alt="Dead-letter tab of the orders queue: one dead letter clicked and ticked for Re-send selected, and under the list the Message Properties tab with the dead-letter reason payment-declined and its description, the system properties and the application properties side by side">
</picture>

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/dead-letter-dialog-dark.png">
  <img src="docs/images/dead-letter-dialog.png" alt="Dead-letter confirmation for two selected messages of the orders queue: the note that only the messages at the front of the queue can be dead-lettered, the required Reason field set to validation-failed and the optional Description">
</picture>

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/receive-mode-dark.png">
  <img src="docs/images/receive-mode.png" alt="Receive mode on the orders queue: the Mode select set to Receive mode, three received order messages with one completed and two locked until a time, the Complete, Abandon and Dead-letter actions counting the one ticked row, and under the list the message panel with the body of that received message">
</picture>

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/topic-rules-dark.png">
  <img src="docs/images/topic-rules.png" alt="Topic page for the events topic: three subscriptions with their message counts, and their rules expanded: the default rule, a correlation filter on the subject and a SQL filter on a priority property">
</picture>

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/send-panel-dark.png">
  <img src="docs/images/send-panel.png" alt="Send panel open beside the orders queue: content type application/json, an order body loaded from the file order-41060.json with its size, the Fit message body switch and Copy, the folded broker properties, and two custom properties, priority as a String and retries as a Number">
</picture>

## What works on the emulator, and what does not

The emulator is not Azure Service Bus. These differences show up in the explorer:

- **Counts come from peeking.** The emulator's admin API reports 0 for every message count, so the explorer peeks to count. Active and scheduled come from the entity (deferred messages count as active), dead-letter from its dead-letter sub-queue, and total is the sum.
- **Counts stop at 1000.** Counting stops at 1000 messages per sub-queue. A count with a `+`, such as `1000+` or `990+`, means there are at least that many. The explorer counts one entity at a time over its single connection, so a namespace with full queues takes a moment to fill in.
- **Messages live at most 1 hour.** The emulator caps time to live at one hour, so queues empty themselves. An entity that dead-letters on expiration moves expired messages to its dead-letter queue.
- **Expiry is a sweep.** The emulator moves expired messages in a sweep that runs about every 30 to 40 seconds, so an expired message can take that long to appear on the Dead-letter tab.
- **Messages are at most 256 KB.** The send panel checks the size (UTF-8 bytes of the body and properties) before sending, and refuses a time to live over one hour.
- **Nothing survives a restart.** The emulator keeps no messages across a container restart, and creates its entities from its config file at every start. The explorer never creates, changes or deletes entities.
- **Sessions.** Peeking works on session-enabled entities without a session, and sending to a session-enabled queue needs a session ID. Dead-letter, re-send, purge and Receive mode need a session-aware receive, so they are disabled on those entities.
- **Duplicate detection.** The emulator honours it, with the configured window (at most 5 minutes): a second message with the same message ID inside the window is accepted by the send and then silently dropped. For an entity without duplicate detection the emulator reports the window as 00:10:00 whatever its config file says; with duplicate detection on, it reports the configured window. The explorer shows what the emulator reports.
- **Delivery count in the dead-letter queue.** A re-send reads past dead-lettered messages it was not asked to move and releases them again. Azure Service Bus raises their delivery count by one; the emulator does not.
- **No partitioning.** The emulator does not support partitioned entities, so there is no partitioning column.

### Peeking

- Peeking never locks, receives or moves a message, and never raises its delivery count.
- Message bodies are shown as text:
  - JSON is pretty-printed.
  - Other text is shown as it is.
  - A body that is not valid UTF-8 is shown as hex.
- The display stops at 64 KB until you choose "Show all".

### Sending, dead-lettering, re-sending and purging

These actions are hidden, and refused by the explorer itself, when `EXPLORER_READONLY=true`.

- **Send** to a queue, or to a topic from the topic page or a subscription, from a side panel you can widen. Load the body from a file, set the broker properties the portal offers (reply to, to, reply-to session ID among them) and typed custom properties (string, number, boolean or date), and send the same message up to 100 times at an interval. The panel also checks that a JSON body is valid when the content type is JSON.
- **Dead-letter** selected messages from the Messages tab, with a reason and description you type (each at most 4096 characters). It is there to test your dead-letter handling and the re-send without writing a client.
  - Only the messages at the front of the queue can be dead-lettered. Service Bus hands out messages in order and cannot receive one chosen message, so the selected messages must be the first active ones. If others are in front, nothing is changed and the result says how many: select them too, or receive or purge them first.
  - Scheduled and deferred messages have no checkbox, and do not count as being in front.
  - The explorer receives exactly as many messages as you selected. If your running app changes the queue in that moment, a message you did not select can come out of the receive: it goes back at once, the result lists it, and on Azure Service Bus its delivery count is one higher. If that was its last allowed delivery (the entity's max delivery count), the broker dead-letters it.
  - For a subscription only that subscription's copy is dead-lettered. If the entity forwards its dead-lettered messages, the result says where they went.
- **Re-send** selected messages from the Dead-letter tab.
  - Each copy is sent first, and the dead-lettered message is removed only after that, so a failed send keeps it.
  - If the copy went out but the original could not be removed, the result says so. That message is then on the entity and also still in the dead-letter queue.
  - The result lists every selected message as re-sent, re-sent with the original kept, failed, not found, or not processed (when the re-send was stopped).
  - For a subscription the copy goes to the topic, so every subscription of that topic whose rules match receives it.
  - When the queue, or for a subscription its topic, has duplicate detection, each copy gets a new message ID, and the original ID is kept in the application property `OriginalMessageId` (a copy of a copy keeps the first ID). A copy with the original ID would be dropped silently by the broker inside the detection window, and the dead letter would be removed anyway. The confirmation says so, and the result shows "re-sent as" with the new ID. Without duplicate detection the copy keeps its message ID.
  - If the explorer cannot read whether the target has duplicate detection, the re-send does not start.
- **Purge** a queue, subscription or dead-letter queue. Every message that can be received is removed, and the number removed is reported. Scheduled and deferred messages stay.

### Receive mode

The Mode select of a queue or subscription switches between Peek mode (the default) and Receive mode. Receive mode is what a consumer does: it takes the next messages off the open tab, Messages or Dead-letter. It is hidden, and refused by the explorer itself, when `EXPLORER_READONLY=true`.

- **Receive messages** opens a side panel: PeekLock or ReceiveAndDelete, the number of messages (1 to 100) and how long to wait for them (1 to 60 seconds). Service Bus hands out the next messages; you cannot choose which.
- **PeekLock** (default) keeps the messages on the entity, locked for the entity's lock duration. The grid shows each one as Locked with the time its lock ends. Tick messages and:
  - **Complete** removes them.
  - **Abandon** releases them; they are available again at once.
  - **Dead-letter** moves them to the dead-letter queue with a reason and description. Unlike the Peek mode action, they need not be at the front of the queue. It is not offered on the Dead-letter tab.
- **ReceiveAndDelete** removes the messages from the entity as they are received. They then exist only on the page, where you can still read and copy them, until the next receive clears them or you leave the mode. This cannot be undone. If you leave the page while such a receive still waits, a message that arrives in that moment is removed without being shown.
- Things to know while the page holds messages:
  - Your application's consumers do not get a locked message until you settle it, release it or its lock runs out.
  - Every receive raises the delivery count by one, also when the message is abandoned or its lock runs out. A message received as often as the entity's max delivery count without being completed is dead-lettered by the broker.
  - A lock is not renewed. When it runs out the row turns to "Lock expired" and the message is available again; receive it again to act on it.
  - Switching to Peek mode, switching the tab, opening another entity or leaving the page releases every message still locked. After a closed browser tab or a lost connection the release can take a few minutes, or until the lock runs out.
- Not there: Defer, lock renewal, and session-enabled entities.
- The MCP server has no receive tool.

## Read-only mode

Set `EXPLORER_READONLY=true` to look without touching:

- The send, dead-letter, re-send and purge controls and the Mode select are not rendered.
- The explorer's message service refuses those calls as well, so read-only does not depend on the UI.
- Counting and peeking still work, because peeking never changes a message.
- The MCP server offers only its two read tools (see below).

## MCP server

The explorer can also serve an AI coding agent on your machine through the [Model Context Protocol](https://modelcontextprotocol.io): the agent can list queues, read messages and dead letters, and, unless read-only mode is on, send, dead-letter, re-send and purge, instead of writing throwaway scripts against the emulator. The endpoint is part of the running explorer, at `/mcp` (Streamable HTTP), and is off by default.

Turn it on with `EXPLORER_MCP_ENABLED=true`, and set a token:

```bash
openssl rand -hex 32    # use the output as EXPLORER_MCP_TOKEN
```

Register it in Claude Code, with the explorer on <http://localhost:8390>:

```bash
# without a token
claude mcp add --transport http servicebus-explorer http://localhost:8390/mcp

# with a token
claude mcp add --transport http servicebus-explorer http://localhost:8390/mcp --header "Authorization: Bearer <token>"
```

The registration applies only to the folder you run the command in. Add `-s user` to have it in every project. Other agents, scopes and connection problems are covered in [`docs/mcp-server.md`](docs/mcp-server.md#registering-it-in-claude-code). To share the setup in a `.mcp.json` file, or to keep the token in your shell, see [Adding it by hand](docs/mcp-server.md#adding-it-by-hand) and [Keeping the token in your shell](docs/mcp-server.md#keeping-the-token-in-your-shell).

| Tool | Kind | Purpose |
|---|---|---|
| `list_entities` | read-only | Queues, topics and subscriptions, with status and message counts |
| `peek_messages` | read-only | Messages or dead letters with properties, dead-letter reason and body; never changes anything |
| `send_message` | changes data | Sends one message to a queue or topic, with the same checks as the UI |
| `resend_dead_letter` | changes data | Re-sends dead letters selected by message ID, sequence number or a JSON body field, then removes them from the dead-letter queue |
| `dead_letter_message` | changes data | Moves messages at the front of a queue or subscription to its dead-letter queue, with a reason and description, selected like `resend_dead_letter` |
| `purge` | destructive | Removes every receivable message of one sub-queue |

Security:

- There is no login. Binding the port to `127.0.0.1` keeps other machines out, but any program on your machine can reach it: that is not authentication. Set the token whenever the endpoint is on; without one the explorer logs a warning at start-up. It is accepted only in the `Authorization` header, and never logged.
- Requests whose `Host` or `Origin` is not in `EXPLORER_MCP_ALLOWED_HOSTS` (default `localhost;127.0.0.1;[::1]`) get 403; this blocks web pages that try to reach the endpoint through DNS rebinding. Add your compose service name when another container calls the endpoint.
- With `EXPLORER_READONLY=true` the four changing tools do not exist for the agent, and the explorer refuses writes anyway.
- Message bodies, property values, dead-letter reasons and descriptions, and the values an agent selects by are never written to the explorer's log.
- The server works only on the configured emulator; no tool takes a host, port or connection string.

The tool reference, the message ID rule of `resend_dead_letter`, the front-of-queue rule of `dead_letter_message`, examples and limits are in [`docs/mcp-server.md`](docs/mcp-server.md).

## Local development

You need the .NET SDK from `global.json` and Docker. The repository has its own compose stack:

- `docker-compose.yaml`: SQL Server and the Service Bus emulator (the emulator needs SQL Server), with the sample entities from `azure-service-bus-emulator-config.json` (`orders`, `orders-expiring`, `orders-sessions` and the `events` topic).
- `docker-compose.explorer.yaml`: adds the explorer, built from the local `Dockerfile`.

Starting the stack accepts the licence terms of the Service Bus emulator and of SQL Server, because the compose file sets `ACCEPT_EULA=Y` for both.

### The `.env` file

Create a file named `.env` in the repository root before starting the stack. It is gitignored and must never be committed.

Required. Compose refuses to start when it is missing:

```dotenv
# Password of the SQL Server "sa" account. SQL Server and the emulator both read it.
# At least 8 characters, with three of: upper case, lower case, digit, symbol.
# Avoid $ in the value, or write it as $$, because compose treats $ as a variable.
MSSQL_SA_PASSWORD=<choose-a-strong-password>
```

Optional. Add a line only to change the default:

```dotenv
# Host ports. Change them when another emulator already uses 5672 and 5300.
SERVICEBUS_AMQP_PORT=5672
SERVICEBUS_HTTP_PORT=5300
# The explorer, on your machine and in the container
EXPLORER_HTTP_PORT=8390

# Explorer settings (docker-compose.explorer.yaml only)
EXPLORER_READONLY=false

# MCP endpoint (docker-compose.explorer.yaml only); see "MCP server"
EXPLORER_MCP_ENABLED=false
# generate with: openssl rand -hex 32
EXPLORER_MCP_TOKEN=

# Image tags
EMULATOR_IMAGE_TAG=2.0.1
MSSQL_IMAGE_TAG=2022-latest
# busybox sidecar that probes the emulator's /health (the emulator image has no shell or HTTP client)
BUSYBOX_IMAGE_TAG=1.37.0
```

### Run

```bash
# Emulator and SQL Server only, then the explorer from source (http://localhost:8390)
docker compose up -d
dotnet run --project src/ServiceBusEmulatorExplorer

# The same on another port, with a setting from the environment
EXPLORER_HTTP_PORT=5402 dotnet run --project src/ServiceBusEmulatorExplorer

# Everything, with the explorer built from the local Dockerfile (http://localhost:8390)
docker compose -f docker-compose.yaml -f docker-compose.explorer.yaml up -d --build
docker compose -f docker-compose.yaml -f docker-compose.explorer.yaml ps   # servicebus-emulator-explorer shows "healthy"

# Stop and remove
docker compose -f docker-compose.yaml -f docker-compose.explorer.yaml down
```

Both ways use port 8390. To run the explorer from source while the compose explorer is up, give one of them another `EXPLORER_HTTP_PORT`.

### Build the image

The image runs as a non-root user on the chiseled .NET 11 ASP.NET runtime and listens on `EXPLORER_HTTP_PORT` (default 8390). Build it from the repository root:

```bash
docker build -f src/ServiceBusEmulatorExplorer/Dockerfile -t servicebus-emulator-explorer:local .
```

## Contributing

Issues and pull requests are welcome. Before opening a pull request, run what CI runs:

```bash
dotnet tool restore
dotnet restore ServiceBusEmulatorExplorer.slnx --locked-mode
scripts/format-csharp.sh && git diff --exit-code -- '*.cs' '*.razor'
dotnet build ServiceBusEmulatorExplorer.slnx --configuration Release --no-restore
scripts/inspect-code.sh
node --test tests/explorer-js/keys.test.mjs
dotnet test tests/ServiceBusEmulatorExplorer.UnitTests --configuration Release --no-build
dotnet test tests/ServiceBusEmulatorExplorer.IntegrationTests --configuration Release --no-build
```

- A change that touches only Markdown files and files under `docs/` and `site/` skips the `build-test` and `container` jobs; a skipped job counts as passed.
- `scripts/inspect-code.sh` runs ReSharper's inspections over `.cs` and `.razor` and fails on any warning, including Razor markup that compiles but that Rider or ReSharper cannot parse.
- The integration tests start their own emulator with Testcontainers, so they need Docker but not the compose stack.
- CI also measures coverage of the app and Codecov reports it on the pull request: the changed lines need 80 % coverage. To see it locally, add the coverage options to a test run; the report is written to `TestResults/unit/coverage.cobertura.xml`:

  ```bash
  dotnet test tests/ServiceBusEmulatorExplorer.UnitTests --configuration Release --no-build \
    --results-directory TestResults/unit --coverage --coverage-output-format cobertura \
    --coverage-output coverage.cobertura.xml --coverage-settings "$PWD/tests/CodeCoverage.config"
  ```

- Commit messages follow [Conventional Commits](https://www.conventionalcommits.org/) (`feat:`, `fix:`, `docs:`, `deps:`, `ci:` and so on); release-please builds the changelog and the version from them.
- After changing a package version in `Directory.Packages.props`, run `dotnet restore --force-evaluate` and commit the updated `packages.lock.json` files.
- Committed config files are templates and must not hold credentials; a check enforces it (see [`docs/config-secret-guard.md`](docs/config-secret-guard.md)). AI coding agents get the rules in [`docs/agent-secret-access.md`](docs/agent-secret-access.md).

### Trying out a workflow change

To try a GitHub Actions step without merging it, edit `.github/workflows/playground.yml` on a branch named `playground/...` and push it; GitHub runs the file as it is on that branch:

```bash
git switch -c playground/my-test
git push -u origin playground/my-test
```

Once the file is on `main`, `gh workflow run playground.yml --ref <branch>` runs any branch's version. It has read-only permissions and no secrets; branch protection and environments such as `github-pages` still apply, so deploy steps to protected environments do not run from a playground branch.

## License

[MIT](LICENSE)

Design notes: how each feature behaves and why is in [`docs/features/`](docs/features/README.md). The specification, plan and task list this project was built from are archived in [`tasks/archive/`](tasks/archive/main/spec.md).
