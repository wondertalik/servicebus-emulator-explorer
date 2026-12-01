# Spec: servicebus-emulator-explorer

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
- As a developer, I add the image to my compose file, set a few environment variables and it works; compose shows the container healthy.
- As a team sharing an emulator, we set `EXPLORER_READONLY=true` so nobody sends, moves or deletes messages by accident.

### Out of scope (v0.1)
- An MCP server for AI agents; planned for 0.2.0, see "Planned for 0.2.0: MCP server".

- Metrics and charts (the emulator produces no Azure Monitor metrics).
- Creating, editing or deleting entities.
- Real Azure namespaces, Entra ID or any authentication.
- Sessions-aware receive, scheduled-message cancellation, deferred-message retrieval.
- Export of messages to files.

## Tech Stack

| Area | Choice |
|---|---|
| Runtime | .NET 11, SDK pinned in `global.json` to `11.0.100` (`rollForward: latestFeature`) |
| UI | Blazor Web App, interactive server render mode |
| Components | `Microsoft.FluentUI.AspNetCore.Components` 5.1.0 + `.Icons` 5.1.0 |
| Service Bus | `Azure.Messaging.ServiceBus` 7.21.0: `ServiceBusAdministrationClient` on the emulator HTTP port, `ServiceBusClient` on AMQP |
| Health | ASP.NET Core health checks (`Microsoft.Extensions.Diagnostics.HealthChecks`) |
| Tests | xUnit v3 4.0.3 (latest stable) on Microsoft.Testing.Platform; no `xunit.runner.visualstudio` or `Microsoft.NET.Test.Sdk`, Shouldly 4.3.0, NSubstitute 6.2.0, Bogus 35.6.5, bUnit 2.15.2, `Microsoft.AspNetCore.Mvc.Testing` 11.0.0, `Testcontainers.ServiceBus` 4.17.0 |
| Formatting | `JetBrains.ReSharper.GlobalTools` 2026.3.0.2 as a local tool in `.config/dotnet-tools.json`; the maintainer's existing `.editorconfig` rules; `scripts/format-csharp.sh` with generic examples. Verified in task 2: it formats `net11.0` projects, both `.cs` and `.razor` (markup and `@code`); it does not touch `.csproj`. The CI check covers `.cs` and `.razor`. |
| Packages | Central Package Management (`Directory.Packages.props`), `packages.lock.json` per project, locked restore in CI |
| Container | Multi-stage `Dockerfile`, runtime on `mcr.microsoft.com/dotnet/aspnet:11.0.0-resolute-chiseled`, build on `mcr.microsoft.com/dotnet/sdk:11.0.100-resolute` (picked in task 12), non-root, linux/amd64 + linux/arm64 |
| CI/CD | GitHub Actions; release-please (manifest starts at `0.0.0`) creates the release, and a job in the same workflow, gated on `release_created`, builds and pushes the image to GHCR. A separate tag-triggered workflow would not run because tags created with `GITHUB_TOKEN` do not trigger workflows. Dependabot for nuget, docker and github-actions |

## Configuration

Nothing is hardcoded. Every setting has a key in `appsettings.json`, and can be overridden per environment.

| Setting (`appsettings.json`) | Environment variable | Default | Purpose |
|---|---|---|---|
| `Emulator:Host` | `EMULATOR_HOST` | `localhost` | Emulator hostname (`servicebus-emulator` inside compose) |
| `Emulator:AmqpPort` | `EMULATOR_AMQP_PORT` | `5672` | Data plane: peek, send, receive |
| `Emulator:HttpPort` | `EMULATOR_HTTP_PORT` | `5300` | Admin API and the emulator's `/health`. Same variable name the emulator uses for this port. |
| `Explorer:HttpPort` | `EXPLORER_HTTP_PORT` | `8080` | Port the explorer listens on |
| `Explorer:ReadOnly` | `EXPLORER_READONLY` | `false` | Hides send, re-send and purge |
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
- A header with the product name, which links to `/`, and the connection badge. No sidebar; the content uses the full width.
- In every grid the name column takes the remaining width and wraps a long name; numeric columns have fixed widths. The full name is also in the cell's title.

### F1 Queues and topics page (`/`)
- Heading and page title "Queues and topics"; the emulator's namespace name (admin API) as small secondary text below it, left out when it cannot be read. Breadcrumbs on the other pages link back as "Queues and topics".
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
- Tabs: Messages (count), Dead-letter (count).
- Peek from start, Peek next, Peek from sequence number. Page size selectable (10, 25, 50, 100; default 25).
- Grid: sequence number, message ID, enqueued time (local and UTC on hover), delivery count, state, body size, subject.
- Detail panel for the selected message: body (pretty-printed when valid JSON, raw text otherwise, hex preview when not valid UTF-8; display truncated at 64 KB with a "show all" toggle), system properties, application properties, dead-letter reason, description and source.
- A message without its own time to live shows that the entity's default applies, with that default and the expiry it gives (read from the admin API); never "Never" for a message the entity will expire.
- Peek never changes message state or delivery count.

### F4 Actions (hidden when `EXPLORER_READONLY=true`)
- **Write guard**: every write method in `IMessageService` passes one guard first. It refuses with a typed `WriteRefusedException` (reason `ReadOnly`, `SessionEntity`, `SessionIdRequired`, `TooLarge`, `InvalidTimeToLive` or `InvalidJson`) before the broker is called. The UI hides the controls in read-only mode and disables them on session entities, but the service refusal is what tests prove.
- **Send**: target queue or topic (from a subscription's explorer: its topic); body, content type (default `application/json`), subject, message ID (optional), correlation ID, session ID (required on a session-enabled queue), application properties as key/value rows, optional time to live and optional scheduled enqueue time (UTC).
  - Refused before sending: more than 256 KB, counted as UTF-8 bytes of the body and the properties; a time to live of 0 or more than 1 hour (the emulator's maximum); a body that is not valid JSON when the content type is JSON (`application/json` or `+json`). A refusal by the broker is shown with its text.
  - A message sent to a topic reaches every subscription whose rules match; the dialog says so.
- **Re-send from dead-letter**: for selected dead-lettered messages, send a copy (body and properties, without the dead-letter reason and description) to the entity, then complete the dead-lettered message. For a subscription the copy goes to its topic, so every matching subscription receives it; the confirmation says so.
  - Service Bus cannot receive a non-deferred message by sequence number. The explorer lock-receives from the dead-letter queue in batches, sends and completes the selected messages, and abandons the others when the pass ends.
  - A message is completed only after its copy was sent; a failed send abandons it and it stays in the dead-letter queue. Nothing is lost.
  - If the copy was sent but completing the original fails (lock lost, connection drop), that message is reported as re-sent with the original kept: it is now on the entity and still in the dead-letter queue. The pass goes on with the next message.
  - Once a message's copy is being sent, its send and completion finish on their own timeout, not the caller's cancellation, so leaving the page cannot leave a duplicate. Cancellation is honoured between messages: the result keeps what already happened and reports the remaining selected messages as not processed (they stay dead-lettered).
  - The pass stops when every selected message was handled, the dead-letter queue was read to the end, or a message comes round again.
  - A selected sequence number that is not in the dead-letter queue is reported as not found; nothing changes for it.
  - Side effect: abandoned messages get their delivery count raised by one on Azure Service Bus. Emulator 2.0.1 does not count abandons in the dead-letter sub-queue (verified in task 22). The confirmation says both.
  - The result lists each selected message as re-sent, re-sent with the original kept (with the reason), failed with the reason, not found, or not processed.
- **Purge**: queue or dead-letter queue. Confirmation naming the entity, the sub-queue and the current peek-based count (with its `+` when capped). Receives and completes in batches of 100, with a 2-second receive wait, until a receive comes back empty; shows the number removed and recounts. Scheduled and deferred messages cannot be received this way and stay. A cancellation (leaving the page) stops it, closes the receiver and reports what was removed so far; messages received but not completed come back when their lock is released.
- **Session-enabled entities**: re-send and purge need a receive, which requires a session there. Both are disabled with a tooltip explaining why, and the service refuses them. Peek works; send works with a session ID.
- All senders and receivers are created per operation over the single `ServiceBusClient` and disposed afterwards.

### F7 Entity properties (task 22a)
- A read-only Properties section on the queue explorer page, the subscription explorer page and the topic page, showing what the admin API reports for that entity:
  - Queue and subscription: status, lock duration, max delivery count, default message time to live, dead-lettering on message expiration, requires session, forward to, forward dead-lettered messages to.
  - Queue and topic: max size (MB), requires duplicate detection, duplicate detection history window.
- Values come from the SDK admin client only, never from the emulator's JSON config file. The section says that it shows what the emulator reports, which can differ from the config file (the duplicate detection window is one known case: configured PT20S, reported PT10M).
- Durations are shown the same way as in the message detail panel (`00:01:00`); empty forward targets show as a dash.
- No editing: the explorer never changes entities.

### F5 Container
- Image runs as non-root and exposes `Explorer:HttpPort` (default 8080).
- `docker inspect` reports `healthy` within 30 s of start next to a running emulator.

### F6 Local stack (docker-compose)
The repository carries its own stack so the project can be checked without any other project running.

- **`docker-compose.yaml`**: SQL Server and the Service Bus emulator only. Used with `dotnet run` or the IDE.
  - The emulator cannot run without SQL Server, so the file always contains both. The emulator gets `SQL_SERVER` (the SQL Server service name) and the same `MSSQL_SA_PASSWORD`.
  - Start order: SQL Server has a healthcheck, and the emulator starts only when it is healthy (`depends_on: condition: service_healthy`). The emulator image 2.0.1 has no shell, curl or wget, so its health is probed by the `emulator-health` busybox sidecar (`wget -q --spider http://servicebus-emulator:${EMULATOR_HTTP_PORT:-5300}/health`, image tag `BUSYBOX_IMAGE_TAG`, default `1.37.0`); the emulator itself has no healthcheck. The explorer in the overlay waits for `emulator-health: condition: service_healthy`.
- **`docker-compose.explorer.yaml`**: overlay that adds the explorer, built from the local `Dockerfile`. Used to check the image, its `HEALTHCHECK` and the environment variables.
- Own compose project name (`servicebus-emulator-explorer`) and no fixed `container_name`, so it never collides with another stack's containers.
- Every host port is a variable with a default: `EMULATOR_AMQP_HOST_PORT` (5672), `EMULATOR_HTTP_HOST_PORT` (5300), `EXPLORER_HOST_PORT` (5400). Another emulator already bound to 5672/5300 on the machine is handled by changing these, not by editing the file.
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
├── global.json                            # SDK 11.0.100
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
│       ├── Services/                      # Admin (entities, counts) and messaging (peek, send, re-send, purge)
│       ├── Models/                        # View models (records)
│       ├── Components/
│       │   ├── Layout/                    # Main layout (header with title link and connection badge)
│       │   ├── Pages/                     # Namespace, Topic, Explorer
│       │   └── Shared/                    # Message grid, detail panel, send dialog, confirm dialog
│       └── wwwroot/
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
│   ├── workflows/ci.yml                   # Format check, build, unit + integration tests, container health job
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
| Container | CI job in v0.1 | Image builds for both platforms; the full compose stack starts with non-default `EXPLORER_HTTP_PORT` and host ports; the explorer reaches `healthy` and answers `/health/ready` with 200 | docker compose + `docker inspect` + curl from the runner |

Conventions:

- Assertions with Shouldly only; mocks with NSubstitute; test data (message bodies, properties, entity names) generated with Bogus, with a fixed seed where a test asserts on the generated values.
- Test names are declarative facts with underscores: `Peek_does_not_change_delivery_count`, `Port_outside_range_fails_startup`.
- Cancellation via injected `ITestContextAccessor` (`_testContextAccessor.Current.CancellationToken`), never the static `TestContext.Current`.
- Integration tests seed their own messages into dedicated entities so tests can run in parallel; one emulator container per test assembly via a collection fixture.
- No coverage percentage gate in v0.1; every acceptance criterion above has at least one test.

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
2. With `EXPLORER_HOST_PORT=5401` and `EXPLORER_HTTP_PORT=9090` the explorer is reachable on `http://localhost:5401` and stays healthy.
3. The queues and topics page lists every entity from `azure-service-bus-emulator-config.json` with counts matching the messages actually in each entity (computed by peeking). A message sent to `orders-expiring` appears on its Dead-letter tab after its TTL; the emulator sweeps periodically, so allow about 40 seconds.
4. After sending 3 messages through the UI and dead-lettering 1 with a test client, counts update on Refresh, the message appears on the Dead-letter tab with its reason, and re-send moves it back.
5. Purge empties a queue and reports the number removed.
6. With `EXPLORER_READONLY=true`, no send, re-send or purge control is rendered and the corresponding service calls are rejected.
7. Stopping the emulator turns `/health/ready` and the UI badge unhealthy within one refresh, while `/health/live` and the container health stay healthy.
8. CI passes on a clean clone: format check, build, unit, integration and container health job.
9. A release-please release publishes `ghcr.io/wondertalik/servicebus-emulator-explorer:{X.Y.Z,X.Y,latest}` for linux/amd64 and linux/arm64.
10. The agent hooks, config guard and their self-tests pass, and no copied file contains company-specific data.

## Maintainer Setup (manual, on GitHub)

These cannot be done from the repository and are needed once. Workflows: `ci.yml` (jobs `build-test`, `container`), `agent-config-check.yml` (job `agent-config-check`), `config-secret-guard.yml` (job `config-secret-guard`), `release-please.yml` (jobs `release-please`, `image`, `image-dry-run`), and `.github/dependabot.yml`.

1. **Create the repository** `wondertalik/servicebus-emulator-explorer` (public) and push `main`.
2. **Workflow permissions**: Settings → Actions → General → Workflow permissions:
   - Keep the default token read-only ("Read repository contents and packages permissions"); every workflow declares what it needs per job.
   - Enable "Allow GitHub Actions to create and approve pull requests". Without it release-please cannot open its PR.
   - If the repository restricts which actions may run, allow `actions/*`, `docker/*` and `googleapis/release-please-action` (all are pinned to commit SHAs).
3. **Protect `main`** with a ruleset or branch protection: require pull requests and these status checks, by job name: `build-test`, `container`, `agent-config-check`, `config-secret-guard`. Renaming a job breaks its required check.
4. **Release PRs and CI**: release-please opens its PR with the workflow's `GITHUB_TOKEN`, and pull requests opened that way do not trigger other workflows, so the required checks never start on it. Close and reopen the release PR (or push an empty commit to its branch) to run them, or merge it through the ruleset's admin bypass; it only changes the changelog, `version.txt` and the manifest.
5. **Dry-run the image** once before the first release: Actions → release-please → Run workflow on `main` (job `image-dry-run` builds linux/amd64 and linux/arm64 without logging in or pushing).
6. **Make the image public** after the first release: the first GHCR push creates the package as private. Package settings → Change visibility → Public. The package is linked to the repository through the `org.opencontainers.image.source` label.
7. **Publish permission**: only the `image` job has `packages: write`, through the workflow's `GITHUB_TOKEN`; no personal token or secret is needed.
8. **Dependabot**: `.github/dependabot.yml` turns on weekly version updates for NuGet, GitHub Actions and the Dockerfile base images. Dependabot alerts and security updates are separate repository settings (Settings → Code security) and are optional.

## Decisions

| Question | Decision |
|---|---|
| Docker `HEALTHCHECK` endpoint | Liveness |
| Auto-refresh interval | `EXPLORER_REFRESH_SECONDS`, default 5 |
| Container-health CI job | Yes, in v0.1 |
| Formatter | ReSharper CLI 2026.3.0.2 with the maintainer's existing `.editorconfig` and `format-csharp.sh` |
| Code inspection | `scripts/inspect-code.sh` in the `build-test` job after the build, severity WARNING and above, `.cs` and `.razor`, no build of its own (`--no-build`; restored references are enough). Findings are fixed at the cause; a suppression comment only for a proven false positive, with the reason next to it. Added after the IDE flagged Razor errors the compiler accepted: a literal `"` before `@Name` in markup text makes ReSharper misparse the element (use `&quot;`), and the formatter then writes `</Tag >` |
| Solution format | `.slnx` |
| Message counts | Computed by peeking, capped at 1000 per sub-queue; the emulator's admin counts are 0 and are not used |
| Read-only mode | Off by default |
| Local stack | `docker-compose.yaml` (emulator + SQL Server) and `docker-compose.explorer.yaml` overlay (explorer from the local Dockerfile) |
| Local configuration | dotnet user-secrets; `appsettings.json` documents every key with its default; environment variables in Docker |
| Image | `ghcr.io/wondertalik/servicebus-emulator-explorer` |
| Listen address | Localhost only outside a container, every interface inside one (detected with `DOTNET_RUNNING_IN_CONTAINER`) |
| Entity properties | Read-only, from the admin API only (not the config file), shown on the queue, subscription and topic pages; the UI says it shows what the emulator reports (task 22a) |
| Test runner | Microsoft.Testing.Platform, set in `global.json` (`"test": { "runner": "Microsoft.Testing.Platform" }`), because xunit.v3 4.x no longer supports VSTest on the .NET 10+ SDK |

## Planned for 0.2.0: MCP server

Not part of v0.1. Recorded so the decisions are not lost; it gets its own plan and tasks after 0.1.0 is released.

**Purpose.** Let an AI coding agent on the developer's machine inspect and replay messages on the local emulator, instead of writing throwaway scripts: see which queue holds a message, read why it was dead-lettered, and send it again after the cause is fixed.

**Decisions.**
- Transport: an HTTP MCP endpoint (`/mcp`) on the running explorer. It reuses `IEntityService`, `IMessageService`, the write guard and the explorer's single AMQP connection. No stdio mode and no second runtime.
- Write tools follow read-only mode: with `EXPLORER_READONLY=true` only the read tools exist. One setting controls the UI and the MCP tools.
- Emulator only, by construction: the app builds its connection strings from host and ports with `UseDevelopmentEmulator=true`; there is no way to pass a connection string.

**Tools.**
| Tool | Kind | Notes |
|---|---|---|
| `list_entities` | read-only | Queues, topics and subscriptions with active and dead-letter counts, computed by peeking and reported as lower bounds (`1000+`) |
| `peek_messages` | read-only | Entity, sub-queue, max count, optional from-sequence-number. Never locks or removes. Body, ids, times, delivery count, properties, dead-letter reason and description |
| `resend_dead_letter` | changes state | Selector: message id, sequence number, or a JSON body field equal to a value. Copy first, original completed only after the send succeeded |
| `send_message` | changes state | Same limits as the UI: 256 KB, time to live at most 1 hour |
| `purge` | destructive | Entity and sub-queue; returns the number removed |

**Behaviour to keep.**
- Tools carry MCP annotations: read-only hint on list and peek, destructive hint on purge.
- Re-send keeps the original message id by default, with an option for a new id, and the result warns when the entity has duplicate detection enabled (a copy with the same id can be dropped silently).
- Messages that were received but not selected are released before the tool returns.
- A selector that matches nothing is a clear "not found" with the number of messages scanned. A selector that matches several re-sends none unless an explicit all-matches flag is set.
- A re-send from a subscription's dead-letter queue goes to the topic and reaches every matching subscription; the tool description says so.
- Body output: parsed JSON when it is JSON, text otherwise, base64 for binary, with a size limit and a "truncated" marker.
- Message bodies are returned to the caller and never written to the server's logs.

**To settle in the 0.2.0 plan.**
- The endpoint changes data without a credential. From source the app listens on localhost only; in a container the published port must not be exposed beyond the developer's machine. Decide between documenting this and an optional token.
- The MCP package for ASP.NET Core and its .NET 11 support (a new dependency: ask first).
- Tests against a real emulator container for every tool, including re-send with duplicate detection on, re-send when the send fails, a selector with no match, and read-only mode.

## Open Questions

None.
