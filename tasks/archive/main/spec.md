# Spec: servicebus-emulator-explorer

> **Closed 2026-12-13.** Every phase of this board was released: phases 1–7 in 1.0.0, phases 8 and 9 in 1.1.0, phases 10 and 11 in 1.2.0. The checkboxes still open at that date were ticked when the board was archived; the manual reviews and browser checks among them were not re-checked one by one. Current behaviour is described in [`docs/features/`](../../../docs/features/README.md).

## Assumptions

1. Local development only. The explorer talks to the Azure Service Bus emulator, never to a real Azure namespace.
2. No authentication. The UI is reached on localhost or inside a docker-compose network.
3. One emulator namespace per explorer instance (the emulator exposes exactly one, `sbemulatorns`).
4. Evergreen desktop browsers only. Phone layouts are usable but not optimised.
5. Formatting uses the ReSharper CLI (free JetBrains tool) with the maintainer's existing `.editorconfig` rules and `format-csharp.sh` script. The tool is pinned as a local dotnet tool, so `dotnet tool restore` is the only setup step.
6. Entities are defined in the emulator's `Config.json`. The explorer never creates, updates or deletes queues, topics, subscriptions or rules.

## Objective

An open-source (MIT) web UI for the [Azure Service Bus emulator](https://github.com/Azure/azure-service-bus-emulator-installer), which ships without any UI. It gives developers the parts of the Azure portal's Service Bus Explorer they need while debugging locally: entity lists with message counts, message peeking, dead-letter inspection, sending and re-sending.

It is distributed as a Docker image, `ghcr.io/wondertalik/servicebus-emulator-explorer`, and added to a docker-compose file next to the emulator, the same way the emulator itself is consumed.

**Users:** developers running the emulator in docker-compose who need to see what is in their queues and dead-letter queues without writing code.

### User stories

- As a developer, I open the explorer and see every queue and topic with active, dead-letter, scheduled and total counts, so I can spot where messages pile up.
- As a developer, I open a topic and see its subscriptions, their counts and their rules.
- As a developer, I peek messages on a queue or subscription, and on its dead-letter queue, and page through them without consuming them.
- As a developer, I select a message and read its body (JSON pretty-printed), system properties, application properties and dead-letter reason and description.
- As a developer, I send a test message to a queue or topic.
- As a developer, I re-send selected dead-lettered messages back to their entity after fixing a bug.
- As a developer, I purge a queue or its dead-letter queue to get back to a clean state.
- As a developer, I dead-letter the messages at the front of a queue or subscription with a reason I choose, so I can test my dead-letter handling and the re-send without writing a client (phase 10).
- As a developer, I switch to Receive mode, receive the next messages of a queue or subscription under a lock or by removing them, and complete, abandon or dead-letter the locked ones (phase 11).
- As a developer, I add the image to my compose file, set a few environment variables and it works; compose shows the container healthy.
- As a team sharing an emulator, we set `EXPLORER_READONLY=true` so nobody sends, moves or deletes messages by accident.

### Out of scope (release 1.0.0)
- An MCP server for AI agents: release 1.1.0, see "Phase 8: MCP server (release 1.1.0)".

- Metrics and charts (the emulator produces no Azure Monitor metrics).
- Creating, editing or deleting entities.
- Real Azure namespaces, Entra ID or any authentication.
- Sessions-aware receive, scheduled-message cancellation, deferred-message retrieval.
- Export of messages to files.

## Tech Stack

| Area | Choice |
|---|---|
| Runtime | .NET 11, SDK pinned in `global.json` to exactly `11.0.101` (`rollForward: disable`): a newer SDK patch changes the implicit package versions and breaks the locked restore, so the SDK, the lock files and the Dockerfile's SDK image move together |
| UI | Blazor Web App, interactive server render mode |
| Components | `Microsoft.FluentUI.AspNetCore.Components` 5.1.0 + `.Icons` 5.1.0 |
| Service Bus | `Azure.Messaging.ServiceBus` 7.21.0: `ServiceBusAdministrationClient` on the emulator HTTP port, `ServiceBusClient` on AMQP |
| Health | ASP.NET Core health checks (`Microsoft.Extensions.Diagnostics.HealthChecks`) |
| Tests | xUnit v3 4.0.3 (latest stable) on Microsoft.Testing.Platform; no `xunit.runner.visualstudio` or `Microsoft.NET.Test.Sdk`, Shouldly 4.3.0, NSubstitute 6.2.0, Bogus 35.6.5, bUnit 2.15.2, `Microsoft.AspNetCore.Mvc.Testing` 11.0.0, `Testcontainers.ServiceBus` 4.17.0 |
| Formatting | `JetBrains.ReSharper.GlobalTools` 2026.3.1 as a local tool in `.config/dotnet-tools.json`; the maintainer's existing `.editorconfig` rules; `scripts/format-csharp.sh` with generic examples. Verified in task 2: it formats `net11.0` projects, both `.cs` and `.razor` (markup and `@code`); it does not touch `.csproj`. The CI check covers `.cs` and `.razor`. |
| Packages | Central Package Management (`Directory.Packages.props`), `packages.lock.json` per project, locked restore in CI |
| Container | Multi-stage `Dockerfile`, runtime on `mcr.microsoft.com/dotnet/aspnet:11.0.1-resolute-chiseled`, build on `mcr.microsoft.com/dotnet/sdk:11.0.101-resolute` (picked in task 12), non-root, linux/amd64 + linux/arm64 |
| CI/CD | GitHub Actions; release-please creates the release (the manifest started at `0.0.0`; the first release came out as 1.0.0, see "Versioning"), and a job in the same workflow, gated on `release_created`, builds and pushes the image to GHCR, so the release and its image come from one run. Release-please writes with a GitHub App token, so its release PR runs the checks without approval (see "Maintainer Setup"). Dependabot for nuget, docker and github-actions |

## Configuration

Nothing is hardcoded. Every setting has a key in `appsettings.json`, and can be overridden per environment.

| Setting (`appsettings.json`) | Environment variable | Default | Purpose |
|---|---|---|---|
| `Emulator:Host` | `EMULATOR_HOST` | `localhost` | Emulator hostname (`azure-service-bus-emulator` inside the repository's compose stack) |
| `Emulator:AmqpPort` | `EMULATOR_AMQP_PORT` | `5672` | Data plane: peek, send, receive |
| `Emulator:HttpPort` | `EMULATOR_HTTP_PORT` | `5300` | Admin API and the emulator's `/health`. Same variable name the emulator uses for this port. |
| `Explorer:HttpPort` | `EXPLORER_HTTP_PORT` | `8390` | Port the explorer listens on. Was `8080` before 1.1.0; changed because 8080 is taken on many development machines. |
| `Explorer:ReadOnly` | `EXPLORER_READONLY` | `false` | Hides send, re-send, dead-letter, purge and Receive mode |
| `Explorer:RefreshSeconds` | `EXPLORER_REFRESH_SECONDS` | `5` | Auto-refresh interval for counts (when auto-refresh is switched on in the UI) |

Sources, lowest to highest precedence:

1. **`appsettings.json`**: the documentation of the configuration. It lists every key with its default and nothing else. It is the only appsettings file; no `appsettings.Development.json` or other per-environment file exists (the agent deny rules block reading them). It is plain JSON without comments, because the config secret guard parses it with `jq`; the meaning of each key is documented in the README table.
2. **dotnet user-secrets** (Development only): how a developer overrides values on their machine, for example a different emulator host or port. The project has a `UserSecretsId`; nothing local is committed. Setting them is a manual step for the developer; agents never run `dotnet user-secrets`.
3. **Environment variables**: how the Docker image is configured. The flat names in the table are mapped onto the settings; the standard `Emulator__Host` form also works.

Rules:

- Connection strings are built from these values with the emulator's public static key (`SharedAccessKeyName=RootManageSharedAccessKey;SharedAccessKey=SAS_KEY_VALUE;UseDevelopmentEmulator=true`).
- `Explorer:HttpPort` is applied to Kestrel and wins over `ASPNETCORE_HTTP_PORTS` / `ASPNETCORE_URLS`.
- Outside a container Kestrel listens on localhost only; in a container (`DOTNET_RUNNING_IN_CONTAINER=true`, set by the official .NET images) it listens on every interface, so the published port works.
- Options are validated at startup (`ValidateOnStart`): host not empty, every port in 1–65535, refresh interval in 1–3600 seconds. An invalid value stops the app with a message naming the setting and its environment variable.
- A unit test asserts that `appsettings.json` contains exactly the keys of the options records, so the file cannot drift from the code.

## Emulator Limits

From the [emulator documentation](https://learn.microsoft.com/en-us/azure/service-bus-messaging/overview-emulator) (page dated 2026-09-18). The explorer is built around them and the README repeats the ones a user will notice.

| Emulator limit | Effect on the explorer |
|---|---|
| 10 concurrent connections to the namespace (configurable in the emulator config), shared by everything that connects | The explorer holds exactly one AMQP connection for the whole process. README says it uses one of the ten. |
| AMQP over TCP only; no AMQP Web Sockets, no JMS | `ServiceBusClient` is created with `TransportType = AmqpTcp` set explicitly, not left to the SDK default, and a unit test asserts it. No transport setting is offered. The explorer must reach the emulator's AMQP port directly over TCP; an HTTP-only proxy between them will not work. This is also why the UI is server-side: a browser cannot open that connection itself. The WebSocket between the browser and the explorer (Blazor Server) is unrelated to this limit. |
| Message size 256 KB, not configurable; no large-message support | Send refuses a larger message before calling the broker and says why. |
| Message time to live at most 1 hour | Messages disappear, or move to the dead-letter queue when the entity dead-letters on expiration, within an hour. README says so, so an emptied queue is not read as a bug. |
| Data and entities do not persist after a container restart | README says counts and messages reset when the emulator restarts. |
| 1 namespace; 50 queues and topics; 50 subscriptions per topic | Lists are small: loaded in full, filtered and sorted in memory, no server paging. |
| Queue or topic size 100 MB | Max size column shows the value the admin API reports. |
| Partitioned entities are not supported | No partitioning column. |
| Entities can be created with the administration client, but the config file overrides them at every start | The explorer does not manage entities (assumption 6). |
| Intended for sequential testing; no SLA | Integration tests share one connection and fall back to sequential collections if they interfere. |
| Duplicate detection works and drops silently (verified by experiment on 2.0.1): a second message with the same message ID inside the window is accepted by the send call and never appears. This holds on queues and topics, after the first message was completed or dead-lettered, inside one batch, and against a scheduled message. The window is the configured one; the emulator refuses to start with a window above 5 minutes | Re-send never trusts a successful send on such an entity: see the message ID rule in F4 and in phase 8. |
| No UI portal, no visual metrics; not compatible with the community Service Bus Explorer | The reason this project exists; charts stay out of scope. |

## Health Checks

| Endpoint | Meaning | Checks |
|---|---|---|
| `GET /health/live` | Process is up | Nothing external |
| `GET /health/ready` | Explorer can reach the emulator | Emulator `http://{EMULATOR_HOST}:{EMULATOR_HTTP_PORT}/health`, then first page of queues via the admin client |

- Both return JSON: overall status plus one entry per check with status, duration and error description.
- Docker `HEALTHCHECK` uses liveness via a self-probe, because the chiseled image has no curl or wget:
  `HEALTHCHECK --interval=10s --timeout=3s --start-period=10s --retries=3 CMD ["dotnet", "ServiceBusEmulatorExplorer.dll", "--healthcheck"]`
- `--healthcheck` reads the same `EXPLORER_HTTP_PORT` the app listens on, calls `http://localhost:{port}/health/live`, exits 0 on 200, otherwise 1. It does not start the web host.
- The UI header shows a connection badge driven by readiness (Connected / Degraded / Unreachable with the reason on hover).

## Features and Acceptance Criteria

### Layout
- Phase 9 replaced the header with a navigation bar (logo and name linking to `/`, Queues and Topics with counts, connection badge, Settings) and removed the breadcrumbs; see "Phase 9" below.
- A header with the product name, which links to `/`, and the connection badge. No sidebar; the content uses the full width.
- In every grid the name column takes the remaining width and wraps a long name; numeric columns have fixed widths. The full name is also in the cell's title.

### F1 Queues and topics page (`/`)
- Phase 9 split this page into Queues (`/`, `/queues`) and Topics (`/topics`) with one toolbar row and counts that link to the messages; see "Phase 9" below.
- Heading and page title "Queues and topics"; the emulator's namespace name (admin API) as small secondary text below it, left out when it cannot be read. Breadcrumbs on the other pages link back as "Queues and topics" (phase 9 removed the breadcrumbs: the bar leads back, and a subscription has one link to its topic).
- Tabs: Queues, Topics. Tab counts shown.
- Queues grid: name, status, total, active, dead-letter, scheduled, max size (MB), requires session.
- Topics grid: name, status, subscription count, max size (MB). No scheduled column: the emulator reports 0 and a topic cannot be peeked.
- Subscription count is computed by listing subscriptions; the emulator's `SubscriptionCount` field returns 0 and is not used.
- **Message counts are computed by peeking**, because emulator 2.0.1's admin API returns 0 for queue counts and for a subscription's active and dead-letter counts (verified in task 5):
  - Active and scheduled: peek through the entity and count messages by their state; deferred messages are included in active. Dead-letter: peek through the dead-letter sub-queue. Total is the sum.
  - Peeking is read-only, works on session-enabled entities, and runs over the explorer's single AMQP connection, one entity at a time.
  - Counting stops at 1000 messages per sub-queue; beyond that the UI shows `1000+`. When the main sub-queue is capped, active, scheduled and total are lower bounds and show a `+` (for example `990+`, `10+`, total `1005+`).
  - Admin runtime counts are not shown anywhere. The same computed counts are used on the topic page, the explorer tabs and the purge confirmation.
- Name filter (case-insensitive contains), sortable columns, Refresh button, auto-refresh toggle (off by default, interval from `EXPLORER_REFRESH_SECONDS`).
- Clicking a queue opens the Explorer; clicking a topic opens the Topic page.

### F2 Topic page (`/topics/{topic}`)
- Subscriptions grid: name, status, total, active, dead-letter, max delivery count, requires session.
- Expanding a subscription shows its rules: name, filter type and expression, action.
- Clicking a subscription opens the Explorer.

### F3 Explorer (`/queues/{queue}`, `/topics/{topic}/subscriptions/{subscription}`)
- Phase 9 gave the Dead-letter tab its own address (`.../dead-letter`), put the open message in the query (`?message=`), and added the time setting, a Page size selector that reloads at once and a Copy button for the body; see "Phase 9" below.
- Tabs: Messages (count), Dead-letter (count).
- Peek from start, Peek next, Peek from sequence number. Page size selectable (10, 25, 50, 100; default 25); since phase 9 a change peeks from the start at once (N5).
- Grid: sequence number, message ID, enqueued time (local and UTC on hover), delivery count, state, body size, subject.
- Detail panel for the selected message: body (pretty-printed when valid JSON, raw text otherwise, hex preview when not valid UTF-8; display truncated at 64 KB with a "show all" toggle), system properties, application properties, dead-letter reason, description and source.
- A message without its own time to live shows that the entity's default applies, with that default and the expiry it gives (read from the admin API); never "Never" for a message the entity will expire.
- Peek never changes message state or delivery count.

### F4 Actions (hidden when `EXPLORER_READONLY=true`)
- **Write guard**: every write method in `IMessageService` passes one guard first. It refuses with a typed `WriteRefusedException` (reason `ReadOnly`, `SessionEntity`, `SessionIdRequired`, `TooLarge`, `InvalidTimeToLive` or `InvalidJson`) before the broker is called. The UI hides the controls in read-only mode and disables them on session entities, but the service refusal is what tests prove.
- **Send**: target queue or topic (from a subscription's explorer: its topic); body, content type (default `application/json`), subject, message ID (optional), correlation ID, session ID (required on a session-enabled queue, and marked there with a red star; the body is marked the same way while the content type is JSON, because an empty body is not valid JSON; no other field of the form is required), application properties as key/value rows, optional time to live and optional scheduled enqueue time (UTC).
  - Refused before sending: more than 256 KB, counted as UTF-8 bytes of the body and the properties; a time to live of 0 or more than 1 hour (the emulator's maximum); a body that is not valid JSON when the content type is JSON (`application/json` or `+json`). A refusal by the broker is shown with its text.
  - A message sent to a topic reaches every subscription whose rules match; the dialog says so.
  - Since 1.1.0 (shared with `send_message`): a message sent without a message ID gets a new GUID from the explorer, so the sender learns the ID; the invalid-JSON refusal gives the line and byte of the error, not the parser's text, which can quote the body; and the log line of a send no longer contains the message ID, which an agent can later use as a selector.
- **Re-send from dead-letter**: for selected dead-lettered messages, send a copy (body and properties, without the dead-letter reason and description) to the entity, then complete the dead-lettered message. For a subscription the copy goes to its topic, so every matching subscription receives it; the confirmation says so.
  - Service Bus cannot receive a non-deferred message by sequence number. The explorer lock-receives from the dead-letter queue in batches, sends and completes the selected messages, and abandons the others when the pass ends.
  - A message is completed only after its copy was sent; after a failed send it stays in the dead-letter queue. Nothing is lost. A selected message that stays dead-lettered (failed, dropped as a duplicate, not verifiable) keeps its lock and is abandoned when the pass ends, like the unselected ones: abandoned at once it would be received again in the next batch and end the pass as a message that came round, with every later selected message unhandled.
  - If the copy was sent but completing the original fails (lock lost, connection drop), that message is reported as re-sent with the original kept: it is now on the entity and still in the dead-letter queue. The pass goes on with the next message.
  - Once a message's copy is being sent, its send and completion finish on their own timeout, not the caller's cancellation, so leaving the page cannot leave a duplicate. Cancellation is honoured between messages: the result keeps what already happened and reports the remaining selected messages as not processed (they stay dead-lettered).
  - The pass stops when every selected message was handled, the dead-letter queue was read to the end, or a message comes round again.
  - A selected message the pass did not receive is reported as not found only when a peek at its sequence number no longer finds it (such a peek is exact and has no count limit). If it is still there (locked by another receiver, or the pass ended on a message that came round or on the stall limit), it is reported as not processed, with a text saying that nothing was sent for it and it can be re-sent again; if the peek fails, not processed with a text saying the check failed. The check after an empty receive (is a selected message still there?) uses the same exact peek, not the first 1000 messages.
  - An error from the emulator in the middle of a pass (a receive or a peek fails after messages were handled) stops the pass and keeps the outcomes: the result carries the error text and the remaining selected messages are not processed. The same holds for a purge: the number removed so far is returned with the error text. An error before anything was handled or removed is thrown as before, so an unknown entity or an unreachable emulator is still reported as such. The error text is the exception's message, which never contains message content.
  - An unexpected exception while one message is handled (not a failed send, verification or completion, which have their own outcomes) also stops the pass without losing outcomes: that message is reported as failed with a text saying it is not known how far its handling got and to check the queue and the dead-letter queue, it is released with the others when the pass ends, and the rest are not processed. Its outcome and the result's error text name only the exception's type. The result is built so that a selected message without a recorded outcome cannot make it fail.
  - With a kept ID that is verified (below), dead letters are received one at a time, because each can take 10 seconds or more and a batch of locks would expire before its turn: the copy of a message whose lock expired would be sent and verified, and then could not be removed.
  - Message ID (fixed after 1.0.0, ships in 1.1.0): the automatic mode of the message ID rule in phase 8 (`resend_dead_letter`). When the target (the queue, or a subscription's topic) has duplicate detection, the copy gets a new message ID and the original ID goes into `OriginalMessageId` (an existing value is kept, so it names the first ID); otherwise the copy keeps the ID. The setting is read once per re-send through `IEntityService`; if it cannot be read, the re-send is refused before anything is received. The confirmation says when copies get new IDs, and each outcome reports the new ID ("re-sent as").
  - The confirmation reads the target's duplicate detection before it opens. While that read runs the action buttons are disabled and a second click is ignored; the previous action's result stays visible until the re-send is confirmed, so cancelling the dialog loses nothing.
  - Side effect: abandoned messages get their delivery count raised by one on Azure Service Bus. Emulator 2.0.1 does not count abandons in the dead-letter sub-queue (verified in task 22). The confirmation says both.
  - The result lists each selected message as re-sent, re-sent with the original kept (with the reason), failed with the reason, not found, or not processed (with the reason, unless the re-send was cancelled).
- **Purge**: queue or dead-letter queue. Confirmation naming the entity, the sub-queue and the current peek-based count (with its `+` when capped). Receives and completes in batches of 100, with a 2-second receive wait, until a receive comes back empty; shows the number removed and recounts. Scheduled and deferred messages cannot be received this way and stay. A cancellation (leaving the page) stops it, closes the receiver and reports what was removed so far; messages received but not completed come back when their lock is released.
- **Dead-letter** (phase 10): the selected messages at the front of a queue or subscription are moved to its dead-letter queue with a reason and description; see "Phase 10" below.
- **Session-enabled entities**: re-send, purge and dead-letter need a receive, which requires a session there. They are disabled with a tooltip explaining why, and the service refuses them. Peek works; send works with a session ID.
- All senders and receivers are created per operation over the single `ServiceBusClient` and disposed afterwards. Phase 11 adds one exception: a receive in Receive mode keeps its receiver until its messages are settled or released.

### F7 Entity properties (task 22a)
- A read-only Properties section on the queue explorer page, the subscription explorer page and the topic page, showing what the admin API reports for that entity:
  - Queue and subscription: status, lock duration, max delivery count, default message time to live, dead-lettering on message expiration, requires session, forward to, forward dead-lettered messages to.
  - Queue and topic: max size (MB), requires duplicate detection, duplicate detection history window.
- Values come from the SDK admin client only, never from the emulator's JSON config file. The section says that it shows what the emulator reports, which can differ from the config file. Known case, measured on 2.0.1: for an entity with duplicate detection off, the emulator reports a window of 00:10:00 whatever the file says; with detection on it reports the configured window. The note text in the UI says this since 1.1.0 (1.0.0 said the window is always reported as 00:10:00).
- Durations are shown the same way as in the message detail panel (`00:01:00`); empty forward targets show as a dash.
- No editing: the explorer never changes entities.

### F5 Container
- Image runs as non-root and exposes `Explorer:HttpPort` (default 8390).
- `docker inspect` reports `healthy` within 30 s of start next to a running emulator.

### F6 Local stack (docker-compose)
The repository carries its own stack so the project can be checked without any other project running.

- **`docker-compose.yaml`**: SQL Server and the Service Bus emulator only. Used with `dotnet run` or the IDE.
  - The emulator cannot run without SQL Server, so the file always contains both. The services are `mssql`, `azure-service-bus-emulator` and `healthcheck-sidecar-service-bus-emulator`, and the overlay adds `servicebus-emulator-explorer`. The emulator gets `SQL_SERVER` (the SQL Server service name, `mssql`) and the same `MSSQL_SA_PASSWORD`.
  - Start order: SQL Server has a healthcheck, and the emulator starts only when it is healthy (`depends_on: condition: service_healthy`). The emulator image 2.0.1 has no shell, curl or wget, so its health is probed by the `healthcheck-sidecar-service-bus-emulator` busybox sidecar (`wget -q --spider http://azure-service-bus-emulator:5300/health`, image tag `BUSYBOX_IMAGE_TAG`, default `1.37.0`); the emulator itself has no healthcheck. The explorer in the overlay waits for `healthcheck-sidecar-service-bus-emulator: condition: service_healthy`.
- **`docker-compose.explorer.yaml`**: overlay that adds the explorer, built from the local `Dockerfile`. Used to check the image, its `HEALTHCHECK` and the environment variables. It publishes the explorer's port on `127.0.0.1` only, as `127.0.0.1:${EXPLORER_HTTP_PORT:-8390}:${EXPLORER_HTTP_PORT:-8390}`, so source and compose share the URL <http://localhost:8390> and one variable moves it. It sets only `EMULATOR_HOST`, `EXPLORER_HTTP_PORT`, `EXPLORER_READONLY`, `EXPLORER_MCP_ENABLED` and `EXPLORER_MCP_TOKEN`; every other setting keeps its default.
- Own compose project name (`servicebus-emulator-explorer`) and no fixed `container_name`, so it never collides with another stack's containers.
- Every host port is a variable with a default: `SERVICEBUS_AMQP_PORT` (5672), `SERVICEBUS_HTTP_PORT` (5300), `EXPLORER_HTTP_PORT` (8390, the same port inside the container). Another emulator already bound to 5672/5300 on the machine is handled by changing these, not by editing the file. Inside the compose network the emulator always listens on 5672 and 5300, the explorer's defaults.
- Image tags are variables with pinned defaults: `EMULATOR_IMAGE_TAG` (`2.0.1`), `MSSQL_IMAGE_TAG` (`2022-latest`).
- `MSSQL_SA_PASSWORD` has no default: compose refuses to start with a message naming the missing variable. `ACCEPT_EULA` is set to `"Y"` in the compose file for SQL Server and the emulator, so starting the stack accepts both licences; the README says so. The maintainer creates a gitignored `.env` by hand; the README section "The `.env` file" lists every required and optional variable with its meaning and default, and is updated whenever a compose variable is added. Agents never read or write `.env`.
- **`azure-service-bus-emulator-config.json`** defines entities that exercise every feature:

| Entity | Purpose |
|---|---|
| `orders` queue | Plain queue: peek, send, purge |
| `orders-expiring` queue | TTL of 10 s with dead-lettering on expiration: sent messages land in the dead-letter queue on their own, for the Dead-letter tab and re-send |
| `orders-sessions` queue | Requires sessions: re-send and purge shown disabled |
| `events` topic | Subscriptions `all` (default rule), `high-priority` (SQL filter), `by-subject` (correlation filter): topic page, rules, send to topic |

## Commands

All commands run from the repository root.

```bash
# Restore tools (ReSharper CLI) and packages (locked, as CI does)
dotnet tool restore
dotnet restore --locked-mode

# Regenerate lock files after a package change
dotnet restore --force-evaluate

# Build
dotnet build ServiceBusEmulatorExplorer.slnx -c Release

# Start the emulator and SQL Server, then run the explorer from source
docker compose up -d
dotnet run --project src/ServiceBusEmulatorExplorer

# Unit tests
dotnet test tests/ServiceBusEmulatorExplorer.UnitTests

# Integration tests (Docker required; Testcontainers starts the emulator)
dotnet test tests/ServiceBusEmulatorExplorer.IntegrationTests

# All tests
dotnet test ServiceBusEmulatorExplorer.slnx

# Format all projects, or only the ones you changed
scripts/format-csharp.sh
scripts/format-csharp.sh -p "ServiceBusEmulatorExplorer,ServiceBusEmulatorExplorer.UnitTests"

# Verify formatting (CI): format, then fail on any diff
# (the script formats .cs and .razor; it does not touch .csproj)
scripts/format-csharp.sh && git diff --exit-code -- '*.cs' '*.razor'

# Code inspection (CI): ReSharper inspectcode over .cs and .razor, WARNING and above; exit 1 on any finding
# (needs a restore, not a build; about 12-18 s on the maintainer's machine)
scripts/inspect-code.sh

# Docker image (build context = repo root)
docker buildx build --platform linux/amd64,linux/arm64 \
  -t ghcr.io/wondertalik/servicebus-emulator-explorer:local \
  -f src/ServiceBusEmulatorExplorer/Dockerfile .

# Full stack with the explorer built from the local Dockerfile
docker compose -f docker-compose.yaml -f docker-compose.explorer.yaml up -d --build
docker compose -f docker-compose.yaml -f docker-compose.explorer.yaml ps   # explorer shows "healthy"

# Stop and remove
docker compose -f docker-compose.yaml -f docker-compose.explorer.yaml down

# Agent hook and config guard self-tests
scripts/agent-hooks/test-deny-secrets.sh
scripts/agent-hooks/test-verify-agent-config.sh
scripts/config-guard/test-check-config-secrets.sh
```

## Project Structure

```
servicebus-emulator-explorer/
├── ServiceBusEmulatorExplorer.slnx        # Root solution; src/ is a directory on disk only (its project sits at the solution root, no solution folder); the test projects are in a solution folder named `Tests` (directory on disk stays `tests/`)
├── global.json                            # SDK 11.0.101, exact
├── Directory.Build.props                  # net11.0, nullable, warnings as errors, lock files, git hooks registration
├── Directory.Packages.props               # Central package versions, grouped by area
├── .editorconfig                          # Formatting rules
├── .config/dotnet-tools.json              # ReSharper CLI pinned as a local tool
├── .gitattributes  .gitignore  .dockerignore
├── docker-compose.yaml                    # SQL Server + Service Bus emulator
├── docker-compose.explorer.yaml           # Overlay: explorer built from the local Dockerfile
├── azure-service-bus-emulator-config.json # Entities that exercise every feature
├── src/
│   └── ServiceBusEmulatorExplorer/
│       ├── Dockerfile
│       ├── Program.cs                     # Host setup, --healthcheck branch
│       ├── appsettings.json               # Every setting with its default; the only appsettings file
│       ├── Configuration/                 # Options records, validation, connection string builder
│       ├── Health/                        # Health checks, JSON writer, self-probe
│       ├── Services/                      # Admin (entities, counts) and messaging (peek, send, re-send, purge); UI state: shared entity counts, browser settings, time text
│       ├── Models/                        # View models (records)
│       ├── Components/
│       │   ├── Hrefs.cs                   # Every app URL, entity names escaped as one segment
│       │   ├── Layout/                    # Main layout, navigation bar, settings panel
│       │   ├── Pages/                     # Queues, Topics, Topic, Explorer
│       │   └── Shared/                    # Message grid, detail panel, send dialog, confirm dialog, list toolbar, count link
│       └── wwwroot/                       # app.css, explorer.js (local storage, time zone, clipboard)
├── tests/
│   ├── ServiceBusEmulatorExplorer.UnitTests/         # Options, builders, mappers, health JSON, bUnit components
│   └── ServiceBusEmulatorExplorer.IntegrationTests/  # Testcontainers emulator, WebApplicationFactory
├── scripts/
│   ├── format-csharp.sh                   # ReSharper cleanupcode wrapper
│   ├── inspect-code.sh                    # ReSharper inspectcode check for .cs and .razor (CI)
│   ├── agent-hooks/                       # deny-secrets.sh, protected-patterns.txt, verify-agent-config.sh, tests
│   └── config-guard/                      # check-config-secrets.sh, sensitive-leaves.jq, allowed-values.txt, fixtures, tests
├── .githooks/pre-commit                   # Runs the config secret guard on staged files
├── .claude/settings.json                  # Read deny rules + Bash PreToolUse hook
├── .codex/config.toml                     # Sandbox deny profile
├── .github/
│   ├── hooks/deny-secrets.json            # Copilot preToolUse hook
│   ├── workflows/build-and-test.yml       # Format check, build, unit + integration tests, container health job
│   ├── workflows/release-please.yml       # Release PR, tag, then image build + push to GHCR
│   ├── workflows/agent-config-check.yml
│   ├── workflows/config-secret-guard.yml
│   └── dependabot.yml
├── release-please-config.json  .release-please-manifest.json  version.txt  CHANGELOG.md
├── docs/
│   ├── agent-secret-access.md
│   └── config-secret-guard.md
├── tasks/                                 # spec.md, plan.md, todo.md
├── CLAUDE.md
├── LICENSE                                # MIT
└── README.md                              # Usage, compose snippet, config table, "not affiliated with Microsoft"
```

## Code Style

- File-scoped namespaces; primary constructors when parameters become fields; `record` for options, models and DTOs.
- Explicit built-in types (`int`, `string`, `bool`); `var` only when the type is obvious from the right-hand side.
- Collection expressions (`[]`, `[..other]`).
- Private fields `_camelCase`.
- Log messages are short fragments without a trailing period, with structured placeholders.
- XML doc comments always multi-line; tags on their own lines; never `/// <summary>…</summary>` on one line.
- Comments and XML docs one or two lines; no rationale essays or spec references in code.
- Async methods take a `CancellationToken` and pass it through.
- Options: every member `required`; no optional members.

```csharp
namespace ServiceBusEmulatorExplorer.Services;

/// <summary>
/// Reads entities from the emulator admin API. Sample of style only: real counts come from peeking.
/// </summary>
public sealed class EntityService(ServiceBusAdministrationClient admin, ILogger<EntityService> logger) : IEntityService
{
    public async Task<IReadOnlyList<QueueSummary>> GetQueuesAsync(CancellationToken cancellationToken)
    {
        List<QueueSummary> queues = [];
        await foreach (QueueRuntimeProperties queue in admin.GetQueuesRuntimePropertiesAsync(cancellationToken))
        {
            queues.Add(new QueueSummary(
                queue.Name,
                queue.TotalMessageCount,
                queue.ActiveMessageCount,
                queue.DeadLetterMessageCount,
                queue.ScheduledMessageCount));
        }

        logger.LogDebug("Loaded {QueueCount} queues", queues.Count);
        return queues;
    }
}

public sealed record QueueSummary(string Name, long Total, long Active, long DeadLetter, long Scheduled);
```

## Testing Strategy

| Level | Project | Covers | Tools |
|---|---|---|---|
| Unit | `UnitTests` | Options binding and validation (each setting, defaults, invalid ports), flat environment variable mapping and source precedence, `appsettings.json` keys match the options records, connection string builder, Kestrel port precedence, health JSON writer, message body formatting, view-model mapping | xUnit v3, Shouldly, NSubstitute, Bogus |
| Component | `UnitTests` | Read-only mode hides actions, confirm dialog gating purge, grid rendering, detail panel | bUnit |
| Integration | `IntegrationTests` | Real emulator via Testcontainers, one shared connection: entity lists and counts, computed subscription count, peek and paging with real messages, dead-letter reason round-trip, send, re-send (selected messages move, unselected stay with delivery count +1, failed send keeps the message), purge, re-send and purge refused on a session-enabled queue, `/health/live`, `/health/ready` healthy and unhealthy, `--healthcheck` exit codes | `Testcontainers.ServiceBus`, `WebApplicationFactory` |
| Static | `build-test` CI step | `scripts/inspect-code.sh`: ReSharper inspections of severity WARNING and above in `.cs` and `.razor`, so what the IDE flags but the compiler accepts (Razor markup the IDE cannot parse, ambiguous calls, unused usings) fails CI | `dotnet jb inspectcode` (pinned local tool) |
| Container | CI job, since 1.0.0 | Image builds for both platforms; the full compose stack starts with a non-default `EXPLORER_HTTP_PORT`; the explorer reaches `healthy` and answers `/health/ready` with 200 | docker compose + `docker inspect` + curl from the runner |

Conventions:

- Assertions with Shouldly only; mocks with NSubstitute; test data (message bodies, properties, entity names) generated with Bogus, with a fixed seed where a test asserts on the generated values.
- Test names are declarative facts with underscores: `Peek_does_not_change_delivery_count`, `Port_outside_range_fails_startup`.
- Cancellation via injected `ITestContextAccessor` (`_testContextAccessor.Current.CancellationToken`), never the static `TestContext.Current`.
- Integration tests seed their own messages into dedicated entities so tests can run in parallel; one emulator container per test assembly via a collection fixture.
- No coverage percentage gate; every acceptance criterion above has at least one test.

## Boundaries

**Always**
- Run `scripts/format-csharp.sh -p "<changed projects>"`, build and the affected tests before saying a task is done.
- Restore with `--locked-mode`; regenerate lock files with `--force-evaluate` after package changes.
- Keep every port and host configurable; a new setting gets an `appsettings.json` key with its default, a flat environment variable and a README row.
- Keep the explorer read-only towards entity definitions.
- Keep the explorer at one AMQP connection to the emulator.
- Scrub anything copied from other repositories for company names, internal hostnames, tenant IDs and emails before it lands here.
- Update this spec first when a decision changes.

**Ask first**
- Adding or upgrading a package, or changing the base image.
- Changing CI, release or Dependabot workflows.
- Changing the protected-pattern list, deny rules or the config guard.
- Adding a feature not listed here, or any action that changes data in the emulator.
- Creating the GitHub repository.

**Never**
- Push or tag; the maintainer does that. Commits are made on a feature branch, one per task, only after the task is reviewed; never on `main`.
- Modify `global.json` without approval.
- Add secrets or real connection strings to any committed file (the emulator's public `SAS_KEY_VALUE` is the only allowed key value).
- Run `dotnet user-secrets`, or create or edit `.env`; both are the maintainer's manual steps.
- Read credential-bearing files (`.env*`, `appsettings.*.json`, `certs/`, `*.pfx`, `*.key`, `*.pem`, the user-secrets store).
- Use "Azure" or Microsoft branding in the project or image name, or imply Microsoft affiliation.
- Remove or skip a failing test without approval.

## Success Criteria

1. `docker compose -f docker-compose.yaml -f docker-compose.explorer.yaml up -d --build` brings up SQL Server, the emulator and the explorer; the explorer container is `healthy` within 30 s. `docker compose up -d` alone brings up the emulator for `dotnet run`.
2. With `EXPLORER_HTTP_PORT=5401` the explorer is reachable on `http://localhost:5401` and stays healthy.
3. The queues and topics page lists every entity from `azure-service-bus-emulator-config.json` with counts matching the messages actually in each entity (computed by peeking). A message sent to `orders-expiring` appears on its Dead-letter tab after its TTL; the emulator sweeps periodically, so allow about 40 seconds.
4. After sending 3 messages through the UI and dead-lettering the first one with the Dead-letter action, counts update on Refresh, the message appears on the Dead-letter tab with its reason, and re-send moves it back.
5. Purge empties a queue and reports the number removed.
6. With `EXPLORER_READONLY=true`, no send, re-send, dead-letter or purge control is rendered and the corresponding service calls are rejected.
7. Stopping the emulator turns `/health/ready` and the UI badge unhealthy within one refresh, while `/health/live` and the container health stay healthy.
8. CI passes on a clean clone: format check, build, unit, integration and container health job.
9. A release-please release publishes `ghcr.io/wondertalik/servicebus-emulator-explorer:{X.Y.Z,X.Y,latest}` for linux/amd64 and linux/arm64.
10. The agent hooks, config guard and their self-tests pass, and no copied file contains company-specific data.

## Maintainer Setup (manual, on GitHub)

These cannot be done from the repository and are needed once. Workflows: `build-and-test.yml` (jobs `build-test`, `container`), `agent-config-check.yml` (job `agent-config-check`), `config-secret-guard.yml` (job `config-secret-guard`), `release-please.yml` (jobs `release-please`, `image`, `image-dry-run`), and `.github/dependabot.yml`.

1. **Create the repository** `wondertalik/servicebus-emulator-explorer` (public) and push `main`.
2. **Workflow permissions**: Settings → Actions → General → Workflow permissions:
   - Keep the default token read-only ("Read repository contents and packages permissions"); every workflow declares what it needs per job.
   - "Allow GitHub Actions to create and approve pull requests" can stay off: release-please opens its PR with the GitHub App token (step 4), not with `GITHUB_TOKEN`.
   - If the repository restricts which actions may run, allow `actions/*`, `docker/*` and `googleapis/release-please-action` (all are pinned to commit SHAs).
3. **Protect `main`** with a ruleset or branch protection: require pull requests and these status checks, by job name: `build-test`, `container`, `agent-config-check`, `config-secret-guard`. Renaming a job breaks its required check.
4. **Release PRs and CI**: a pull request opened with the workflow's `GITHUB_TOKEN` does not run its checks without a manual approval, so release-please writes through a GitHub App instead, and the required checks run on the release PR like on any other.
   - Create a GitHub App on the owner account (Settings → Developer settings → GitHub Apps): webhook off, installable only on this account, repository permissions Contents, Issues and Pull requests read and write, nothing else.
   - Generate a private key and install the App on this repository only.
   - Repository Settings → Secrets and variables → Actions: variable `RELEASE_PLEASE_APP_CLIENT_ID` (the App's Client ID) and secret `RELEASE_PLEASE_APP_PRIVATE_KEY` (the whole `.pem`). Delete the downloaded key afterwards.
5. **Dry-run the image** once before the first release: Actions → release-please → Run workflow on `main` (job `image-dry-run` builds linux/amd64 and linux/arm64 without logging in or pushing).
6. **Make the image public** after the first release: the first GHCR push creates the package as private. Package settings → Change visibility → Public. The package is linked to the repository through the `org.opencontainers.image.source` label.
7. **Publish permission**: only the `image` job has `packages: write`, through the workflow's `GITHUB_TOKEN`; no personal token or secret is needed.
8. **Dependabot**: `.github/dependabot.yml` turns on weekly version updates for NuGet, GitHub Actions, the Dockerfile base images and the .NET SDK in `global.json`. A pull request that raises the SDK is finished by hand: the lock files are regenerated and the Dockerfile's SDK image is raised to the same version. Dependabot alerts and security updates are separate repository settings (Settings → Code security) and are optional.

## Decisions

| Question | Decision |
|---|---|
| Docker `HEALTHCHECK` endpoint | Liveness |
| Auto-refresh interval | `EXPLORER_REFRESH_SECONDS`, default 5 |
| Container-health CI job | Yes, since 1.0.0 |
| Docs-only changes in CI | A `changes` job in `build-and-test.yml` compares the commits; when every changed file is `*.md` or under `docs/` or `site/`, `build-test` and `container` are skipped by `if:`. `paths-ignore` is not used, because it would leave the required checks pending; a skipped job counts as passed. No base commit, or a failed diff, counts as code, and if the `changes` job fails, both jobs run |
| Formatter | ReSharper CLI 2026.3.1 with the maintainer's existing `.editorconfig` and `format-csharp.sh` |
| Code inspection | `scripts/inspect-code.sh` in the `build-test` job after the build, severity WARNING and above, `.cs` and `.razor`, no build of its own (`--no-build`; restored references are enough). Findings are fixed at the cause; a suppression comment only for a proven false positive, with the reason next to it. Added after the IDE flagged Razor errors the compiler accepted: a literal `"` before `@Name` in markup text makes ReSharper misparse the element (use `&quot;`), and the formatter then writes `</Tag >` |
| Solution format | `.slnx` |
| Message counts | Computed by peeking, capped at 1000 per sub-queue; the emulator's admin counts are 0 and are not used |
| Read-only mode | Off by default |
| Local stack | `docker-compose.yaml` (emulator + SQL Server) and `docker-compose.explorer.yaml` overlay (explorer from the local Dockerfile) |
| Explorer port | 8390 from source, in the container and on the host in compose; `EXPLORER_HTTP_PORT` moves it everywhere, on both sides of the compose mapping. The overlay and the README snippet set only what differs from the defaults |
| Local configuration | dotnet user-secrets; `appsettings.json` documents every key with its default; environment variables in Docker |
| Image | `ghcr.io/wondertalik/servicebus-emulator-explorer` |
| Listen address | Localhost only outside a container, every interface inside one (detected with `DOTNET_RUNNING_IN_CONTAINER`) |
| Entity properties | Read-only, from the admin API only (not the config file), shown on the queue, subscription and topic pages; the UI says it shows what the emulator reports (task 22a) |
| Test runner | Microsoft.Testing.Platform, set in `global.json` (`"test": { "runner": "Microsoft.Testing.Platform" }`), because xunit.v3 4.x no longer supports VSTest on the .NET 10+ SDK |
| Trying out workflow changes | `.github/workflows/playground.yml`, job `playground`: runs on pushes to `playground/**` branches (the file as it is on that branch) and on `workflow_dispatch` (`gh workflow run playground.yml --ref <branch>` once the file is on `main`). No pull request or schedule trigger, `contents: read` only, no secrets, one concurrent run per ref. Branch protection and environments still apply to it. It is not a required check, and `build-and-test.yml` is not involved because a playground branch has no pull request |
| Project page | A static page at <https://wondertalik.github.io/servicebus-emulator-explorer/>, source in `site/` (one `index.html`, one `style.css`, no framework, external font, script library or tracker); `.github/workflows/pages.yml` deploys it on pushes to `main` that touch it. See "Project page" |

## Project page

- **Where.** `site/index.html` and `site/style.css`, published by `.github/workflows/pages.yml` to GitHub Pages. The workflow assembles the artifact from `site/`, `docs/images/` (as `images/`) and the app's `favicon.svg`, so the screenshots and the logo exist once in the repository.
- **What is on it, top to bottom.** Logo, name, tagline and two buttons (GitHub, Quick start); the message-detail screenshot as the hero; a short feature list with four more screenshots (queues and topics, dead letters, send dialog, topic rules); the quick start (the README's compose snippet, with a copy button); the MCP server: a paragraph, then turning it on, keeping the token in the shell and registering it (the `claude mcp add` command and a `.mcp.json`, each with a copy button), with links to the guide's sections; the security note (no login, local development tool, keep it on `127.0.0.1`); a footer with the docs, the MCP guide, releases, the container image, the licence and "Not affiliated with or endorsed by Microsoft."
- **Rules.** Light and dark by `prefers-color-scheme`, the dark screenshots through `<picture>`; usable at phone width and by keyboard; no analytics, trackers, external fonts or CDNs; only the invented data of `docs/images/`. The only script is the copy button.
- **Kept in step.** The quick start and MCP blocks mirror the README's compose snippet and `docs/mcp-server.md`; change them together.
- **Version.** The image line carries `x-release-please-version` in an HTML comment, and `site/index.html` is an `extra-files` entry of release-please, so a release updates it like the README.
- **CI.** A change that touches only `site/`, `docs/` or `*.md` skips `build-test` and `container` like any docs change (the `changes` job counts `site/*` as docs). The workflow's jobs (`pages-build`, `pages-deploy`) have different names from the required checks.
- **Preview.** `scripts/preview-site.sh` assembles the same folder into a scratch directory and serves it on a local port.

## Versioning

- Releases follow semantic versioning and are cut by release-please from the conventional commits on `main`: `fix` raises the patch, `feat` the minor, a breaking change (`!` or a `BREAKING CHANGE` footer) the major.
- **1.0.0** (2026-12-02) is the first release. It contains everything this document calls phases 1 to 7 and features F1 to F7. The manifest started at `0.0.0` and release-please starts a new project at 1.0.0, so there never was a 0.x release.
- **1.1.0** (2026-12-03): phase 8, the MCP server, and phase 9, navigation, links and settings. Phase 8 only adds settings and an endpoint that is off by default, and phase 9 adds routes and keeps the old ones, so it is a minor release.
- 1.1.0 also moves the default port from 8080 to 8390. By the rule below that is a breaking change; the maintainer accepted it in a minor release because the project was one day old and had no other users.
- Phase 9 was first planned as 1.2.0; release-please folded it into the 1.1.0 release pull request together with phase 8, so there is no 1.2.0 for it.
- **1.2.0** (2026-12-12): phase 10, the dead-letter action, and phase 11, Receive mode, with the project page. **1.2.1** (2026-12-13) has no change to the app.
- Image tags per release: the full version (`1.0.0`), the minor line (`1.0`) and `latest`. The README pins the full version and release-please updates that line.
- What counts as a breaking change for this tool, and therefore needs a major release: renaming or removing a setting or environment variable, changing a default so that an existing compose file behaves differently, changing the port or a health endpoint path, and, from 1.1.0 on, renaming or removing an MCP tool or one of its parameters or result fields.

## Phase 8: MCP server (release 1.1.0)

Status: released in 1.1.0 (2026-12-03).

### Objective

Let an AI coding agent on the developer's machine inspect and replay messages on the local emulator through the explorer, instead of writing throwaway scripts with the Service Bus SDK.

The typical session: a chain of queue-triggered handlers stops; the agent needs to see which queue holds the message, read why it was dead-lettered, and, after the developer fixes the cause, send it again.

User stories:
- As an agent, I list queues, topics and subscriptions with their active and dead-letter counts, so I know where messages are stuck.
- As an agent, I peek messages and dead letters with their bodies, properties and dead-letter reasons, without changing anything.
- As an agent, I re-send a dead-lettered message that I select by message ID, sequence number or a field of its JSON body.
- As an agent, I send a message and purge a queue or dead-letter queue when the developer asks for it.
- As a developer, I decide whether the agent may change data at all, with the same read-only switch as the UI, and I can require a token.

Out of scope for this phase:
- A stdio transport or a separate MCP process. The endpoint lives in the running explorer.
- MCP resources, prompts, sampling, elicitation and subscriptions. Tools only.
- OAuth. The optional protection is a static bearer token.
- Creating, changing or deleting entities; receiving messages other than for re-send and purge.
- Any target other than the emulator.

### Tech stack additions

| Area | Choice |
|---|---|
| MCP SDK | `ModelContextProtocol.AspNetCore` 2.4.0 (Apache-2.0), the official C# SDK. It targets net8.0, net9.0 and net10.0; the explorer on net11.0 uses the net10.0 assets (verified: restore, build and run on net11.0 without warnings). It brings three transitive packages: `ModelContextProtocol`, `ModelContextProtocol.Core` and `Microsoft.Extensions.AI.Abstractions` 10.11.0. A new dependency: approved together with this section. |
| Transport | Streamable HTTP, one endpoint, `POST /mcp`, registered with `AddMcpServer().WithHttpTransport(...)` and `app.MapMcp("/mcp")`. Stateless mode, set explicitly although it is the SDK default: no sessions, no `Mcp-Session-Id`, GET and DELETE answer 405, and the legacy SSE endpoints stay off. The switch for those endpoints (`EnableLegacySse`) is obsolete in 2.4.0 and is not set; stateless mode leaves `/sse` and `/message` unmapped. This matches protocol revision 2026-07-28, where protocol-level sessions were removed. |
| Protocol | Verified in a spike: one stateless server serves clients on 2026-07-28 (the SDK client's default) and on 2025-11-25, 2025-06-18, 2025-03-26 and 2024-11-05, with no extra configuration. Tests pin one client to 2026-07-28 and one to 2025-06-18. |
| Services | The tools call the existing `IEntityService`, `IMessageService` and `WriteGuard`. No second `ServiceBusClient`: the explorer still holds exactly one AMQP connection. |

Facts established by a spike against the 2.4.0 packages on net11.0 (a scratch app, the SDK's own client and curl), which the design below relies on:

- **The SDK validates neither `Origin` nor `Host` and has no authentication by default.** A request with a foreign `Origin` or `Host` is served. The checks in "Security" are the explorer's own, added as an endpoint filter on `MapMcp("/mcp")`, which leaves the rest of the app untouched.
- **In stateless mode nothing in the protocol gates access.** A bare `tools/call` POST with no handshake and no version header is executed. The Host, Origin and token checks are the only gate.
- **Tool parameter names go out exactly as written in C#.** A serializer naming policy changes result fields only, not the input schema. Tool names are set with `Name`.
- **Only the hints a tool sets are sent.** Unset hints fall back to the protocol defaults (`destructiveHint` true, `openWorldHint` true), so every tool sets all four explicitly.
- **A typed result is sent as `structuredContent` plus one text block with the same JSON.**
- **The generated output schema lists every member of the result record as required**, nullable ones typed with `null` (`["string","null"]`), but the SDK's default serializer options leave null members out (`WhenWritingNull`). A client that validates `structuredContent` against `outputSchema` (Claude Code does; the SDK's own client does not) rejects such a result. The explorer therefore registers its tools with the SDK options plus `DefaultIgnoreCondition = Never`, so nulls are written; the schemas themselves are unchanged.
- **Errors.** An unexpected exception reaches the client as `isError` with a generic message; its detail goes only to the server log. A missing or wrongly typed argument also gets only the generic message. An `McpException` shows its message to the model but is logged at error level with a stack trace. A returned `CallToolResult` with `IsError` is the quiet form. An unregistered tool name is the protocol error -32602 "Unknown tool".
- **Logging.** At Information and Debug the SDK logs neither arguments nor results. At Trace it logs every complete result, which for `peek_messages` means message bodies. The category is `ModelContextProtocol.Server.McpServer`.
- **When `MapMcp` is not called, `/mcp` answers 404** in a bare app. In the explorer that does not hold: the Razor components' catch-all route takes the path (a POST gets 400, a GET the not-found page, and with the endpoint on a GET also falls through to it). The explorer therefore answers `/mcp` explicitly: 404 for every method when the endpoint is off, and 405 with `Allow: POST` for GET and DELETE when it is on.
- **No server-side timeout.** A client that disconnects cancels the tool's `CancellationToken`.
- **The SDK client runs against `WebApplicationFactory` in process** through `HttpClientTransport` with the factory's `HttpClient`, and sends a token through `AdditionalHeaders`.

### Configuration

| Setting (`appsettings.json`) | Environment variable | Default | Purpose |
|---|---|---|---|
| `Explorer:McpEnabled` | `EXPLORER_MCP_ENABLED` | `false` | Maps the `/mcp` endpoint. When false the endpoint is not mapped and answers 404. |
| `Explorer:McpToken` | `EXPLORER_MCP_TOKEN` | empty | When set, every MCP request must carry `Authorization: Bearer <token>`. When empty, the endpoint is as open as the UI. |
| `Explorer:McpAllowedHosts` | `EXPLORER_MCP_ALLOWED_HOSTS` | `localhost;127.0.0.1;[::1]` | Host names accepted in the `Host` header and as the host of the `Origin` header of MCP requests; the port is not compared. Add the compose service name when another container calls the endpoint. |

- The same layering and startup validation as the other settings. A token that is set but shorter than 32 characters stops the explorer with a message naming the setting; the README shows `openssl rand -hex 32`. A token that starts or ends with whitespace also stops the explorer, naming the setting: the HTTP stack trims header values, so no request could ever match it and every client would get 401. Neither message shows the token, and the options record prints only whether a token is set, so logging the options cannot leak it.
- `Explorer:McpToken` is a sensitive key for the config guard: it stays empty in `appsettings.json`, and the token comes from the environment or user secrets only.
- `EXPLORER_READONLY=true` means the MCP server does not know the three write tools: they are taken out of its tool collection when its options are built, from the validated settings, before any request (the same effect as not registering them: absent from `tools/list`, and a call is the protocol error "Unknown tool"). The service refuses writes as it does for the UI. There is no separate MCP write switch.
- Options records keep every member `required`; the README table and its test gain the three rows.
- `docker-compose.explorer.yaml` passes `EXPLORER_MCP_ENABLED` and `EXPLORER_MCP_TOKEN` through (the allowed hosts keep their default), and the README `.env` section lists them in the optional block:

```dotenv
EXPLORER_MCP_ENABLED=true
# optional; generate with: openssl rand -hex 32
EXPLORER_MCP_TOKEN=<random value>
```

### Security

The endpoint reads message bodies and can change data. These rules apply whenever it is enabled:

- **Emulator only, by construction.** The app builds its connection strings from host and ports with `UseDevelopmentEmulator=true`. No tool takes a connection string, a host or a port.
- **One request guard, as an endpoint filter on `/mcp`.** It runs the Host, Origin and token checks below, in that order, before the SDK sees the request.
- **Origin check** (a MUST in the MCP specification; the SDK does not do it). A request whose `Origin` header is present and whose host is not one of the allowed hosts, including `Origin: null`, is answered with 403. A request without `Origin`, which is what command-line agents send, is accepted.
- **Host check** (the SDK does not do it). A request whose `Host` header is not one of the allowed hosts is answered with 403. This and the Origin check are the DNS-rebinding protection. They apply to `/mcp` only, so the UI and the health endpoints keep working behind any host name.
- **Token.** When `Explorer:McpToken` is set, a missing or wrong token gets 401 with `WWW-Authenticate: Bearer`. The comparison is constant-time for content and for length: both sides are hashed with SHA-256 and the digests are compared, so a presented value of another length takes the same time. The token is accepted only in the `Authorization` header, never in the query string. It is never logged and never returned by a tool.
- **Content type.** The guard adds no content-type check, because none is needed: the SDK maps `POST /mcp` for `application/json` only, so routing refuses any other type before the guard and before the SDK reads the body (the status code pages show that refusal as 400), and a POST without a content type fails in the SDK without being read as a message (500). This matters because the Origin check compares the host only: a page served from another localhost port passes it, and a browser sends `text/plain` or form posts across origins without a preflight. A regression test posts a complete `tools/call` with each such type and proves no handler runs. If an SDK upgrade ever accepts them, the guard gets a 415 check after the token check (Host, Origin, token, content type: a caller without the token learns nothing but 401).
- **Warning without a token.** When the endpoint is on and `Explorer:McpToken` is empty, the explorer logs one warning at start-up naming the setting. The token itself is never logged.
- **Reachability.** From source the explorer listens on localhost only. In a container the published port decides; the README snippet and `docker-compose.explorer.yaml` both publish on `127.0.0.1`, so another machine on the network cannot reach the port even when it sends an allowed `Host`. The README says that binding to localhost is not authentication and recommends the token whenever the endpoint is enabled.
- **Write tools follow read-only mode,** enforced in `WriteGuard`, not only by hiding the tools.
- **No message content in logs.** Tool calls are logged with tool name, entity, counts and outcome. Bodies, application property values and selector values are never logged, at any level. Two measures make that hold: the SDK's log categories (`ModelContextProtocol.*`) are capped at Debug, because at Trace the SDK logs complete results; and no exception message ever contains message content, because the SDK logs exception messages. The cap is enforced in the logger factory, by a decorator that wraps every logger of those categories, not by a logging filter: the most specific configured rule wins (a provider-specific rule beats any rule added in code), so a filter could be lowered by configuration.
- **Hints are not controls.** Tool annotations tell a client which tools are read-only or destructive so it can ask the user; the specification tells clients not to trust them from unknown servers. The explorer's own protection is the read-only switch and the token.

### Tools

Tool names use lower case with underscores. Parameter and result field names are camelCase, because the SDK sends parameter names exactly as written in C#; snake_case parameters would need C# parameters that break the naming rules. Every tool takes the entity as `queue`, or as `topic` together with `subscription`; exactly one form must be given.

| Tool | Annotations | Purpose |
|---|---|---|
| `list_entities` | read-only | Queues, topics and subscriptions with status, requires-session and counts |
| `peek_messages` | read-only | Messages or dead letters of one entity, without locking or removing |
| `resend_dead_letter` | changes state, not destructive, not idempotent | Sends a copy of selected dead letters to the main entity and removes the originals |
| `send_message` | changes state, not destructive, not idempotent | Sends one message to a queue or topic |
| `purge` | destructive, idempotent | Removes every receivable message of a queue, subscription or dead-letter queue |

Phase 10 adds a sixth tool, `dead_letter_message`; see D5 there.

Every tool sets all four hints explicitly, because the SDK sends only the hints that are set and the protocol defaults for the others are `destructive` and `open world`. All of them set the open-world hint to false: they touch only the local emulator. Server identity is set explicitly to `servicebus-emulator-explorer` with the release version, which comes from `version.txt` through the build (`<Version>` in `Directory.Build.props`; the Dockerfile copies the file).

**`list_entities`**
- Parameter: `includeCounts` (default true).
- Returns queues, and topics with their subscriptions. Counts are the explorer's peek-based counts: `active`, `scheduled` and `deadLetter`, each with `atLeast` true when the cap of 1000 was reached. Entities are counted one at a time.

**`peek_messages`**
- Parameters: the entity, `subQueue` (`active` or `dead-letter`, default `active`), `maxCount` (1 to 100, default 10), `fromSequenceNumber` (optional), `maxBodyBytes` (default 16384, at most 262144).
- Returns per message: sequence number, message ID, state, enqueued time, delivery count, content type, subject, correlation ID, session ID, time to live (a duration as `hh:mm:ss`), application properties, the dead-letter reason, description and source, and the body.
- Body form: `bodyJson` when the body is valid JSON nested at most 48 levels deep (the serializer for results stops at depth 64, and the result and the protocol envelope nest the body further; a deeper body made the call fail without a reply), `bodyText` when it is strict UTF-8 text, `bodyBase64` otherwise. Exactly one of the three is set: a body that is the JSON literal `null` is returned as `bodyText` "null". `bodyBytes` is the full size, and `bodyTruncated` is true when the body was cut at `maxBodyBytes`. A truncated JSON body is returned as text.
- Also returns `nextSequenceNumber` for the following call, or null at the end.
- Works on session-enabled entities. Never changes delivery counts.

**`resend_dead_letter`**
- Parameters: the entity whose dead-letter queue is read; exactly one selector, which is `messageId`, `sequenceNumber`, or `bodyField` with `bodyValue` (a dot-separated path into a JSON body, compared as a string; `bodyValue` "null" therefore matches a JSON null as well as the string "null"); `allMatches` (default false); `newMessageId` (default false).
- Order: the copy is sent first, and the dead-lettered original is completed only after the send succeeded. A failed send leaves the original in place.
- The copy keeps the body bytes, content type, subject, correlation ID, session ID and application properties. The dead-letter reason and description properties are removed. The message ID follows the rule below.
- Message ID rule. Measured on the emulator: on an entity with duplicate detection, a copy that keeps the ID of a dead-lettered message is dropped silently while the send succeeds, as long as the ID is inside the detection window. Completing the original after such a send would lose the message. Therefore:
  - `newMessageId` has three states: not given (automatic), true, false.
  - Automatic: the copy gets a new ID when the target entity has duplicate detection enabled, and keeps the original ID otherwise. The result says which was done, and returns the old and the new ID.
  - True: always a new ID.
  - False on an entity with duplicate detection: the copy keeps the ID, and the original is completed only after the copy was seen on the target by a peek within 10 seconds. If it is not seen, the original stays dead-lettered and the outcome says what was observed: the copy was not seen on the queue within 10 seconds, either because the broker dropped it as a duplicate or because a consumer already received it; check that before re-sending with `newMessageId` true, which would otherwise process the message twice. For a topic the copy cannot be peeked, so this combination is refused with that explanation. If the peek that records what is on the queue fails before the send, nothing is sent, the dead letter stays and the outcome is failed. If the check fails after the send, the dead letter stays and the outcome is re-sent with the original kept, saying that the copy was sent but could not be verified, so the queue may now hold it.
  - The original ID is kept in the application property `OriginalMessageId` whenever the copy gets a new one.
- No match: a result with `resent` 0, `notFound` true and `scanned`, the number of dead letters examined. It is not an empty success.
- Several matches without `allMatches`: nothing is re-sent. The result lists the matching sequence numbers and says how to proceed.
- Every message that was received but not selected, and every selected one that stays dead-lettered, is released before the tool returns, so a second call right after does not find it locked.
- `notFound` as an outcome status means the dead letter is no longer there; a selected message that is still dead-lettered when the pass ends is `notProcessed` with the reason in `error`, and `note` says the call can be repeated. A pass or purge that stops on an error returns what it did, with `note` saying so (purge: `complete` false).
- From a subscription the copy goes to the topic and reaches every matching subscription. The tool description says so.
- Per-message outcomes use the same statuses as the UI: re-sent, re-sent with the original kept, failed, not found, not processed. `resent` counts the copies sent: re-sent and re-sent with the original kept. `messageIdMode` is `automatic`, `new` or `keep`, mapped explicitly from the mode so that renaming an enum member cannot change the wire value.
- Refused on session-enabled entities, as in the UI.

**`send_message`**
- Parameters: `queue` or `topic`; `body`; optional `contentType`, `subject`, `messageId`, `correlationId`, `sessionId`, `applicationProperties` (string values), `timeToLiveSeconds`, `scheduledEnqueueTimeUtc` (ISO 8601 with `Z` or an offset only; a time without either, a date alone and other notations are refused naming the format, because they would be guessed at).
- The same checks as the UI before the broker is called: at most 256 KB, a time to live of at most 1 hour, a JSON content type requires a valid JSON body, and a session-enabled queue requires a session ID.
- Returns the message ID, and the sequence number when the message was scheduled.

**`purge`**
- Parameters: the entity and `subQueue` (`active` or `dead-letter`). There is no default; the caller must name it.
- Returns the number removed and whether the purge was complete; it is not complete when the emulator lagged and when the call was stopped. Scheduled and deferred messages stay. The emulator-lag handling of the UI purge applies.
- Refused on session-enabled entities.

**Results and errors**
- Each tool returns structured content with an output schema, and the same JSON as text for clients that read only text.
- Every result field is always present; a field without a value is written as `null`, never left out, so the result satisfies its own output schema. Tests check every tool's result against its advertised schema, including the null and empty cases.
- A refusal or a failure the agent can act on (unknown entity, invalid arguments, a limit exceeded, a session entity, the emulator not answering) is a tool result with `isError` true and a short message that names the cause and, where there is one, the fix.
- How: one call-tool filter turns the explorer's own refusal and argument exceptions (`WriteRefusedException`, a new `ToolArgumentException`, the emulator-unreachable case) into an error result. That keeps typed results on the tools, avoids the SDK's "An error occurred invoking" prefix, and keeps expected refusals out of the error log.
- Every tool validates its own arguments and names the offending one, because the SDK reports a missing or wrongly typed argument only as a generic failure. Unknown extra arguments are ignored by the SDK.
- Anything unexpected stays generic for the client (`isError` with the SDK's generic text) and is logged on the server.
- An unknown tool is the SDK's protocol error -32602. That is also what a write tool returns in read-only mode, because it is not registered; the descriptions of the two read tools say that the write tools are absent in read-only mode.
- A cancelled call (the client disconnected) follows the UI's rules: purge reports what it removed so far, and re-send finishes the message it had started.
- Tool descriptions state what the tool changes, that counts are lower bounds, the topic behaviour of re-send, and that the server is for the local emulator only.

### Project structure additions

```
src/ServiceBusEmulatorExplorer/
├── Mcp/
│   ├── McpEndpoint.cs            # registration, MapMcp("/mcp"), enabled check, write tools only when not read-only
│   ├── McpRequestGuard.cs        # endpoint filter: Host, Origin and token checks for /mcp
│   ├── ToolErrorFilter.cs        # call-tool filter: refusals and argument errors become error results
│   ├── ToolArguments.cs          # argument validation shared by the tools
│   ├── EntityTools.cs            # list_entities
│   ├── MessageTools.cs           # peek_messages
│   ├── WriteTools.cs             # resend_dead_letter, send_message, purge; dead_letter_message since phase 10
│   └── Models/                   # tool input and output records
tests/ServiceBusEmulatorExplorer.UnitTests/Mcp/
tests/ServiceBusEmulatorExplorer.IntegrationTests/Mcp/
docs/mcp-server.md                # tool reference and client setup
```

Selecting dead letters by message ID or body field is added to `IMessageService`, so the UI and the tools share one implementation.

### Change to the UI re-send (F4)

Release 1.0.0 always keeps the message ID when it re-sends, and completes the original as soon as the send returns. On an entity with duplicate detection, inside the window, that loses the message: the broker drops the copy silently and the explorer then removes the original. The message ID rule above is implemented in `IMessageService` and therefore fixes the UI too:

- The UI uses the automatic mode. The confirmation dialog says when the target has duplicate detection and that the copies get new message IDs, with the original ID kept in `OriginalMessageId`.
- This is a bug fix and did not wait for the rest of the phase: it was merged to `main` before phase 8. Release 1.0.1 was not published, so the fix ships in 1.1.0.

### Commands

```bash
# Run with the endpoint on
EXPLORER_MCP_ENABLED=true dotnet run --project src/ServiceBusEmulatorExplorer

# Register it in an MCP client (the README also shows the token variant)
claude mcp add --transport http servicebus-explorer http://localhost:8390/mcp

# MCP tests only
dotnet test ServiceBusEmulatorExplorer.slnx --filter "FullyQualifiedName~Mcp"
```

### Code style

The existing rules apply. Tools are thin: validate the arguments, call a service, map the result. One sample:

```csharp
[McpServerToolType]
public sealed class MessageTools(IMessageService messages)
{
    /// <summary>
    /// Peeks messages without locking or removing them.
    /// </summary>
    [McpServerTool(Name = "peek_messages", Title = "Peek messages", ReadOnly = true, Destructive = false,
        Idempotent = true, OpenWorld = false, UseStructuredContent = true)]
    [Description("Reads messages or dead letters of a queue or subscription on the local emulator. Never locks, " +
                 "removes or changes a message.")]
    public async Task<PeekResult> PeekAsync(
        [Description("Queue name. Give this, or topic and subscription.")] string? queue = null,
        [Description("Topic name, together with subscription.")] string? topic = null,
        [Description("Subscription name, together with topic.")] string? subscription = null,
        [Description("active or dead-letter. Default active.")] string? subQueue = null,
        [Description("1 to 100. Default 10.")] int? maxCount = null,
        CancellationToken cancellationToken = default)
    {
        EntityAddress entity = ToolArguments.Entity(queue, topic, subscription);
        IReadOnlyList<MessageDetail> page = await messages.PeekDetailsAsync(
            entity, ToolArguments.SubQueue(subQueue), null, ToolArguments.Count(maxCount), cancellationToken);
        return PeekResult.From(page);
    }
}
```

### Testing strategy

| Level | What | How |
|---|---|---|
| Unit | Argument validation for every tool; body form and truncation; selector matching, including nested JSON paths; the Host, Origin and token checks with every combination of present, absent, valid and invalid; token length validation; write tools absent from the list in read-only mode; every tool sets all four hints; the log filter caps the SDK categories | xUnit v3, NSubstitute for the services |
| Integration | Each tool end to end over HTTP, with the SDK's MCP client (`HttpClientTransport` over the factory's `HttpClient`) against `WebApplicationFactory` and the emulator container | The shared emulator fixture; every test owns its entities |
| Container (CI) | The `container` job checks `/mcp` on the built image: off answers 404; then, with the endpoint on and a generated, masked token: initialize and `tools/list` (five tools; six since phase 10), 401 without the token or with a wrong one, 403 for a foreign `Host` or `Origin`, 405 for GET | `scripts/check-mcp-endpoint.sh` (curl only), the same script locally |

Integration cases that must exist:
- `list_entities` returns the fixture's entities with counts that match what the test sent.
- `peek_messages` returns every field, the three body forms and a truncated body, and leaves delivery counts unchanged.
- `resend_dead_letter`:
  - by message ID, by sequence number and by body field;
  - on a queue with duplicate detection: automatic mode gives the copy a new ID and it arrives; `newMessageId` false inside the window leaves the original dead-lettered and reports the drop; `newMessageId` false after the window re-sends with the original ID;
  - when the send fails (substituted sender), where the original stays;
  - with no match, returning the scanned count;
  - with several matches, with and without `allMatches`;
  - from a subscription, where every matching subscription receives the copy.
- `send_message` round-trips through peek, and each limit is refused before the broker is called.
- `purge` removes the receivable messages of one sub-queue and leaves the other.
- Read-only mode: the tool list has two tools, and a direct call of a write tool gets the protocol error "Unknown tool".
- Endpoint off: `/mcp` answers 404. Wrong Host or Origin: 403, while `/` and `/health/live` still answer with that Host. Token set: 401 without it or with a wrong one, success with it. A bare `tools/call` without a handshake is held to the same checks.
- A client pinned to protocol 2026-07-28 and a client pinned to 2025-06-18 both complete a tool call.
- A log-capturing test asserts that no log line contains a message body, for one peek and one re-send, with the minimum level configured as Trace.

The emulator fixture gets a queue and a topic with duplicate detection and a short window (PT20S), so the after-the-window case stays fast. An experiment confirmed that emulator 2.0.1 honours duplicate detection with the configured window.

### Boundaries (additions)

Always:
- Keep tools and UI on the same services and the same `WriteGuard`; no tool-only write path.
- Return refusals as tool errors the agent can read, never as a silent empty success.

Ask first:
- Adding a tool or a transport, or any tool that receives or removes messages beyond re-send, purge and (since phase 10) dead-letter.
- Upgrading the MCP SDK to a new major version.

Never:
- Accept a connection string, host or port as a tool argument, or reach anything but the configured emulator.
- Log or persist message bodies, application property values, selector values or the token.
- Enable the endpoint by default, or accept the token anywhere but the `Authorization` header.

### Success criteria

1. With `EXPLORER_MCP_ENABLED=true`, registering the server with `claude mcp add --transport http servicebus-explorer http://localhost:8390/mcp` and asking "why is the orders queue stuck?" lets an agent list the entities and read a dead letter's reason and body.
2. An agent re-sends one dead-lettered message selected by a body field. The message is on the main entity and gone from the dead-letter queue, and a second call right after finds nothing locked.
3. On a queue with duplicate detection, a re-send with default arguments arrives under a new message ID, and no re-send ever removes a dead letter whose copy the broker dropped.
4. With `EXPLORER_READONLY=true` the client sees two tools, and no write is possible.
5. With a token set, a request without it gets 401. A request with a foreign `Origin` or `Host` gets 403.
6. With the setting off, `/mcp` does not exist and the 1.0.0 behaviour is unchanged.
7. Every integration case above passes in CI, and no log line contains a message body.
8. The README has a short section: what the server is for, the one-command registration, the tool list with read-only, changing and destructive marks, and the security note. `docs/mcp-server.md` has the full tool reference.

Status before the 1.1.0 release (phase 8c): criteria 2 to 7 are proven by the integration tests with the SDK's MCP client (no log line contains a message body at Trace, the full suite passed three times in a row); 8 is written (task 36). Still open: 1 to 5 with a real agent against the local stack (the maintainer's check at checkpoints H and I), and 7 in CI on the pull request.

### Decisions

| Topic | Decision |
|---|---|
| Release | 1.1.0, the first release after 1.0.0 |
| Transport | Streamable HTTP on the running explorer, stateless; no stdio |
| Default | Off; `EXPLORER_MCP_ENABLED=true` turns it on |
| Access | Optional bearer token (`EXPLORER_MCP_TOKEN`); Host and Origin checks always on |
| Write tools | Follow `EXPLORER_READONLY` |
| Re-send message ID | Automatic by default: a new ID on entities with duplicate detection, the original ID elsewhere. Keeping the ID on such an entity is verified by a peek before the original is removed |
| Dead letters received but not selected | Released before the tool returns |
| Counts | The explorer's peek-based lower bounds |
| Write tools in read-only mode | Taken out of the server's tool collection when its options are built (same effect as not registering); no list or call filter. A spike showed a list filter alone leaves a hidden tool callable |
| Request checks | One endpoint filter on `/mcp` for Host, Origin and token; the SDK has none |
| Names | Tool names snake_case; parameters and result fields camelCase, as the SDK sends C# names unchanged |
| Expected errors | A call-tool filter maps refusals to error results; tools validate their own arguments |
| SDK logging | `ModelContextProtocol.*` capped at Debug, because Trace logs complete results |

### Open questions for the plan

None.

Answered since the first draft:
- Emulator 2.0.1 honours duplicate detection on queues and topics, with the configured window (at most 5 minutes), and drops duplicates silently. A copy of a dead-lettered message with the same ID is dropped; with a new ID it arrives (experiment against a throwaway emulator container, single run).
- One stateless server serves 2026-07-28 clients and older ones without extra configuration (spike).
- Write tools are hidden in read-only mode by not registering them (decision, backed by the spike).

## Phase 9: Navigation, links and settings (release 1.1.0)

Status: built in tasks 38 to 48 of `tasks/plan.md` (outcomes recorded there); released in 1.1.0 (2026-12-03).

### Objective

Show more of a long entity list on one screen, reach any list of messages in one click, and make every view a link that can be shared or opened in a new tab.

Where this phase and "Layout", F1, F2 or F3 above disagree, this phase wins. Everything not named here stays as it is: counts by peeking, the actions of F4, read-only mode, the MCP server.

### N1 Top navigation bar

- One bar replaces the header, from left to right: logo, product name, **Queues (n)**, **Topics (n)**; on the right the connection badge and the Settings button. There is no Home button.
- Logo and product name link to `/`. `/` and `/queues` show the same page, so Queues is marked current there.
- No breadcrumbs: on a queue explorer the bar's Queues leads back, on a topic page its Topics. A subscription explorer has one small link to its topic ("Topic {topic}") above the heading, because the bar cannot reach the topic.
- Queues and Topics are links to `/queues` and `/topics`, not tabs. The one that matches the current page is marked as current, also on the pages below it (`/queues/{queue}` marks Queues; `/topics/{topic}` and a subscription mark Topics).
- The numbers are the entity counts from the admin API, read once when the app opens and again on every Refresh and auto-refresh of a list page. While they are unknown, or when the emulator cannot be reached, the labels read "Queues" and "Topics" without a number.
- The bar is one row, no taller than the current header, and stays one row at 1024 px width.

### N2 Pages and URLs

| URL | Shows |
|---|---|
| `/`, `/queues` | Queues list |
| `/topics` | Topics list |
| `/topics/{topic}` | Subscriptions of the topic (unchanged) |
| `/queues/{queue}` | Explorer, Messages tab |
| `/queues/{queue}/dead-letter` | Explorer, Dead-letter tab |
| `/topics/{topic}/subscriptions/{subscription}` | Explorer, Messages tab |
| `/topics/{topic}/subscriptions/{subscription}/dead-letter` | Explorer, Dead-letter tab |

- Query parameters: `filter` on the two list pages (the name filter) and `message` on the explorer (sequence number of the open message, on the tab the path names).
- The URL follows what the user does: switching the tab, opening or closing a message and typing a filter update the address without reloading the page. Tab changes add a history entry, so Back returns to the previous tab; filter typing and message selection replace the current entry.
- Opening a URL restores the view: the tab, the filter, and the message. A `message` that is no longer in that sub-queue shows the tab with the note "Message {n} is no longer here", not an error page.
- Every link in the app is a real link (`<a href>`): it opens in a new tab with Ctrl/Cmd-click or the middle button.
- Every URL from before phase 9 (release 1.0.0 and phase 8) keeps working. Entity names in paths are escaped as today.
- Not in the URL: sort order, page size, peek position, the state of dialogs.

### N3 Count links

- Queues list: Total and Active link to the queue's Messages tab, Dead-letter to its Dead-letter tab, Scheduled to its Messages tab (scheduled messages are listed there).
- Topic page: the same for the Total, Active and Dead-letter of a subscription.
- A count of 0 is plain text, not a link. A capped count (`1000+`) is a link.
- The link's accessible name says where it goes, for example "3 dead letters of orders".

### N4 Compact list pages

- No page heading on the two list pages: the bar already says where the user is. The browser title stays ("Queues", "Topics").
- One toolbar row directly above the grid: name filter, Refresh, auto-refresh toggle, and the namespace name as secondary text at the end of the row (left out when it cannot be read).
- The Queues/Topics tab strip is gone (N1 replaces it).
- At 1440x900 the first queue row starts at most 120 px below the top of the window (today: about 300 px).
- The grid's column header stays visible while the list scrolls.
- Row height is unchanged in this phase; a density setting is out of scope.

### N5 Settings

- The Settings button in the bar opens a panel with two settings:
  - **Theme**: System (default), Light, Dark. System follows the operating system, as the app does today.
  - **Time**: Local (default) or UTC. It applies to every time the UI shows; the other form stays in the hover text. Local means the time zone of the browser, not of the machine or container the explorer runs in.
- No page-size setting (maintainer's decision after the browser check): every explorer grid starts at 25. Changing its Page size selector peeks from the start with the new size at once, as "Peek from start" does. A value stored as `explorer.page-size` by an earlier build is not read and left alone.
- A change applies at once, without a reload, and is stored in the browser (local storage, key prefix `explorer.`). Fluent UI also keeps its own copy of the theme under `fluentui-blazor:theme-settings` and restores it when the app starts. Nothing is stored on the server, and the settings are per browser.
- The stored theme is applied before the first paint, so a dark-theme user does not see a light flash on load. The same holds for the System theme on a dark system. Until Fluent's script has defined its elements and set its colours, the prerendered page is hidden, because it would show unstyled (white, every section open). A placeholder shows in its place on the theme's background: grey bars in the page's rough shape with a shimmer, the same on every page, hidden from screen readers, still under reduced motion, and shown only after 150 ms so a fast load does not flicker (maintainer's request). The page shows after three seconds at the latest, also when that script does not load.
- Unknown or damaged stored values fall back to the defaults.

### N6 Copy the message body

- A Copy button next to the body in the detail panel copies the whole body, also when the display is truncated.
- What is copied: the pretty-printed JSON when the body is JSON, the text when it is text, the base64 of the bytes when it is not valid UTF-8 (the button then reads "Copy as base64").
- The button confirms with "Copied" for about two seconds. When the browser refuses (the clipboard needs `localhost` or HTTPS), it says "Copy is not available on this address" and nothing else happens.
- The body never goes into a log line or an exception message on the way (existing rule).

### Tech stack and structure

- No new package. Fluent UI Blazor 5.1.0 stays; the plan checks its current documentation for the navigation, theme and panel components before choosing them.
- JavaScript stays minimal: one small module for local storage, the theme before first paint, the browser's time zone and the clipboard. No JavaScript framework, no build step.
- New: `Components/Pages/Queues.razor` and `Topics.razor` (from `Namespace.razor`), `Components/Layout/NavBar.razor`, `Components/Layout/SettingsPanel.razor`, a scoped `UiSettings` service, and a scoped entity-count state that the bar and the list pages share so the lists are read once, not twice.

### Testing strategy

- bUnit: the bar (labels with and without counts, current marker per route), count cells (link, target, plain 0), the list toolbar, the settings panel (defaults, change, damaged stored value), the copy button (three body kinds, refusal), time rendering in Local and UTC.
- Integration (WebApplicationFactory): every route in the N2 table answers 200, and the URLs from before phase 9 too.
- Explorer tests: the tab comes from the path, `message` opens the detail, a missing message shows the note, tab changes navigate.
- Manual, in a browser: Back and Forward across tabs, open in a new tab, no theme flash, the 120 px measure at 1440x900, the bar at 1024 px. Recorded in the plan like the earlier browser checks.
- README screenshots are retaken in light and dark (a `-dark.png` copy of each, shown through `<picture>`), 1440x900, sample entities and invented data only.

### Boundaries (additions)

- Always: a new view state that a user would want to share goes into the URL, not only into component state.
- Ask first: adding a JavaScript dependency or a build step; a setting that would be stored on the server.
- Never: message content in the URL (only names and sequence numbers), and no setting that changes what the server does for other users.

### Success criteria

- From the queues list, one click on a dead-letter count shows that queue's dead letters.
- A copied URL of a dead-letter tab with an open message shows the same tab and message in a new browser tab.
- With 41 queues at 1440x900, at least five more rows are visible without scrolling than before phase 9.
- Theme and time survive a reload and a restart of the explorer.
- All tests, the format check and the code inspection pass; the README shows the new screens.

### Decisions

| Question | Decision |
|---|---|
| Home | `/` is the Queues list; no separate overview page and no Home button: logo and name link to `/` |
| Settings in this phase | Theme and time display; no page-size setting (removed after the browser check) and no density setting |
| Tab and message in the URL | Tab in the path, message as `?message={sequenceNumber}` |
| Scheduled count | Links to the Messages tab; no separate Scheduled tab |
| Release | 1.1.0, together with phase 8 (the MCP server): new routes and settings, nothing removed |

### Open questions for the plan

- Which Fluent UI Blazor 5 components fit the bar and the settings panel, and how the theme is switched at run time in version 5 (check the documentation, then a short spike).
- Whether the explorer can change the tab path without re-creating the page component and losing the loaded grid (spike; the fallback is to reload the grid on a tab change).

## Phase 10: Dead-letter action

Status: built in tasks 49 to 53 of `tasks/plan.md` (outcomes recorded there); released in 1.2.0 (2026-12-12). Issue #21.

### Objective

Let a developer, and an agent through the MCP server, move messages to the dead-letter queue with a reason they choose, so that dead-letter handling and the re-send can be tested without a hand-written client and without waiting for a message to expire on `orders-expiring`.

User stories:
- As a developer, I send a test message, select it on the Messages tab and dead-letter it with a reason and description, and see it on the Dead-letter tab.
- As an agent, I dead-letter a message that I select by message ID, sequence number or a field of its JSON body, to set up a case for the developer's dead-letter handling.
- As a developer, I am told when a message cannot be dead-lettered because others are in front of it, and nothing changes then.

Out of scope for this phase:
- Dead-lettering a message from the middle of a queue. The messages in front would have to be received and put back, which raises their delivery counts and can make the broker dead-letter them. It can be added later without a breaking change: the same button and tool would then accept what they refuse now.
- Scheduled and deferred messages, and session-enabled entities (no session-aware receive, as before).

Everything not named here stays as it is: peek, send, re-send, purge, counts, read-only mode.

### D1 The front-of-queue rule

Service Bus cannot receive one chosen active message; a receive hands out the next ones. Therefore:

- The action applies to a queue or a subscription, on its active sub-queue. From a subscription the message goes to that subscription's dead-letter queue; other subscriptions keep their copies.
- **The selected messages must be the first receivable messages of the entity.** Receivable means state Active; scheduled and deferred messages are skipped when the front is determined, because a receive skips them too. With N messages selected, they must be exactly the first N receivable ones.
- The service checks this by peeking, before anything is received. When the selection is not the front, it refuses with `WriteRefusal.NotAtFront`; the text gives the number of receivable messages in front that were not selected and says what to do (select them too, or receive or purge them first). When a selected message is scheduled or deferred, it refuses with `WriteRefusal.NotReceivable`, naming the sequence number and the state. Neither text contains message content.
- A selected message that is no longer in the queue at the check is reported as not found; the others must still be the front.
- The rule is enforced in `IMessageService`. The UI and the tool do not check it themselves.

### D2 The pass

- After the check the service receives as many messages as were selected, in batches of at most 100, and calls the broker's dead-letter operation on each selected one with the reason and description.
- The queue can change between the check and the receive, for example when a consumer of the developer's application takes a message in that moment. A received message that was not selected is put back at once and listed in the result as released; on Azure Service Bus that raises its delivery count by one, and a message at its last allowed delivery is then dead-lettered by the broker. This is the only way the action touches an unselected message.
- A selected message that the receive does not return is reported as not found when a peek at its sequence number no longer finds it, and as not processed otherwise.
- An empty receive while a peek still finds a selected message is retried (the emulator lags after heavy work), up to the stall limit purge and re-send use.
- Cancellation (leaving the page, a client that disconnects) is honoured before a batch is received. A received batch is finished on its own timeout, so no message is left locked.
- When the dead-letter call fails for a message (for example its lock was lost), the outcome is failed, the message is put back and stays active, and the rest of its batch is still handled. The outcome's text names the failure reason or the exception type, never the exception's text, which could repeat the dead-letter reason. After a timeout the text says that the outcome is not known. After a batch in which a message was put back (a failed one, or one that was not selected), no further batch is received: a message put back is at the front again and would be received once more, raising its delivery count each time. The selected messages not yet received are then not processed. An error of the receive itself stops the pass and keeps the outcomes, like re-send.
- Outcomes per selected message: dead-lettered, not found, failed (with the reason), not processed (with the reason).
- When the entity forwards its dead-lettered messages (`ForwardDeadLetteredMessagesTo`), the result names the target, because the messages will not be in the entity's own dead-letter queue.
- The re-send pass is not changed by this phase.

### D3 Reason and description

- Reason: required, 1 to 4096 characters, not only white space. Default `DeadLetteredByExplorer`, one constant used by the UI and the tool.
- Description: optional, at most 4096 characters.
- 4096 is the limit of the Service Bus SDK for both (`Constants.MaxDeadLetterReasonLength`), so the explorer accepts what any client can send and refuses the rest with its own text.
- Checked in `WriteGuard` before the broker is called; a violation is `WriteRefusal.InvalidDeadLetterReason`, and the text names which of the two and the limit, not the value.
- Both are message content: they are never written to a log line or an exception message, at any level.
- They are shown where dead letters already show them: the detail panel and `peek_messages`.

### D4 UI

- The Messages tab shows the checkbox column the Dead-letter tab has. Rows that are scheduled or deferred have no checkbox. The selection survives paging.
- A **Dead-letter** button next to Purge, enabled when at least one message is checked.
- The confirmation names the entity and the number of messages, has the fields Reason (filled with the default, marked with a red star as required) and Description, and says in one line that only the messages at the front of the queue can be dead-lettered. When the entity forwards dead-lettered messages it names the target. An invalid reason or description is shown under the fields as it is typed, and Confirm stays disabled.
- A refusal by the service is shown with its text, and the selection is kept.
- After the action: the list of outcomes (as after a re-send), both grids peek from the start, the counts are read again.
- Hidden in read-only mode. On a session-enabled entity there are no checkboxes and the button is disabled, with the tooltip purge and re-send use.

### D5 MCP tool `dead_letter_message`

| Tool | Annotations | Purpose |
|---|---|---|
| `dead_letter_message` | changes state, not destructive, not idempotent, closed world | Moves selected messages at the front of a queue or subscription to its dead-letter queue, with a reason and description |

- Parameters: the entity (`queue`, or `topic` with `subscription`); exactly one selector, which is `messageId`, `sequenceNumber`, or `bodyField` with `bodyValue` (the selectors of `resend_dead_letter`, applied to the active sub-queue); `allMatches` (default false); `reason` (default `DeadLetteredByExplorer`); `description` (default none). Every parameter is optional with a default and validated by the tool, naming the offending argument.
- Matches are found by peeking, which locks nothing. Then the rules of D1 to D3 apply through the same service method the UI calls.
- Result fields, always present: `entity`; `deadLettered` (the number moved); `notFound` (true when nothing matched); `scanned` (messages examined); `matches` (the matching sequence numbers); `forwardedTo` (the forwarding target, or null); `released` (sequence numbers of unselected messages that were received and put back; normally empty); `note`; `outcomes`, each with `sequenceNumber`, `status` (`deadLettered`, `notFound`, `failed`, `notProcessed`), `messageId` and `error`. The status names are mapped explicitly, so renaming an enum member cannot change them.
- No match: `deadLettered` 0, `notFound` true and `scanned`. Several matches without `allMatches`: nothing changes, `matches` lists them and `note` says how to go on.
- Matches that are not at the front, a scheduled or deferred match, a session-enabled entity and an invalid reason or description are tool results with `isError` true and the service's text.
- Not destructive, because a re-send brings the message back; the description says that from a subscription a re-send goes to the topic.
- Absent in read-only mode, like the other write tools: a client then sees two tools. With writes on it sees six. The descriptions of `list_entities` and `peek_messages` name it among the write tools.
- Adding the tool does not rename or remove anything; `resend_dead_letter` keeps its parameters, result fields and behaviour. The selector type the two tools share is renamed in the code only.

### Project structure additions

```
src/ServiceBusEmulatorExplorer/
├── Services/MessageSelector.cs          # was DeadLetterSelector; selects on either sub-queue
├── Services/MessageService.DeadLetter.cs  # the dead-letter pass, a part of MessageService
├── Mcp/Models/DeadLetterToolResult.cs   # result of dead_letter_message
tests/ServiceBusEmulatorExplorer.IntegrationTests/
├── Messages/DeadLetterActionTests.cs
├── Mcp/DeadLetterMessageTests.cs
```

`WriteTools.cs` gains the tool; `IMessageService`, `MessageService`, `WriteGuard` and `Models/WriteResults.cs` gain the action and its result.

### Testing strategy

| Level | What |
|---|---|
| Unit | `WriteGuard`: reason missing, white space, at and over the cap; description at and over the cap; read-only. Tool arguments: each selector, none, two at once. The tool's four hints. Status names |
| Component (bUnit) | Checkboxes on the Messages tab, none on scheduled and deferred rows; the button's enabled state; the dialog's fields, default and validation; a refusal shown with the selection kept; outcomes; hidden in read-only mode; not offered on a session entity |
| Integration | Against the emulator. The fixture is at the emulator's limit of 50 queues and topics, so the service's and the tool's tests share one queue, `dead-letter-action`, which every test empties first; the tool's subscription case uses `mcp-write-topic` |

Integration cases that must exist:
- The only message of a queue is dead-lettered; a peek of the dead-letter queue shows the reason and description.
- Of five messages the first two are dead-lettered; the other three stay active with delivery count 0.
- A selection that is not the front is refused, and no message changed state or delivery count.
- A scheduled message in front of the selection is skipped; a selected scheduled message is refused.
- A selected message that another receiver completed first is reported as not found.
- A reason and a description of 4096 characters each round-trip unchanged.
- From a subscription: only that subscription's copy is dead-lettered (through the tool).
- Refused on a session-enabled queue and in read-only mode.

Cases the emulator does not produce on demand are unit tests with a substituted client: a message received in the race and put back, a refusing broker, forwarded dead letters, cancellation.
- `dead_letter_message` by message ID, by sequence number and by body field; no match; several matches with and without `allMatches`; not at the front as an error result; the result matches its output schema in every case.
- The tool list has six tools, two in read-only mode.
- A log-capturing test at Trace: no reason, description, selector value or body in any line, for the service and for the tool.
- The existing re-send tests pass unchanged.

The container check (`scripts/check-mcp-endpoint.sh`) expects six tools.

### Boundaries (additions)

Always:
- Enforce the front-of-queue rule in the service, before anything is received.
- Keep the UI and the tool on the same service method and the same `WriteGuard`.

Ask first:
- Dead-lettering from the middle of a queue, or any other change that receives messages that were not selected.

Never:
- Receive more messages than were selected.
- Put a reason, a description or a selector value into a log line or an exception message.

### Success criteria

1. A message sent to `orders` from the UI, selected and confirmed, is on the Dead-letter tab with the given reason and description, and re-send brings it back.
2. With two messages on a queue, selecting only the second is refused with the explanation, and both are unchanged.
3. An agent dead-letters a message it selects by a body field and then finds it with `peek_messages` on the dead-letter sub-queue.
4. With `EXPLORER_READONLY=true` there is no control and no tool, and the service call is refused. On `orders-sessions` the action is not offered and the service refuses it.
5. No log line contains a reason, description or body, and every test, the format check and the code inspection pass.
6. README, `docs/mcp-server.md` and the project page describe the action and its rule.

### Decisions

| Topic | Decision |
|---|---|
| Which messages | Only those at the front of the queue or subscription; anything else is refused before a receive |
| Where | UI and MCP tool, one service method |
| Reason and description | Editable; default reason `DeadLetteredByExplorer`; at most 4096 characters each, the SDK's limit |
| Unselected message received in a race | Put back at once and reported as released |
| Cancellation | Before a batch; a received batch is finished |
| Tool hints | Changes state, not destructive, not idempotent, closed world |
| Re-send code | Unchanged |

### Open questions for the plan

None.

## Phase 11: Receive mode

Status: built in tasks 54 to 60 of `tasks/plan.md` (outcomes recorded there); released in 1.2.0 (2026-12-12). Issue #29.

### Objective

Give the explorer the Receive Mode of the Azure portal's Service Bus Explorer: a developer receives the next messages of a queue or subscription, under a lock or by removing them, and then settles the locked ones by hand. It lets them consume single messages, see what a consumer would get next, and test how their application behaves when a message is locked, abandoned or gone, without a hand-written client.

User stories:
- As a developer, I switch the explorer to Receive mode, receive the next message under a lock, read it, and complete it, abandon it or dead-letter it.
- As a developer, I receive and delete the next N messages to take them off a queue without purging it.
- As a developer, I see until when each received message is locked, and I am told when a lock expired before I acted.
- As a developer, I leave the page or switch back to Peek mode and the messages I did not settle are available again at once.

Out of scope for this phase:
- Defer. A deferred message can only be received by its sequence number, and deferred-message retrieval stays out of scope, so the explorer would create messages it cannot receive again.
- Lock renewal. A lock lasts the entity's lock duration (1 minute on the sample entities, at most 5 minutes) and is not extended.
- Choosing which messages are received. Service Bus hands out the next ones; a receive cannot name a message.
- Session-enabled entities, scheduled and deferred messages (no session-aware receive, as before).
- Re-sending a received message, and export.
- An MCP tool. A lock held between two tool calls would need state on the server per client; agents keep `peek_messages`, `purge` and `dead_letter_message`.

Everything not named here stays as it is. Peek mode is the explorer as it is today and stays the default.

### R1 The mode switch

- The explorer toolbar gets a switch with two values: **Peek mode** (default) and **Receive mode**. It is the same select component as a grid's Page size selector, without a visible label; "Mode" is its accessible name (maintainer's decisions after the browser check). It applies to the tab that is open, Messages or Dead-letter, so dead letters can be received too. In Receive mode neither tab shows a peeked list: the open tab shows what the page received, and the other tab is empty until it is opened.
- Not rendered in read-only mode. On a session-enabled entity Receive mode is disabled, with the tooltip purge and re-send use.
- The mode is not in the URL and is not stored: opening a link never receives anything. In Receive mode an open message does not set `?message=`, because the link could not restore it.
- In Receive mode the grid shows only the messages this page received, not a peek. The actions of Peek mode (Purge, Re-send, the front-of-queue Dead-letter, Peek from start, paging) are not shown; Send and Refresh of the counts stay.
- Switching back to Peek mode, switching the tab, opening another entity and leaving the page end the receive (R4). Switching away while locked messages are held needs no confirmation: nothing is lost.

### R2 Receiving

- **Receive messages** opens a side panel at the right edge of the page, not a modal dialog: the page behind it is not dimmed, and the panel closes by its Close button, its cross, or a receive (maintainer's decision after the browser check). It has:
  - Receive mode: **PeekLock** (default) or **ReceiveAndDelete**. The panel opens on PeekLock every time, also after a ReceiveAndDelete; only the number of messages and the max wait are remembered (confirmed by the maintainer).
  - Number of messages: 1 to 100, default 1.
  - Max wait: 1 to 60 seconds, default 10.
- The panel says, for PeekLock, that the messages are locked for the entity's lock duration (the value is shown) and that every receive counts as a delivery: a message received as often as the entity's max delivery count without being completed is dead-lettered by the broker. The emulator counts as Azure does (measured in task 55): the received message shows the count including this delivery, a peek shows it once the message was abandoned or its lock ran out. For ReceiveAndDelete it says that the messages are removed from the entity and exist only on this page afterwards, and the Receive button reads "Receive and delete".
- The receive returns what arrived within the wait: possibly fewer messages than asked for, or none. None is not an error: the page says "No messages received within {n} s".
- Invalid values are shown under the fields as they are typed and Receive stays disabled. The service checks the same limits in `WriteGuard`.
- Receiving again keeps the locked messages already held and adds the new ones; rows that were settled or whose lock expired are cleared, and so are the Removed rows of a ReceiveAndDelete (the panel says so when there are any). A row whose action failed is kept while its lock time has not passed, so that leaving still releases it. At most 100 locked messages are held, and the number field is capped accordingly.
- A receive that is cancelled (the user leaves while it waits) releases what it had already received.
- ReceiveAndDelete is destructive and is the only confirmation in this phase: the panel's own button, with its text, is that confirmation; there is no second dialog.

### R3 Received messages and their actions

- Grid columns as in Peek mode, plus **Status** and, for PeekLock, **Locked until** (shown through the time setting). Status is one of: Locked, Completed, Abandoned, Dead-lettered, Lock expired, Removed (ReceiveAndDelete), Failed.
- A row opens the detail panel with the body and properties of the received message itself, so it also works after the message was removed. Copy works as in Peek mode.
- Rows with status Locked have a checkbox. Actions on the selection:
  - **Complete**: removes the messages.
  - **Abandon**: releases the locks; the messages are available again at once.
  - **Dead-letter**: the dialog of phase 10 (reason with its default, description, the limits of D3, the forwarding target when there is one), without the front-of-queue line: a locked message can be dead-lettered wherever it stands. Not offered on the Dead-letter tab.
- Each action reports one outcome per message and updates the row's status; the counts are read again. When the broker reports the lock as lost, the row becomes Lock expired and the text says the message is back on the entity; nothing else in the selection is affected. The emulator reports a lost lock for Complete and Dead-letter but accepts an Abandon after the lock ran out; that is reported as abandoned.
- A lock that runs out while the page is idle turns the row to Lock expired and removes its checkbox without a call to the broker. The time is taken from the message's `LockedUntil`.
- No action is retried. After a timeout the row is Failed and the text says that the outcome is not known.

### R4 Holding and releasing locks

- A receive in PeekLock keeps its `ServiceBusReceiver` open, over the single AMQP connection, until every message it holds is settled or released. This is the one exception to "receivers are created per operation and disposed afterwards" in F4; it adds an AMQP link, not a connection.
- The held messages belong to the explorer page that received them. Another browser tab, another user and the MCP server do not see them as held; to them they are locked messages that a receive skips and a peek still shows.
- Ending the receive (R1), and disposing the page for any reason, abandons every message still locked and closes the receiver. This runs on its own timeout, not on the caller's cancellation, so leaving the page does not leave messages locked. If it fails, the locks expire on their own after the lock duration.
- When the browser disappears without leaving the page (closed laptop, lost network), the release happens when Blazor disposes the circuit; until then the locks expire by themselves. When the explorer process stops, the locks expire by themselves.
- Peek-based counts do not change while messages are held: a locked message is still an active message.
- Effect on the developer's application: a held message is not delivered to its consumers until it is settled, released or its lock expires. The panel says so in one line.

### R5 Service

- `IMessageService` gains one method that receives and returns a handle (`IReceivedBatch`, `IAsyncDisposable`): the received messages as models, and Complete, Abandon and Dead-letter by sequence number. Receiving again goes through the handle, over the same receiver. Disposing the handle releases what is still locked. ReceiveAndDelete returns a handle with nothing to settle.
- Every call passes `WriteGuard`: refused in read-only mode, on a session-enabled entity, and for a count, wait, reason or description outside the limits. New refusals name the argument and the limit, never a value.
- The page holds the handle and disposes it; no state lives in a singleton, and nothing about a receive is stored on the server beyond the page's lifetime.
- Logs: entity, sub-queue, receive mode, numbers and outcome. No body, property value, reason or description, at any level.

### Project structure additions

```
src/ServiceBusEmulatorExplorer/
├── Services/IReceivedBatch.cs              # handle over the held messages
├── Services/MessageService.Receive.cs      # the receive and the handle, a part of MessageService
├── Models/ReceiveResults.cs                # received message, status, outcomes, receive options
├── Components/Shared/ReceiveView.razor     # Receive mode of a tab; owns the handle
├── Components/Shared/ReceivePanel.razor    # side panel: mode, number, wait
├── Components/Shared/ReceivedGrid.razor    # received rows with status and lock time
tests/ServiceBusEmulatorExplorer.IntegrationTests/
├── Messages/ReceiveModeTests.cs
tests/ServiceBusEmulatorExplorer.UnitTests/
├── ReceivedMessages.cs                     # test rows and a substituted handle
├── Services/ReceivedBatchTests.cs
├── Shared/ReceiveViewTests.cs
├── Pages/ExplorerReceiveModeTests.cs
```

`Explorer.razor` gains the switch and the Receive mode view; `IMessageService`, `WriteGuard` and `MessageDetailPanel` are extended. No new package and no new configuration key.

### Testing strategy

| Level | What |
|---|---|
| Unit | `WriteGuard`: count and wait at and outside the limits, read-only, session entity. The handle with a substituted client: lock lost on complete, abandon and dead-letter; a timeout; dispose abandons only what is still locked and closes the receiver; dispose after a failed abandon does not throw; cancellation during the receive releases what arrived |
| Component (bUnit) | The switch (default Peek, absent in read-only mode, disabled on a session entity); the panel's defaults, texts and validation; the grid's statuses and checkboxes; each action's outcome; a row turning to Lock expired; the handle disposed on mode switch, tab switch and page dispose; Peek-mode actions absent in Receive mode; the URL unchanged |
| Integration | Against the emulator, on an entity the fixture already has (it is at the limit of 50 queues and topics), emptied by every test first |

Integration cases that must exist:
- PeekLock, then Complete: the message is gone, and the others are untouched.
- PeekLock, then Abandon: the message can be received again at once, with its delivery count raised as the emulator does it (the test records the value).
- PeekLock, then Dead-letter: a peek of the dead-letter queue shows the reason and description.
- PeekLock, then dispose: a second receive right after gets the same message.
- A message held by one handle is not returned by a second receive, and is still peeked and counted.
- ReceiveAndDelete removes exactly the messages it returned.
- Receive on an empty queue returns nothing after the wait, without an error.
- Receive from the dead-letter sub-queue, then Complete.
- Refused on a session-enabled queue and in read-only mode.
- A log-capturing test at Trace: no body, property value, reason or description in any line.

The existing tests pass unchanged, and the MCP tool list stays at six tools.

### Boundaries (additions)

Always:
- Release every held lock when the page that holds it goes away, on a timeout of its own.
- Keep Peek mode the default, and keep a receive behind an explicit click: no link, reload or auto-refresh receives.

Ask first:
- Lock renewal, Defer, or holding locks anywhere but in the page (a server-side store, an MCP tool).
- Raising the cap of 100 held messages.

Never:
- Receive on page load or as a side effect of another action.
- Open a second AMQP connection for a receive.
- Put a body, property value, reason or description of a received message into a log line or an exception message.

### Success criteria

1. On `orders`, a sent message is received in PeekLock, shows Locked with its lock time, and Complete removes it; the Messages count drops by one.
2. A received message that is abandoned, or left behind by switching to Peek mode, is in the peeked list again at once.
3. A received message that is dead-lettered with a reason is on the Dead-letter tab with that reason.
4. ReceiveAndDelete with number 3 on a queue of 5 leaves 2, and the 3 can still be read on the page.
5. A lock left to run out shows Lock expired, and the message is active again.
6. With `EXPLORER_READONLY=true` the switch is not rendered and the service refuses a receive. On `orders-sessions` Receive mode is disabled and the service refuses it.
7. No log line contains message content, and every test, the format check and the code inspection pass.
8. README and the project page describe Receive mode, its effect on delivery counts and on consumers; the screenshots show it in light and dark.

### Decisions

| Topic | Decision |
|---|---|
| Default | Peek mode; Receive mode is chosen per visit and never stored or linked |
| Receive modes | PeekLock (default) and ReceiveAndDelete |
| Actions on locked messages | Complete, Abandon, Dead-letter; no Defer |
| Locks | Held by the page over one open receiver; not renewed; abandoned when the page lets go |
| Number and wait | 1 to 100 messages, default 1; wait 1 to 60 seconds, default 10 |
| Peek-mode actions in Receive mode | Not shown, so a purge or a re-send never meets the page's own locks |
| Confirmation | None for PeekLock; for ReceiveAndDelete the panel's button and text |
| MCP | No tool in this phase |
| Release | A feature: next minor version |

### Open questions for the plan

None. The five questions this section had are answered in `plan.md`, "Outcomes (task 55)".

## Open Questions

None.
