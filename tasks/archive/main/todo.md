# Tasks: servicebus-emulator-explorer v0.1

> **Closed 2026-12-13.** Every phase of this board was released: phases 1–7 in 1.0.0, phases 8 and 9 in 1.1.0, phases 10 and 11 in 1.2.0. The checkboxes still open at that date were ticked when the board was archived; the manual reviews and browser checks among them were not re-checked one by one. Current behaviour is described in [`docs/features/`](../../../docs/features/README.md).

Plan: [`plan.md`](plan.md). Spec: [`spec.md`](spec.md).

Every task is done only when:

- the acceptance criteria and verification below pass,
- `scripts/format-csharp.sh -p "<changed projects>"` leaves no diff (from task 2 on),
- `dotnet build ServiceBusEmulatorExplorer.slnx` has no warnings and all existing tests pass,
- the spec is updated first if the task changed a decision.

Abbreviations: `App` = `src/ServiceBusEmulatorExplorer`, `Unit` = `tests/ServiceBusEmulatorExplorer.UnitTests`, `Integration` = `tests/ServiceBusEmulatorExplorer.IntegrationTests`.

---

## Phase 1: Foundation

- [x] **Task 1: Root build files and an empty app that builds**
  - Acceptance:
    - `global.json` pins SDK 11.0.100; `Directory.Build.props` sets `net11.0`, nullable, implicit usings, warnings as errors, locked restore; `Directory.Packages.props` enables central versions.
    - `ServiceBusEmulatorExplorer.slnx` lists the Blazor Web App project (interactive server) at the solution root, with no `src` solution folder; `src/` exists only as a directory on disk, template sample pages removed, single `appsettings.json`, no `appsettings.Development.json`.
    - `.gitignore`, `.gitattributes`, `LICENSE` (MIT) exist; `.env` is ignored.
  - Verify: `dotnet restore --force-evaluate && dotnet restore --locked-mode && dotnet build ServiceBusEmulatorExplorer.slnx`; `dotnet run --project App` serves a blank page.
  - Files: `global.json`, `Directory.Build.props`, `Directory.Packages.props`, `ServiceBusEmulatorExplorer.slnx`, `App/*` (template output), `.gitignore`, `.gitattributes`, `LICENSE`
  - Depends on: none. Size: M (plus template files)
  - Commit: `build: solution skeleton on .NET 11`

- [x] **Task 2: Formatter**
  - Acceptance:
    - `.config/dotnet-tools.json` pins `JetBrains.ReSharper.GlobalTools` 2026.3.0.2; `.editorconfig` and `scripts/format-csharp.sh` are in place with generic examples and no company references.
    - The script formats the app project on `net11.0` and a second run produces no diff.
    - Outcome for R1 recorded in `plan.md`: whether `.razor` is formatted; the CI diff command in the spec matches.
  - Verify: `dotnet tool restore && scripts/format-csharp.sh && git diff --exit-code`; deliberately misformat one `.cs` file and one `.razor` file and confirm what the script fixes.
  - Files: `.config/dotnet-tools.json`, `.editorconfig`, `scripts/format-csharp.sh`, `tasks/plan.md`, `tasks/spec.md`
  - Depends on: 1. Size: S
  - Commit: `build: resharper formatter and editorconfig`

- [x] **Task 3: Fluent UI shell**
  - Acceptance:
    - Fluent UI Blazor 5.1.0 is referenced; the main layout has a header with the product name, a nav with "Namespace", and a content area; light and dark follow the system setting. (The nav was removed later: the header title links to `/`, see spec Layout.)
    - The home page renders a Fluent component interactively (a button click updates the page), proving the server circuit works.
    - Outcome for R2 recorded in `plan.md`.
  - Verify: build; run and click in the browser; no errors in the browser console.
  - Files: `Directory.Packages.props`, `App/ServiceBusEmulatorExplorer.csproj`, `App/Program.cs`, `App/Components/App.razor`, `App/Components/Layout/MainLayout.razor`, `App/Components/Pages/Home.razor`
  - Depends on: 1. Size: M
  - Commit: `feat: fluent ui layout shell`

- [x] **Task 4: Test projects**
  - Acceptance:
    - `Unit` and `Integration` projects exist in a solution folder named `Tests` (`<Folder Name="/Tests/">`; the directory on disk stays `tests/`) with xUnit v3, Shouldly, NSubstitute and Bogus; `Unit` also has bUnit, `Integration` has `Microsoft.AspNetCore.Mvc.Testing` and `Testcontainers.ServiceBus`.
    - Each has one real test: `Unit` renders the home page with bUnit; `Integration` gets `/` from `WebApplicationFactory` and expects 200.
    - Test classes take `ITestContextAccessor` for cancellation.
  - Verify: `dotnet test ServiceBusEmulatorExplorer.slnx`.
  - Files: `Unit/*.csproj`, `Unit/HomePageTests.cs`, `Integration/*.csproj`, `Integration/AppStartsTests.cs`, `Directory.Packages.props`, `ServiceBusEmulatorExplorer.slnx`
  - Depends on: 3. Size: M
  - Commit: `tests: unit and integration test projects`

- [x] **Task 5: Local emulator stack**
  - Acceptance:
    - `docker-compose.yaml` starts SQL Server and the emulator under the project name `servicebus-emulator-explorer`, no fixed container names, SQL Server healthcheck, emulator waits for it (`service_healthy`); the emulator image 2.0.1 has no shell, curl or wget, so a `healthcheck-sidecar-service-bus-emulator` busybox sidecar probes its `/health` and the emulator has no healthcheck of its own; host ports and image tags are variables; `MSSQL_SA_PASSWORD` is required with a clear error; `ACCEPT_EULA: "Y"` is set in the compose file.
    - `azure-service-bus-emulator-config.json` defines `orders`, `orders-expiring` (TTL 10 s, dead-letter on expiration), `orders-sessions`, and topic `events` with subscriptions `all`, `high-priority` (SQL filter), `by-subject` (correlation filter).
    - Outcomes for R3 (custom AMQP host port) and R6 (each entity type accepted) recorded in `plan.md`; README `.env` section matches the variables used.
  - Verify (maintainer has created `.env`): `docker compose up -d`, `docker compose ps` shows `mssql` and `healthcheck-sidecar-service-bus-emulator` healthy and the emulator running; a scratch console probe lists the 3 queues and the topic with 3 subscriptions; the same with `SERVICEBUS_AMQP_PORT=5673 SERVICEBUS_HTTP_PORT=5301` peeks successfully; without `.env` values compose prints the missing variable.
  - Files: `docker-compose.yaml`, `azure-service-bus-emulator-config.json`, `README.md`, `tasks/plan.md`
  - Depends on: none. Size: S
  - Commit: `build: local emulator stack`

- [x] **Task 6: CLAUDE.md**
  - Acceptance: `CLAUDE.md` gives the commands, structure, code style, testing conventions and boundaries from the spec in short form, and points to `tasks/spec.md`.
  - Verify: every command in it runs as written.
  - Files: `CLAUDE.md`
  - Depends on: 2, 4, 5. Size: XS
  - Commit: `agents: project instructions`

### Checkpoint A
- [x] Clean clone: restore (locked), build, test, format all succeed
- [x] Local stack up: `mssql` and `healthcheck-sidecar-service-bus-emulator` healthy, emulator running
- [x] R1, R2, R3, R6 outcomes recorded
- [x] Maintainer review

---

## Phase 2: Guardrails

- [x] **Task 7: Agent deny rules and hooks**
  - Acceptance:
    - `scripts/agent-hooks/` has `deny-secrets.sh`, `protected-patterns.txt`, `verify-agent-config.sh` and both test scripts, with paths adapted to this repository layout.
    - `.claude/settings.json` (Read deny rules, `dotnet user-secrets` rules, Bash `PreToolUse` hook), `.github/hooks/deny-secrets.json` and `.codex/config.toml` carry every protected pattern; no plugin or marketplace entries from the source repository.
    - Protected set: `.env`, `.env.*`, `**/appsettings.*.json`, `certs/**`, `**/*.pfx`, `**/*.key`, `**/*.pem`, `~/.microsoft/usersecrets/**`, `cmd:dotnet user-secrets list`.
  - Verify: `scripts/agent-hooks/test-deny-secrets.sh && scripts/agent-hooks/test-verify-agent-config.sh`; `scripts/agent-hooks/verify-agent-config.sh` passes; grep for company names in the new files returns nothing.
  - Files: `scripts/agent-hooks/*` (5), `.claude/settings.json`, `.github/hooks/deny-secrets.json`, `.codex/config.toml`
  - Depends on: none. Size: M (copy and adapt)
  - Commit: `agents: secret read guards for coding agents`

- [x] **Task 8: Config secret guard and pre-commit hook**
  - Acceptance:
    - `scripts/config-guard/` has the check script, `sensitive-leaves.jq`, fixtures and the test script; `allowed-values.txt` contains only the emulator's public `SAS_KEY_VALUE` and neutral placeholders.
    - `.githooks/pre-commit` runs the guard on staged files; `Directory.Build.props` registers `core.hooksPath` on restore outside CI, skippable with `SKIP_GIT_HOOKS=1`.
    - `docs/agent-secret-access.md` and `docs/config-secret-guard.md` describe this repository's setup.
  - Verify: `scripts/config-guard/test-check-config-secrets.sh`; stage an `appsettings.json` with a fake password value and confirm the commit hook refuses it; `git config core.hooksPath` prints `.githooks` after a restore.
  - Files: `scripts/config-guard/*`, `.githooks/pre-commit`, `Directory.Build.props`, `docs/agent-secret-access.md`, `docs/config-secret-guard.md`
  - Depends on: 1. Size: M (copy and adapt)
  - Commit: `build: config secret guard and pre-commit hook`

### Checkpoint B
- [x] All three self-test scripts pass
- [x] `grep -ri` over the tree for the company name, internal hosts and emails returns nothing
- [x] Maintainer has read every copied file

---

## Phase 3: Configuration, health and container

- [x] **Task 9: Options and configuration layering**
  - Acceptance:
    - `EmulatorOptions` (`Host`, `AmqpPort`, `HttpPort`) and `ExplorerOptions` (`HttpPort`, `ReadOnly`, `RefreshSeconds`) are records with only `required` members; `appsettings.json` lists exactly these keys with their defaults.
    - Flat variables (`EMULATOR_HOST`, `EMULATOR_AMQP_PORT`, `EMULATOR_HTTP_PORT`, `EXPLORER_HTTP_PORT`, `EXPLORER_READONLY`, `EXPLORER_REFRESH_SECONDS`) override the standard sources; `Explorer:HttpPort` sets the Kestrel port and wins over `ASPNETCORE_URLS`.
    - Invalid values (empty host, port outside 1–65535, refresh outside 1–3600) stop startup with a message naming the setting and its variable.
  - Verify: `dotnet test Unit --filter "FullyQualifiedName~Configuration"` (defaults, each alias, precedence, each invalid value, `appsettings.json` keys equal the options members); `EXPLORER_HTTP_PORT=5999 dotnet run --project App` listens on 5999.
  - Files: `App/Configuration/EmulatorOptions.cs`, `App/Configuration/ExplorerOptions.cs`, `App/Configuration/ConfigurationExtensions.cs`, `App/appsettings.json`, `App/Program.cs`, `Unit/Configuration/*Tests.cs`
  - Depends on: 4. Size: M
  - Commit: `feat: configuration from appsettings, user-secrets and environment`

- [x] **Task 10: Liveness and the self-probe**
  - Acceptance:
    - `GET /health/live` returns 200 with JSON (`status`, `checks[]` with name, status, duration, description) and never calls the emulator.
    - `dotnet ServiceBusEmulatorExplorer.dll --healthcheck` reads the configured port, calls `http://127.0.0.1:{port}/health/live`, exits 0 on 200 and 1 otherwise, within 3 seconds, without starting the web host.
  - Verify: `dotnet test --filter "FullyQualifiedName~Health"` (JSON shape; probe exits 0 against a running factory, 1 against a closed port); manual: run the app, run the dll with `--healthcheck`, `echo $?`.
  - Files: `App/Health/HealthEndpoints.cs`, `App/Health/HealthResponseWriter.cs`, `App/Health/SelfProbe.cs`, `App/Program.cs`, `Unit/Health/HealthResponseWriterTests.cs`, `Integration/Health/LivenessTests.cs`
  - Depends on: 9. Size: M
  - Commit: `feat: liveness endpoint and healthcheck self-probe`

- [x] **Task 11: Emulator test fixture and readiness**
  - Acceptance:
    - A collection fixture starts one emulator (image 2.0.1) with `Integration/emulator-config.json` and exposes a `WebApplicationFactory` configured to it, plus one shared test-side `ServiceBusClient`; the config stays under 50 entities. Outcome for R4 recorded in `plan.md`.
    - Singleton `ServiceBusAdministrationClient` and `ServiceBusClient` are registered from `EmulatorOptions`; the client sets `TransportType = AmqpTcp` explicitly, covered by a unit test.
    - `GET /health/ready` is healthy when the emulator `/health` answers and the admin client lists queues; with an unreachable host it returns 503 with the failing check and its error, while `/health/live` stays 200.
  - Verify: `dotnet test Integration --filter "FullyQualifiedName~Readiness"`.
  - Files: `Integration/Fixtures/EmulatorFixture.cs`, `Integration/emulator-config.json`, `App/Configuration/ServiceBusClientExtensions.cs`, `App/Health/EmulatorHealthCheck.cs`, `Integration/Health/ReadinessTests.cs`
  - Depends on: 10. Size: M
  - Commit: `feat: readiness check against the emulator`

- [x] **Task 12: Docker image and explorer overlay**
  - Acceptance:
    - `App/Dockerfile` is multi-stage, builds from the repository root with locked restore, runs non-root on the chiseled .NET 11 ASP.NET image, and has the `HEALTHCHECK` from the spec. Outcome for R5 recorded.
    - `docker-compose.explorer.yaml` builds the image, waits for `healthcheck-sidecar-service-bus-emulator: condition: service_healthy` (the busybox sidecar that probes the emulator's `/health`), maps `127.0.0.1:${EXPLORER_HTTP_PORT:-8390}:${EXPLORER_HTTP_PORT:-8390}` and sets `EMULATOR_HOST`, `EXPLORER_HTTP_PORT`, `EXPLORER_READONLY` and the MCP variables; the rest keep their defaults.
    - `.dockerignore` keeps `bin`, `obj`, `.git`, `tests` output and `.env` out of the build context.
  - Verify: `docker compose -f docker-compose.yaml -f docker-compose.explorer.yaml up -d --build`; explorer `healthy` within 30 s; repeat with `EXPLORER_HTTP_PORT=5401`; `docker compose stop` the emulator and confirm ready is 503, container still healthy; `docker buildx build --platform linux/amd64,linux/arm64` succeeds.
  - Files: `App/Dockerfile`, `docker-compose.explorer.yaml`, `.dockerignore`, `tasks/plan.md`
  - Depends on: 5, 11. Size: S
  - Commit: `build: docker image with healthcheck and compose overlay`

### Checkpoint C
- [x] Full stack up with the explorer healthy, default and custom ports
- [x] Emulator down: ready unhealthy, live and container healthy
- [x] Maintainer review

---

## Phase 4: Read features

- [x] **Task 13: Queues and topics page, queues**
  - Acceptance:
    - `IEntityService.GetQueuesAsync` returns name, status, max size and requires-session for every queue; `IMessageService.CountAsync(entity)` returns active, scheduled and dead-letter counts computed by peeking (capped at 1000 per sub-queue, shown as `1000+`), because the emulator's admin counts are 0. The page combines both; total is the sum.
    - `/` shows a Queues tab with the count in its label, a grid with those columns, a case-insensitive name filter, sortable columns and a Refresh button; a row links to `/queues/{queue}`.
    - An emulator error shows a message bar with the reason instead of an empty grid.
  - Verify: `dotnet test --filter "FullyQualifiedName~Queues"` (integration: counts match messages sent by the test; bUnit: filter and error state, records R7 outcome); browser check against the local stack.
  - Files: `App/Services/IEntityService.cs`, `App/Services/EntityService.cs`, `App/Models/QueueSummary.cs`, `App/Components/Pages/Namespace.razor`, `Integration/Entities/QueuesTests.cs`, `Unit/Pages/NamespacePageTests.cs`
  - Depends on: 11. Size: M
  - Commit: `feat: queue list with message counts`

- [x] **Task 14: Queues and topics page, topics**
  - Acceptance:
    - `GetTopicsAsync` returns name, status, max size and a subscription count computed by listing subscriptions.
    - The Topics tab shows them with the same filter, sort and refresh; a row links to `/topics/{topic}`.
  - Verify: `dotnet test --filter "FullyQualifiedName~Topics"` (integration asserts the count is 3 for the three-subscription topic, not the emulator's 0).
  - Files: `App/Services/EntityService.cs`, `App/Models/TopicSummary.cs`, `App/Components/Pages/Namespace.razor`, `Integration/Entities/TopicsTests.cs`
  - Depends on: 13. Size: S
  - Commit: `feat: topic list with computed subscription count`

- [x] **Task 15: Topic page**
  - Acceptance:
    - `/topics/{topic}` lists subscriptions with status, total, active, dead-letter, max delivery count and requires-session; active and dead-letter come from the same peek-based count as queues.
    - Expanding a subscription shows its rules: name, filter type, expression and action, for default, SQL and correlation filters.
    - A row links to `/topics/{topic}/subscriptions/{subscription}`; an unknown topic shows "not found" with a link back.
  - Verify: `dotnet test --filter "FullyQualifiedName~Subscriptions"`; browser check on `events`.
  - Files: `App/Services/EntityService.cs`, `App/Models/SubscriptionSummary.cs`, `App/Models/RuleSummary.cs`, `App/Components/Pages/Topic.razor`, `Integration/Entities/SubscriptionsTests.cs`
  - Depends on: 14. Size: M
  - Commit: `feat: topic page with subscriptions and rules`

- [x] **Task 16: Connection badge and auto-refresh**
  - Acceptance:
    - The header shows Connected, Degraded or Unreachable from the readiness check, with the reason on hover, re-evaluated every `RefreshSeconds`.
    - The queues and topics page and the topic page have an auto-refresh toggle, off by default, that reloads counts every `RefreshSeconds` and stops when the page is left.
  - Verify: `dotnet test Unit --filter "FullyQualifiedName~ConnectionBadge|FullyQualifiedName~AutoRefresh"`; stop the emulator and watch the badge change within one interval.
  - Files: `App/Components/Layout/ConnectionBadge.razor`, `App/Components/Layout/MainLayout.razor`, `App/Components/Shared/AutoRefresh.razor`, `App/Components/Pages/Namespace.razor`, `Unit/Layout/ConnectionBadgeTests.cs`
  - Depends on: 13. Size: M
  - Commit: `feat: connection badge and auto-refresh`

- [x] **Task 17: Explorer, peek a queue**
  - Acceptance:
    - `IMessageService.PeekAsync(entity, subQueue, fromSequenceNumber, count)` returns sequence number, message ID, enqueued time, delivery count, state, body size and subject, and changes nothing on the broker.
    - `/queues/{queue}` has a Messages tab with its count, "Peek from start", "Peek next", "Peek from sequence number" and a page size of 10, 25, 50 or 100 (default 25).
    - Empty queue shows the empty state; "Peek next" at the end says there are no more messages.
  - Verify: `dotnet test Integration --filter "FullyQualifiedName~Peek"` (written first: 30 messages paged in 25 + 5; delivery count and active count unchanged after peeking; from-sequence returns the expected message).
  - Files: `App/Services/IMessageService.cs`, `App/Services/MessageService.cs`, `App/Models/MessageSummary.cs`, `App/Models/EntityAddress.cs`, `App/Components/Pages/Explorer.razor`, `Integration/Messages/PeekTests.cs`
  - Depends on: 13. Size: M
  - Commit: `feat: peek messages on a queue`

- [x] **Task 18: Dead-letter tab and subscriptions in the explorer**
  - Acceptance:
    - The explorer has a Dead-letter tab with its count that peeks the dead-letter sub-queue with the same controls.
    - `/topics/{topic}/subscriptions/{subscription}` opens the same explorer for a subscription, both tabs.
  - Verify: `dotnet test Integration --filter "FullyQualifiedName~DeadLetter"` (a message dead-lettered by the test is peeked with its sequence number; subscription peek returns a message sent to the topic).
  - Files: `App/Services/MessageService.cs`, `App/Components/Pages/Explorer.razor`, `App/Components/Shared/MessageGrid.razor`, `Integration/Messages/DeadLetterPeekTests.cs`
  - Depends on: 15, 17. Size: S
  - Commit: `feat: dead-letter tab and subscription explorer`

- [x] **Task 19: Message detail panel**
  - Acceptance:
    - Selecting a row opens a panel with the body (pretty-printed when valid JSON, raw text otherwise, hex preview when not valid UTF-8), truncated at 64 KB with a "show all" toggle.
    - It shows system properties (IDs, times, TTL, content type, correlation ID, session ID, partition key), application properties, and for dead-lettered messages the reason, description and source.
  - Verify: `dotnet test --filter "FullyQualifiedName~MessageDetail|FullyQualifiedName~BodyFormatter"` (unit: JSON, text, binary, truncation; integration: dead-letter reason round-trips); browser check with a message expired in `orders-expiring`.
  - Files: `App/Services/BodyFormatter.cs`, `App/Models/MessageDetail.cs`, `App/Services/MessageService.cs`, `App/Components/Shared/MessageDetailPanel.razor`, `Unit/Services/BodyFormatterTests.cs`
  - Depends on: 18. Size: M
  - Commit: `feat: message detail panel`

### Checkpoint D
- [x] Every sample entity listed with correct counts
- [x] Peek, paging, dead-letter tab and details work in the browser
- [x] Peek leaves delivery counts unchanged
- [x] Maintainer review of the UI

---

## Phase 5: Actions

- [x] **Task 20: Send, with the write guard**
  - Acceptance:
    - `IMessageService.SendAsync` sends body, content type (default `application/json`), subject, optional message ID, correlation ID and application properties to a queue or topic.
    - Every write method first passes a guard that throws a typed error when `ReadOnly` is true; the Send button on the explorer and topic pages is not rendered in read-only mode.
    - The dialog validates the body as JSON when the content type is JSON, refuses a message over the emulator's 256 KB limit before sending, and reports the broker error text on failure.
  - Verify: `dotnet test --filter "FullyQualifiedName~Send|FullyQualifiedName~ReadOnly"` (integration: sent message is peeked with all fields; read-only send is refused; bUnit: button absent in read-only).
  - Files: `App/Services/MessageService.cs`, `App/Services/WriteGuard.cs`, `App/Models/OutgoingMessage.cs`, `App/Components/Shared/SendDialog.razor`, `Integration/Messages/SendTests.cs`, `Unit/Services/WriteGuardTests.cs`
  - Depends on: 19. Size: M
  - Commit: `feat: send messages and read-only mode`

- [x] **Task 21: Purge**
  - Acceptance:
    - `PurgeAsync(entity, subQueue)` receives and completes in batches until empty and returns the number removed.
    - The button opens a confirmation naming the entity, the sub-queue and the current count; nothing happens without confirming; the result shows the number removed and counts refresh.
    - Refused in read-only mode and on session-enabled entities, where the button is disabled with a tooltip.
  - Verify: `dotnet test --filter "FullyQualifiedName~Purge"` (integration: 120 messages removed and count is 0; dead-letter purge leaves active messages; session queue refused; bUnit: cancel does not call the service).
  - Files: `App/Services/MessageService.cs`, `App/Services/WriteGuard.cs`, `App/Components/Shared/ConfirmDialog.razor`, `App/Components/Pages/Explorer.razor`, `Integration/Messages/PurgeTests.cs`
  - Depends on: 20. Size: M
  - Commit: `feat: purge queue and dead-letter queue`

- [x] **Task 22: Re-send from dead-letter**
  - Acceptance:
    - `ResendDeadLettersAsync(entity, sequenceNumbers)` lock-receives the dead-letter queue in batches, sends a clone of each selected message to the entity (the topic, for a subscription), completes it only after the send succeeded, abandons the others, and stops after one pass or when all selected are handled.
    - The result lists each selected message as re-sent, failed with the reason, or not found.
    - Multi-select on the Dead-letter tab enables the button; the confirmation states that unselected messages get their delivery count raised; refused in read-only mode and on session-enabled entities.
  - Verify: `dotnet test Integration --filter "FullyQualifiedName~Resend"` (written first: 2 of 5 selected move to the active queue with body and properties intact; the other 3 stay with delivery count +1; a missing sequence number is reported not found; a failed send keeps the message).
  - Files: `App/Services/MessageService.cs`, `App/Models/ResendResult.cs`, `App/Components/Shared/MessageGrid.razor`, `App/Components/Pages/Explorer.razor`, `Integration/Messages/ResendTests.cs`
  - Depends on: 21. Size: M
  - Commit: `feat: re-send dead-lettered messages`

- [x] **Task 22a: Entity properties section**
  - Acceptance:
    - The queue explorer, the subscription explorer and the topic page show a read-only Properties section from the admin API: queue and subscription: status, lock duration, max delivery count, default message time to live, dead-lettering on message expiration, requires session, forward to, forward dead-lettered messages to; queue and topic: max size (MB), requires duplicate detection, duplicate detection history window.
    - Durations use the same format as the message detail panel (`00:01:00`); empty forward targets show as a dash; the section states that it shows what the emulator reports, which can differ from its config file.
    - An unknown entity is handled as today (topic: "not found"; queue or subscription: the error bar); no property can be edited.
  - Verify: `dotnet test --filter "FullyQualifiedName~EntityProperties"` (integration: one queue, one topic and one subscription from the tests' `emulator-config.json`, asserting the configured values, and the duplicate detection window as the emulator reports it; bUnit: the section renders each field, dashes for empty forwards); browser check on `orders`, `events` and `events/all`.
  - Files: `App/Models/EntityProperties.cs`, `App/Services/IEntityService.cs`, `App/Services/EntityService.cs`, `App/Components/Shared/EntityPropertiesSection.razor`, `App/Components/Pages/Explorer.razor`, `App/Components/Pages/Topic.razor`, `Integration/Entities/EntityPropertiesTests.cs`, `Unit/Shared/EntityPropertiesSectionTests.cs`
  - Depends on: 22. Size: S–M
  - Commit: `feat: entity properties section`

### Checkpoint E
- [x] Spec success criteria 4, 5 and 6 pass by hand on the local stack
- [x] Read-only mode: no action control rendered, service calls refused
- [x] Maintainer review

---

## Phase 6: CI and release

- [x] **Task 23: CI workflow**
  - Acceptance:
    - `ci.yml` runs on pull requests and pushes to `main`: tool restore, locked restore, format check, build, unit tests, integration tests.
    - A container job builds the image, starts the full compose stack with non-default explorer ports, waits for `healthy`, and requests `/health/ready` from the runner.
    - Actions are pinned to major versions that exist today; the job needs no secrets beyond a generated SQL password.
  - Verify: push a branch and open a pull request; both jobs green; a deliberately misformatted file fails the format step.
  - Files: `.github/workflows/ci.yml`
  - Depends on: 12, 22. Size: S
  - Commit: `ci: build, test and container health`

- [x] **Task 24: Guard workflows and Dependabot**
  - Acceptance:
    - `agent-config-check.yml` runs `verify-agent-config.sh` and both hook self-tests; `config-secret-guard.yml` runs the guard and its self-test.
    - `dependabot.yml` covers nuget, docker and github-actions weekly, with `deps` as the commit prefix so updates land in the changelog section.
  - Verify: both workflows green on a pull request; removing one pattern from `.claude/settings.json` in a test branch makes `agent-config-check` fail.
  - Files: `.github/workflows/agent-config-check.yml`, `.github/workflows/config-secret-guard.yml`, `.github/dependabot.yml`
  - Depends on: 7, 8. Size: S
  - Commit: `ci: guard checks and dependabot`

- [x] **Task 25: Image publishing on release**
  - Acceptance:
    - `release-please.yml` exposes `release_created` and the version; a second job, only when a release was created, builds `linux/amd64` and `linux/arm64` and pushes `ghcr.io/wondertalik/servicebus-emulator-explorer` tagged `X.Y.Z`, `X.Y` and `latest`, with OCI labels for source, version and licence.
    - The workflow has `packages: write`; a manual `workflow_dispatch` input builds both platforms without pushing.
  - Verify: run the manual dry run on the branch; both platforms build. The real push is verified in task 27.
  - Files: `.github/workflows/release-please.yml`
  - Depends on: 23. Size: S
  - Commit: `ci: publish image to ghcr on release`

### Checkpoint F
- [x] CI green on a pull request
- [x] Image dry run builds both platforms
- [x] Maintainer setup steps done on GitHub

---

## Phase 7: Documentation and first release

- [x] **Task 26: README and docs**
  - Acceptance:
    - README has: what it is, two screenshots, a compose snippet using the published image next to an existing emulator, the configuration table, health endpoints, read-only mode, an "Emulator limits" section (from the spec), the local stack with the `.env` section, contributing commands, the "not affiliated with Microsoft" note and the licence.
    - The "in development" status line is removed; every command and snippet in the README was run as written.
  - Verify: follow the README top to bottom on the local stack; links resolve.
  - Files: `README.md`, `docs/images/*.png`
  - Depends on: 22. Size: S
  - Commit: `docs: readme with usage and screenshots`

- [x] **Task 26a: Razor fixes and code inspection**
  - Acceptance:
    - What Rider flagged is fixed at the cause: `Topic.razor` (a literal `"` before `@TopicName` made ReSharper misparse the message bar, and the formatter then wrote `</FluentMessageBar >`; now `&quot;`), `MessageGrid.razor` (the select column inside `@if` had no inferable `TGridItem` for the inspector; now explicit), unused usings, a redundant qualifier, and the `.cs` warnings (unused lambda parameter, nullable `out`, per-call `HttpClient` in the self-probe). One proven false positive is suppressed with its reason (a disposed-closure warning on a callback that runs before disposal).
    - The not-found link says "Back to queues and topics".
    - `scripts/inspect-code.sh` runs `dotnet jb inspectcode` over `.cs` and `.razor`, WARNING and above, prints findings and exits 1 on any; it runs in the `build-test` job after the build.
  - Verify: `scripts/inspect-code.sh` exits 0 from a fresh clone; a planted `"@Name"` makes it exit 1; the formatter leaves the fixes unchanged.
  - Files: `Components/Pages/Topic.razor`, `Components/Shared/MessageGrid.razor`, `Components/Shared/AutoRefresh.razor`, `Components/Layout/ConnectionBadge.razor`, `Components/Routes.razor`, `Configuration/ExplorerConfigurationExtensions.cs`, `Health/SelfProbe.cs`, `Services/BodyFormatter.cs`, `TopicPageTests.cs`, `ResendFailureTests.cs`, `scripts/inspect-code.sh`, `.github/workflows/ci.yml`, docs
  - Commits: `fix: razor markup and usings flagged by code inspection`, `ci: code inspection for razor and c#`

- [x] **Task 27: Release 0.1.0** (released as 1.0.0 on 2026-12-02: release-please starts a new project at 1.0.0, so there was never a 0.1.0)
  - Acceptance:
    - The release-please PR for 0.1.0 is merged by the maintainer; the image job pushes all three tags; the package is public.
    - A compose file with nothing but SQL Server, the emulator and the published image starts with the explorer healthy.
  - Verify: `docker pull ghcr.io/wondertalik/servicebus-emulator-explorer:0.1.0` without login; `docker buildx imagetools inspect` lists both platforms; all 10 success criteria in the spec checked.
  - Files: none (release PR changes `CHANGELOG.md`, `version.txt`, `.release-please-manifest.json`)
  - Depends on: 24, 25, 26. Size: XS
  - Commit: none (release PR)

### Checkpoint G: v0.1.0
- [x] All 10 spec success criteria pass (1–8 and 10 verified locally; 8 on GitHub and 9 wait for the first push and release)
- [x] Image pulls without login, both platforms (waits for the release)
- [x] README compose snippet works on a machine with only Docker (verified with the local image tagged as the published name; the real pull waits for the release)

## Fix after 1.0.0: re-send on entities with duplicate detection (ships in 1.1.0; release 1.0.1 was not published)

- [x] **Fix: re-sent copies get a new message ID on entities with duplicate detection** (issue #4)
  - Acceptance:
    - On a queue, or a subscription's topic, with duplicate detection, a re-sent copy gets a new message ID and keeps the original in `OriginalMessageId` (the earliest value when one is already there); without duplicate detection it keeps the message ID. The dead-letter reason and description are still removed.
    - The target's setting is read once per re-send through `IEntityService`; when it cannot be read the re-send is refused before anything is received.
    - Each outcome carries the new ID; the confirmation explains the new IDs only when the target has duplicate detection; the result says "re-sent as <id>".
    - The Properties note says the 00:10:00 window is reported only for entities without duplicate detection.
  - Verify: integration tests on a duplicate-detection queue (PT20S) and topic: the emulator drops a same-ID message inside the window; a re-send inside the window arrives with a new ID and `OriginalMessageId`; a subscription re-send reaches every subscription; a second re-send keeps the earliest ID; queues without duplicate detection keep the ID. Unit and bUnit tests for the ID rule, the refusal and the wording. Browser check on a scratch stack.
  - Files: `Services/ResendCopy.cs` (new), `Services/MessageService.cs`, `Services/IEntityService.cs`, `Services/EntityService.cs`, `Services/WriteGuard.cs`, `Models/WriteResults.cs`, `Components/Pages/Explorer.razor`, `Components/Shared/EntityPropertiesSection.razor`, tests, `emulator-config.json` (tests), `README.md`, `tasks/spec.md`
  - Commits: `fix: give re-sent copies a new message id on entities with duplicate detection`, `fix: correct the duplicate detection note in entity properties`

## Phase 8: MCP server (release 1.1.0)

Spec: "Phase 8: MCP server (release 1.1.0)" in `spec.md`. Plan: "Implementation Plan: Phase 8" in `plan.md`.

Every task ends with: formatter run, `scripts/inspect-code.sh` clean, and from a fresh clone with `CI=true` a locked restore, a Release build with 0 warnings and the affected tests green. `Unit` and `Integration` stand for the two test projects.

### Phase 8a: Guarded endpoint and read tools

- [x] **Task 28: MCP endpoint, off by default**
  - Acceptance:
    - `ModelContextProtocol.AspNetCore` 2.4.0 is in `Directory.Packages.props`; lock files regenerated; the Docker image still builds with the locked restore and reports healthy.
    - `Explorer:McpEnabled` / `EXPLORER_MCP_ENABLED` (default `false`) follows the existing settings pattern: options record, validator, flat variable, `appsettings.json`, README table row and its test.
    - With the setting on, `POST /mcp` is served by the SDK in stateless mode (set explicitly), GET and DELETE answer 405, the legacy SSE endpoints are off, and the server identifies itself as `servicebus-emulator-explorer` with the release version. With it off, `/mcp` answers 404 and everything else behaves as before phase 8.
    - The `ModelContextProtocol.*` log categories never log below Debug, even when configuration sets the exact category to Trace.
  - Verify: `dotnet test --filter "FullyQualifiedName~McpEndpoint"` (integration with the SDK client over `WebApplicationFactory`: on → connects and lists zero tools; off → 404; a client pinned to 2026-07-28 and one pinned to 2025-06-18 both connect; unit: the log cap with the category configured as Trace); `docker build` plus `docker inspect` health. Records R14, R20 and R21.
  - Files: `Directory.Packages.props`, three `packages.lock.json`, `src/.../Configuration/ExplorerOptions.cs`, `ExplorerSettings.cs`, `OptionsValidators.cs`, `appsettings.json`, `src/.../Mcp/McpEndpoint.cs`, `Program.cs`, `README.md` (table row), `Unit/Configuration/*`, `Unit/Mcp/McpLoggingTests.cs`, `Integration/Mcp/McpEndpointTests.cs`, `Integration/Fixtures/McpTestClient.cs`
  - Depends: none. Size: M.
  - Commit: `feat: mcp endpoint behind a setting`

- [x] **Task 29: Request guard: host, origin and token**
  - Acceptance:
    - `Explorer:McpToken` / `EXPLORER_MCP_TOKEN` (default empty; when set, at least 32 characters or the explorer stops at startup naming the setting) and `Explorer:McpAllowedHosts` / `EXPLORER_MCP_ALLOWED_HOSTS` (default `localhost;127.0.0.1;[::1]`) follow the settings pattern. The token stays empty in `appsettings.json`, and the config guard treats the key as sensitive.
    - One endpoint filter on `/mcp` checks, in order: `Host` not in the allowed hosts → 403; `Origin` present and its host not allowed, including `Origin: null` → 403; token configured and the `Authorization: Bearer` value missing or wrong → 401 with `WWW-Authenticate: Bearer`. The comparison is constant-time, the port is not compared, and a token in the query string is never accepted.
    - A request without `Origin` passes the Origin check. `/`, `/health/live` and `/health/ready` are unaffected by a foreign `Host`.
    - The token is never logged and never appears in a response.
  - Verify: `dotnet test --filter "FullyQualifiedName~McpRequestGuard"` (unit: every combination of host, origin and token, host forms with and without port and IPv6, a service name added through the setting, token length validation; integration: 403, 401 and success over HTTP, the SDK client sending the token, a bare `tools/call` without a handshake held to the same checks, the UI and health endpoints still answering). `scripts/config-guard/check-config-secrets.sh` exit 0. Records R19.
  - Files: `src/.../Mcp/McpRequestGuard.cs`, `McpEndpoint.cs`, `Configuration/*` (two settings), `appsettings.json`, `README.md` (two table rows), `Unit/Mcp/McpRequestGuardTests.cs`, `Unit/Configuration/*`, `Integration/Mcp/McpRequestGuardTests.cs`, `scripts/config-guard/*` only if the key is not already matched
  - Depends: 28. Size: M.
  - Commit: `feat: host, origin and token checks for the mcp endpoint`

- [x] **Task 30: `list_entities` and tool error handling**
  - Acceptance:
    - `list_entities` (read-only, not destructive, idempotent, closed world; all four hints set) returns queues, and topics with their subscriptions, with status, requires-session and, unless `includeCounts` is false, the peek-based counts `active`, `scheduled` and `deadLetter`, each with `atLeast`. Entities are counted one at a time.
    - The result is structured content with an output schema, plus the same JSON as text.
    - `ToolArguments` validates the entity form shared by all tools (`queue`, or `topic` with `subscription`; exactly one form) and names the offending argument in its message.
    - `ToolErrorFilter` turns `WriteRefusedException`, `ToolArgumentException` and the emulator-unreachable case into a result with `isError` true and a short message with the cause and the fix. Anything unexpected stays the SDK's generic error and is logged.
    - The tool description says that counts are lower bounds, that the server is for the local emulator only, and that write tools are absent in read-only mode.
  - Verify: `dotnet test --filter "FullyQualifiedName~ListEntities|FullyQualifiedName~ToolArguments|FullyQualifiedName~ToolErrorFilter"` (integration: the fixture's entities with counts matching what the test sent, `atLeast` on a capped queue, `includeCounts` false makes no peek; unit: every wrong entity combination and its message, each exception kind through the filter, hints and schema of the registered tool). Records R17.
  - Files: `src/.../Mcp/EntityTools.cs`, `ToolArguments.cs`, `ToolErrorFilter.cs`, `Mcp/Models/EntityListResult.cs`, `McpEndpoint.cs`, `Unit/Mcp/*`, `Integration/Mcp/ListEntitiesTests.cs`, `Integration/emulator-config.json`
  - Depends: 28. Size: M.
  - Commit: `feat: list_entities tool`

- [x] **Task 31: `peek_messages`**
  - Acceptance:
    - `IMessageService.PeekDetailsAsync` returns full message details for a page (the UI keeps using summaries); peeking still changes nothing and works on session entities.
    - `peek_messages` takes the entity, `subQueue` (`active` or `dead-letter`, default `active`), `maxCount` (1 to 100, default 10), `fromSequenceNumber` and `maxBodyBytes` (default 16384, at most 262144), and returns per message every field listed in the spec plus `nextSequenceNumber`.
    - Body: `bodyJson` for valid JSON, `bodyText` for strict UTF-8 text, `bodyBase64` otherwise; `bodyBytes` is the full size; `bodyTruncated` when cut at `maxBodyBytes`; a truncated JSON body comes back as text; truncation never splits a UTF-8 sequence.
    - No log line contains a body, an application property value or a selector value, with the minimum level set to Trace.
  - Verify: `dotnet test --filter "FullyQualifiedName~PeekMessages|FullyQualifiedName~MessageBody"` (written first; integration: every field round-trips, the three body forms, a 200 KB body truncated, paging with `nextSequenceNumber`, the dead-letter sub-queue with reason and description, a session queue, delivery counts unchanged, the log-capturing test; unit: body form and truncation edge cases, argument limits). Records R16.
  - Files: `src/.../Mcp/MessageTools.cs`, `Mcp/Models/PeekResult.cs`, `Mcp/MessageBody.cs`, `Services/IMessageService.cs`, `MessageService.cs`, `Unit/Mcp/*`, `Integration/Mcp/PeekMessagesTests.cs`, `Integration/emulator-config.json`
  - Depends: 30. Size: M.
  - Commit: `feat: peek_messages tool`

#### Checkpoint H: read-only MCP server
- [x] MCP tests green from a fresh clone; inspection clean; endpoint off equals the state before phase 8 (except that every method on `/mcp` now answers 404)
- [x] R14, R16, R17, R19, R20 and R21 recorded in `plan.md`
- [x] A real agent (Claude Code) registered against the local stack lists entities and reads a dead letter's reason and body; R15 recorded
- [x] Maintainer review

### Phase 8b: Write tools

- [x] **Task 32: Write tools switch and `send_message`**
  - Acceptance:
    - `WriteTools` is registered only when `Explorer:ReadOnly` is false. In read-only mode the tool list has exactly the two read tools, and a direct call of a write tool is the protocol error "Unknown tool".
    - `send_message` (not read-only, not destructive, not idempotent, closed world) takes `queue` or `topic`, `body` and the optional fields from the spec, and returns the message ID and, for a scheduled message, the sequence number.
    - It goes through `IMessageService.SendAsync` and `WriteGuard`: over 256 KB, a time to live above 1 hour, invalid JSON with a JSON content type and a session queue without a session ID are refused before the broker is called, each as an error result that names the limit.
  - Verify: `dotnet test --filter "FullyQualifiedName~SendMessage|FullyQualifiedName~McpReadOnly"` (integration: a sent message is peeked back with every field through `peek_messages`; scheduled; to a topic; each refusal leaves the entity empty; read-only app: two tools and "Unknown tool"; unit: argument mapping and messages).
  - Files: `src/.../Mcp/WriteTools.cs`, `Mcp/Models/SendResult.cs`, `McpEndpoint.cs`, `Unit/Mcp/*`, `Integration/Mcp/SendMessageTests.cs`, `Integration/Mcp/McpReadOnlyTests.cs`, `Integration/emulator-config.json`
  - Depends: 31. Size: M.
  - Commit: `feat: send_message tool and read-only switch for write tools`

- [x] **Task 33: `purge`**
  - Acceptance:
    - `purge` (destructive, idempotent, closed world) takes the entity and a mandatory `subQueue`; leaving it out is an argument error that names it.
    - It returns the number removed and whether the purge was complete, with the UI's emulator-lag handling; scheduled and deferred messages stay.
    - Refused on session entities with the UI's message. A call cancelled by a disconnect reports nothing false and leaves no receiver open.
  - Verify: `dotnet test --filter "FullyQualifiedName~McpPurge"` (integration: one sub-queue emptied and the other untouched, both directions; missing `subQueue`; session queue; cancellation through the MCP client). Records the purge part of R22.
  - Files: `src/.../Mcp/WriteTools.cs`, `Mcp/Models/PurgeToolResult.cs`, `Unit/Mcp/*`, `Integration/Mcp/PurgeTests.cs`, `Integration/emulator-config.json`
  - Depends: 32. Size: S.
  - Commit: `feat: purge tool`

- [x] **Task 34: Dead-letter selection and `resend_dead_letter` (automatic IDs)**
  - Acceptance:
    - `IMessageService` gains a re-send by selector: `messageId`, `sequenceNumber`, or `bodyField` with `bodyValue` (dot-separated path into a JSON body, compared as a string). The existing re-send by sequence numbers, used by the UI, runs on the same code.
    - No match: `resent` 0, `notFound` true and `scanned`. Several matches without `allMatches`: nothing is re-sent, and the result lists the matching sequence numbers and says how to proceed. With `allMatches`: all are re-sent.
    - Every message received but not selected is released before the call returns; a second call right after finds nothing locked.
    - `resend_dead_letter` (not read-only, not destructive, not idempotent, closed world) exposes this with exactly one selector required, uses the automatic message ID rule of the re-send fix, and returns per-message outcomes with the UI's statuses and the new ID where one was given. From a subscription the copy goes to the topic; the description says so.
    - Selector values and body content never reach a log or an exception message.
  - Verify: `dotnet test --filter "FullyQualifiedName~ResendDeadLetter|FullyQualifiedName~DeadLetterSelector"` (written first; integration: each selector kind, a nested body field, no match with the scanned count, several matches with and without `allMatches`, from a subscription with two subscriptions receiving, a failed send through a substituted sender leaves the original, a second call right after succeeds, session entity refused; unit: path matching against non-JSON, missing fields, numbers and booleans, selector validation).
  - Files: `src/.../Services/IMessageService.cs`, `MessageService.cs`, `Services/DeadLetterSelector.cs`, `Models/WriteResults.cs`, `Mcp/WriteTools.cs`, `Mcp/Models/ResendToolResult.cs`, `Unit/Services/*`, `Unit/Mcp/*`, `Integration/Mcp/ResendDeadLetterTests.cs`, `Integration/emulator-config.json`
  - Depends: 32. Size: L. If the selector work and the tool do not fit one session, land the service part first under the same commit message scope.
  - Commit: `feat: resend_dead_letter tool with selectors`

- [x] **Task 35: Message ID modes for re-send**
  - Acceptance:
    - `newMessageId` has three states: not given (automatic, as in task 34), true (always a new ID, original kept in `OriginalMessageId`), false (keep the ID).
    - False on a queue with duplicate detection: the original is completed only after the copy was seen on the queue by a peek within 10 seconds; otherwise it stays dead-lettered and the outcome says the broker dropped the copy as a duplicate and names `newMessageId`. False on a topic with duplicate detection is refused with that explanation. False elsewhere keeps the ID as before.
    - The result says which mode was applied and returns the old and the new ID.
    - The UI keeps the automatic mode; its behaviour and tests from the re-send fix are unchanged.
  - Verify: `dotnet test --filter "FullyQualifiedName~ResendMessageId"` (written first; integration on entities with a 20-second window: automatic arrives under a new ID; false inside the window leaves the original and reports the drop; false after the window re-sends with the original ID; true on an entity without detection gives a new ID; false on the detection topic is refused; cancellation through the MCP client keeps the started message consistent). Records R18 and the re-send part of R22.
  - Files: `src/.../Services/MessageService.cs`, `Services/ResendCopy.cs`, `Models/WriteResults.cs`, `Mcp/WriteTools.cs`, `Unit/Services/*`, `Integration/Mcp/ResendMessageIdTests.cs`, `Integration/emulator-config.json`
  - Depends: 34. Size: M.
  - Commit: `feat: message id modes for resend_dead_letter`

#### Checkpoint I: all five tools
- [x] Success criteria 2, 3, 4 and 5 pass with a real agent against the local stack (morning)
- [x] Read-only mode shows two tools (morning, with a real agent; proven by the integration tests)
- [x] Full suite three times in a row; no message body in logs at Trace
- [x] R18 and R22 recorded
- [x] Maintainer review

### Phase 8c: Documentation and container check

- [x] **Task 36: Compose pass-through and documentation**
  - Acceptance:
    - `docker-compose.explorer.yaml` passes `EXPLORER_MCP_ENABLED` and `EXPLORER_MCP_TOKEN` through with safe defaults (endpoint off, no token); the README's hand-made environment file section lists them in the optional block.
    - The README has a short "MCP server" section: what it is for, turning it on, the one-command registration with and without a token, the tool list marked read-only, changing and destructive, and the security note (no login, localhost is not authentication, the token, read-only mode). The copyable compose snippet shows the two variables commented out.
    - `docs/mcp-server.md` is the tool reference: every parameter, result field and error, the message ID modes, the topic behaviour of re-send, examples, and how to call the endpoint from another container.
    - `CLAUDE.md` gains the commands and the `Mcp/` structure line; the spec's success criteria are ticked or annotated; the README table test covers the three settings.
    - Every command in the new text was run as written.
  - Verify: the registration command against the local stack built from the working copy, with and without a token; links checked; `dotnet test --filter "FullyQualifiedName~Readme"`; scrub.
  - Files: `docker-compose.explorer.yaml`, `README.md`, `docs/mcp-server.md`, `CLAUDE.md`, `tasks/spec.md`, `tasks/plan.md`
  - Depends: 35. Size: M.
  - Commit: `docs: mcp server guide and compose settings`

- [x] **Task 37: Container job exercises the endpoint**
  - Acceptance:
    - The `container` job in `build-and-test.yml` starts the stack with the endpoint on and a generated, masked token, and checks: `tools/list` with the token lists five tools; without the token 401; with a foreign `Host` 403. The job name is unchanged.
    - The step uses `curl` only; nothing from the pull request is interpolated into a script.
  - Verify: the same commands locally against the stack from a fresh clone under its own compose project name; workflow checker and `actionlint` if installed.
  - Files: `.github/workflows/build-and-test.yml`, `docs/mcp-server.md` (if the curl example is reused), `tasks/spec.md` (Testing Strategy row)
  - Depends: 36. Size: S.
  - Commit: `ci: check the mcp endpoint in the container job`

#### Checkpoint J: release 1.1.0
- [x] All 8 success criteria of phase 8 pass
- [x] CI green on the pull request, including the MCP step
- [x] Maintainer: merge the pull request with a merge commit, then the release pull request for 1.1.0
- [x] `docker pull ghcr.io/wondertalik/servicebus-emulator-explorer:1.1.0`, and the README registration command works against it

## Phase 9: Navigation, links and settings (release 1.1.0)

Spec: "Phase 9: Navigation, links and settings (release 1.1.0)" in `spec.md`. Plan: "Implementation Plan: Phase 9" in `plan.md`.

Every task ends with: formatter run, `scripts/inspect-code.sh` clean, and from a fresh clone with `CI=true` a locked restore, a Release build with 0 warnings and the affected tests green. `Unit` and `Integration` stand for the two test projects. "Browser check" means: run the explorer against the local stack, look, and write the result under the plan's outcomes.

### Phase 9a: Bar and list pages

- [x] **Task 38: Queues and Topics as pages, with the navigation bar**
  - Acceptance:
    - `/` and `/queues` show the queues list, `/topics` the topics list; the Queues/Topics tab strip is gone. The Topics page does not count queues.
    - The bar shows logo, product name, Home, Queues, Topics, and on the right the connection badge. Logo, name and Home link to `/`. All are `<a href>`.
    - The item for the current area is marked (`aria-current="page"`): Queues on `/`, `/queues` and a queue's explorer; Topics on `/topics`, a topic and a subscription's explorer.
    - Breadcrumbs on the topic and explorer pages link to `/queues` or `/topics` instead of "Queues and topics". Every 1.1.0 URL still works.
  - Verify: `dotnet test --filter "FullyQualifiedName~QueuesPage|FullyQualifiedName~TopicsPage|FullyQualifiedName~NavBar"` (bUnit: lists, links, current marker per route); Integration: `/`, `/queues`, `/topics`, a queue, a topic and a subscription URL answer 200. Every assertion of the old `NamespacePageTests` is moved or its removal explained (R29).
  - Files: `Components/Pages/Queues.razor`, `Topics.razor` (from `Namespace.razor`, deleted), `Components/Layout/NavBar.razor`, `MainLayout.razor`, `Pages/Topic.razor`, `Pages/Explorer.razor` (breadcrumbs), `wwwroot/app.css`, `Unit/Pages/QueuesPageTests.cs`, `TopicsPageTests.cs`, `Unit/Layout/NavBarTests.cs`, `Integration/AppStartsTests.cs`
  - Depends: none. Size: M.
  - Commit: `feat: navigation bar with queues and topics as pages`

- [x] **Task 39: Entity counts in the bar**
  - Acceptance:
    - The bar reads "Queues (41)" and "Topics (4)". The numbers come from the admin API, never from peeking.
    - They are read once when the app opens on any page, and updated by every load, Refresh and auto-refresh of a list page, without a second admin call for the same data.
    - Unknown or unreachable: the labels read "Queues" and "Topics" without a number, and no error is shown in the bar.
  - Verify: `dotnet test --filter "FullyQualifiedName~NavBar|FullyQualifiedName~EntityCountState"` (bUnit: with counts, without, after a page refresh, emulator failing; a list page load makes one `GetQueuesAsync` call, not two).
  - Files: `Services/EntityCountState.cs`, `Program.cs` (registration), `Components/Layout/NavBar.razor`, `Pages/Queues.razor`, `Pages/Topics.razor`, `Unit/Layout/NavBarTests.cs`, `Unit/Services/EntityCountStateTests.cs`
  - Depends: 38. Size: S.
  - Commit: `feat: queue and topic counts in the navigation bar`

- [x] **Task 40: Compact list pages and the filter in the URL**
  - Acceptance:
    - The two list pages have no visible heading; a visually hidden `h1` stays for focus and screen readers (R27). Browser titles are "Queues" and "Topics".
    - One toolbar row above the grid: filter, Refresh, auto-refresh, spinner, and the namespace name as secondary text at the end (left out when it cannot be read).
    - `?filter=` holds the name filter: typing updates the address without a history entry; opening a URL with it applies it; an empty filter removes the parameter.
    - The grid's column header stays visible while the list scrolls, or R28's fallback is recorded.
  - Verify: `dotnet test --filter "FullyQualifiedName~QueuesPage|FullyQualifiedName~TopicsPage"` (bUnit: hidden heading, toolbar order, filter from the URL and to the URL). Browser check at 1440x900: first queue row at most 120 px from the top; bar in one row at 1024 px; sticky header.
  - Files: `Pages/Queues.razor`, `Pages/Topics.razor`, `wwwroot/app.css`, the two page test classes, `tasks/plan.md` (outcomes)
  - Depends: 38. Size: M.
  - Commit: `feat: compact list pages with the filter in the url`

#### Checkpoint K
- [x] Tests green from a fresh clone; inspection clean; the old URLs answer 200
- [x] The 120 px and 1024 px measures are recorded in the plan
- [x] Maintainer looks at the bar and both lists, light and dark

### Phase 9b: URLs and count links

- [x] **Task 41: The explorer's tab in the path**
  - Acceptance:
    - `/queues/{queue}/dead-letter` and `/topics/{topic}/subscriptions/{subscription}/dead-letter` open the Dead-letter tab; the URLs without the suffix open Messages.
    - Switching the tab changes the address and adds a history entry; Back and Forward switch the tab. Both grids keep their loaded page and checked messages across a tab switch (R23, or its fallback agreed with the maintainer).
    - Entity names with a slash, the name `dead-letter` and a name ending in `/dead-letter` reach the right entity and tab (R24).
    - Any other last segment is the not-found page.
  - Verify: spike result for R23 written in the plan before the rest; `dotnet test --filter "FullyQualifiedName~ExplorerPage|FullyQualifiedName~ExplorerRoute"` (bUnit: tab from the route, tab switch navigates, state kept; route tests for the R24 names); Integration: the four explorer URLs answer 200. Browser check: Back and Forward.
  - Files: `Pages/Explorer.razor`, `Unit/Pages/ExplorerPageTests.cs`, `Unit/Pages/ExplorerRouteTests.cs`, `Integration/AppStartsTests.cs`, `tasks/plan.md` (outcomes)
  - Depends: 38 (breadcrumbs). Size: M.
  - Commit: `feat: the dead-letter tab has its own url`

- [x] **Task 42: The open message in the URL**
  - Acceptance:
    - Opening a message adds `?message={sequenceNumber}`; closing it removes the parameter; neither adds a history entry. Switching the tab drops the parameter.
    - Opening a URL with `message` shows the tab and the detail panel of that message, also when it is not on the first peeked page.
    - A message that is not in that sub-queue shows the tab with "Message {n} is no longer here"; a value that is not a number is ignored.
    - Only the sequence number goes into the URL, never content.
  - Verify: `dotnet test --filter "FullyQualifiedName~ExplorerPage|FullyQualifiedName~MessageDetailPanel"` (bUnit: select, close, deep link, missing message, bad value, tab switch). Browser check: a copied dead-letter URL with a message opens the same view in a new browser tab.
  - Files: `Pages/Explorer.razor`, `Shared/MessageDetailPanel.razor` (the note's text), `Unit/Pages/ExplorerPageTests.cs`, `Unit/Shared/MessageDetailPanelTests.cs`
  - Depends: 41. Size: S.
  - Commit: `feat: an open message can be linked`

- [x] **Task 43: Count links**
  - Acceptance:
    - Queues list: Total, Active and Scheduled link to the queue's Messages tab, Dead-letter to its Dead-letter tab. Topic page: Total and Active to the subscription's Messages tab, Dead-letter to its Dead-letter tab.
    - 0 and a count still loading are plain text; a capped count (`1000+`) is a link. Sorting by a count column still works.
    - Each link has an accessible name that says where it goes, for example "3 dead letters of orders".
  - Verify: `dotnet test --filter "FullyQualifiedName~CountLink|FullyQualifiedName~QueuesPage|FullyQualifiedName~TopicPage"` (bUnit: targets, plain zero, capped, accessible name, escaped names). Browser check: one click from the list to a queue's dead letters; Cmd-click opens a new tab.
  - Files: `Components/Shared/CountLink.razor`, `Pages/Queues.razor`, `Pages/Topic.razor`, `Unit/Shared/CountLinkTests.cs`, the two page test classes
  - Depends: 41. Size: S.
  - Commit: `feat: message counts link to their messages`

#### Checkpoint L
- [x] The seven URLs of the spec's table open the view they name
- [x] Back, Forward, shared link and new-tab checks recorded
- [x] R23 and R24 recorded
- [x] Maintainer review

### Phase 9c: Settings and copy

- [x] **Task 44: Settings panel with the theme**
  - Acceptance:
    - A Settings button at the right of the bar opens a panel; it closes with its close button, Escape and a click outside.
    - Theme: System (default), Light, Dark, applied at once and kept across a reload. System follows the operating system. How the library stores it is recorded (R26); if it does not use the `explorer.` prefix, the spec line is corrected in this task.
    - Reloading with Dark chosen on a light system shows no light flash.
    - `wwwroot/explorer.js` and the scoped `UiSettings` service exist, with local storage read and write that fall back to defaults on unknown or damaged values and when storage is blocked.
  - Verify: `dotnet test --filter "FullyQualifiedName~SettingsPanel|FullyQualifiedName~UiSettings"` (bUnit with a fake script runtime: defaults, change, damaged value, storage throwing). Browser check: the three themes, reload, restart of the explorer, no flash.
  - Files: `wwwroot/explorer.js`, `Services/UiSettings.cs`, `Program.cs`, `Components/Layout/SettingsPanel.razor`, `NavBar.razor`, `Components/App.razor` (pre-paint), `wwwroot/app.css`, `Unit/Layout/SettingsPanelTests.cs`, `Unit/Services/UiSettingsTests.cs`, `tasks/spec.md` only for the storage-key line
  - Depends: 38. Size: M.
  - Commit: `feat: settings panel with system, light and dark theme`

- [x] **Task 45: Time shown as local or UTC**
  - Acceptance:
    - Setting "Time": Local (default) or UTC, applied at once to every time the UI shows: the grid's enqueued time, the detail panel's times, entity properties and action results. The other form is the hover text.
    - Local is the browser's time zone, also when the explorer runs in the container (R25, or its recorded fallback).
    - One helper formats every time; no component calls `ToLocalTime` any more.
  - Verify: `dotnet test --filter "FullyQualifiedName~TimeText|FullyQualifiedName~MessageGrid|FullyQualifiedName~MessageDetailPanel"` (unit: a fixed instant in two zones and across a daylight-saving change; bUnit: the setting switches what is shown). Container check: the image resolves the browser's zone, result recorded.
  - Files: `Services/TimeText.cs`, `Services/UiSettings.cs`, `wwwroot/explorer.js`, `Shared/MessageGrid.razor`, `Shared/MessageDetailPanel.razor`, `Shared/EntityPropertiesSection.razor`, `Shared/SendDialog.razor`, `Layout/SettingsPanel.razor`, `Unit/Services/TimeTextTests.cs`, grid and panel tests
  - Depends: 44. Size: M.
  - Commit: `feat: times in the browser's time zone or utc`

- [x] **Task 46: Default page size** (removed afterwards by the maintainer's decision: no page-size setting; a grid starts at 25 and its Page size selector peeks from the start at once; see "Outcomes (Home, breadcrumbs and page size)" in plan.md)
  - Acceptance:
    - Setting "Default page size": 10, 25 (default), 50, 100. A newly opened explorer starts with it on both tabs.
    - Changing the selector on a page does not change the setting; changing the setting does not reload a grid that is already shown.
  - Verify: `dotnet test --filter "FullyQualifiedName~MessageGrid|FullyQualifiedName~SettingsPanel"` (bUnit: the first peek uses the setting; a damaged stored value gives 25).
  - Files: `Shared/MessageGrid.razor`, `Services/UiSettings.cs`, `Layout/SettingsPanel.razor`, `Unit/Shared/MessageGridTests.cs`, `Unit/Layout/SettingsPanelTests.cs`
  - Depends: 44. Size: S.
  - Commit: `feat: default page size setting`

- [x] **Task 47: Copy the message body**
  - Acceptance:
    - A Copy button next to the body copies the whole body, also when the display is truncated: pretty-printed JSON, text, or base64 of the bytes for a body that is not valid UTF-8 (the button then reads "Copy as base64"). An empty body has no button.
    - "Copied" shows for about two seconds; when the browser refuses, "Copy is not available on this address" shows and nothing else happens.
    - No body text in a log line or exception message at any level, proven by a Trace-level log test.
    - A 256 KB body copies (R30, or its recorded cap).
  - Verify: `dotnet test --filter "FullyQualifiedName~MessageDetailPanel"` (bUnit with a fake script runtime: the three kinds, truncated display, refusal, log test). Browser check on `localhost`: paste the three kinds; the 256 KB body.
  - Files: `Shared/MessageDetailPanel.razor`, `wwwroot/explorer.js`, `wwwroot/app.css`, `Unit/Shared/MessageDetailPanelTests.cs`
  - Depends: 44. Size: S.
  - Commit: `feat: copy button for the message body`

#### Checkpoint M
- [x] Settings survive a reload and a restart; no theme flash
- [x] Copy checked for JSON, text and binary; R25, R26 and R30 recorded
- [x] Read-only mode and the MCP tests unchanged and green
- [x] Maintainer review

### Phase 9d: Documentation

- [x] **Task 48: README, screenshots and spec structure**
  - Acceptance:
    - README "What you see" describes the bar, the URLs, count links, settings and copy; the screenshots are retaken (light theme, 1440x900, sample entities and invented data only).
    - `tasks/spec.md`: the Project Structure tree and the Layout, F1 and F3 sections say what phase 9 changed, in one line each with a pointer to the phase 9 section.
    - Nothing in the changed files names another repository, a company, a host or a real person.
  - Verify: links in the README resolve; the screenshots show the current UI; `scripts/config-guard/check-config-secrets.sh` clean; the full suite green.
  - Files: `README.md`, `docs/images/*`, `tasks/spec.md`
  - Depends: 38 to 47. Size: S.
  - Commit: `docs: readme and screenshots for the navigation bar, links and settings`

#### Checkpoint N: release 1.1.0
- [x] All five success criteria of phase 9 pass
- [x] CI green on the pull request
- [x] Maintainer: merge the pull request, then the release pull request for 1.1.0, together with phase 8
- [x] `docker pull ghcr.io/wondertalik/servicebus-emulator-explorer:1.1.0` shows the new bar

## Phase 10: Dead-letter action

Plan: [`plan.md`](plan.md), "Implementation Plan: Phase 10". Issue #21.

### Phase 10a: Spec

- [x] **Task 49: Spec section "Phase 10"**
  - Acceptance:
    - `tasks/spec.md` has "Phase 10: Dead-letter action" with objective, user stories, the front-of-queue rule, UI, the `dead_letter_message` tool (parameters, annotations, result fields), outcomes, reason and description caps and default, forwarded dead letters, testing strategy, boundaries, success criteria and decisions, from issue #21.
    - Lines elsewhere agree with it: the user story, the read-only row, the F4 pointer and its session-entities line, success criteria 4 and 6, the MCP "ask first" line, and the places in Phase 8 that say five tools.
  - Verify: the section names every parameter and result field the later tasks build; no reference to an unwritten section.
  - Files: `tasks/spec.md`, `tasks/plan.md`, `tasks/todo.md`
  - Depends: none. Size: S.
  - Commit: `docs: spec and plan for the dead-letter action`

#### Checkpoint O
- [x] Maintainer approves the Phase 10 spec section
- [x] Maintainer approves the two ask-first items: the tool count in `scripts/check-mcp-endpoint.sh` (run by the CI `container` job) and new queues in the test fixture's `emulator-config.json`

### Phase 10b: Service, UI and tool

- [x] **Task 50: Dead-letter the front of a queue in the message service**
  - Acceptance:
    - `IMessageService.DeadLetterAsync(entity, sequenceNumbers, reason, description, ct)` moves the selected messages to the dead-letter queue with that reason and description when they are the first receivable messages of the queue or subscription.
    - Otherwise it refuses with `WriteRefusal.NotAtFront` before anything is received; the text gives the number of receivable messages in front and no message content. A selected scheduled or deferred message is refused with `WriteRefusal.NotReceivable`, naming its sequence number and state.
    - It receives as many messages as were selected. A received message that was not selected is put back at once and listed in the result as released.
    - Outcomes per selected message: dead-lettered, not found, failed (with the reason), not processed. Cancellation is honoured before a batch is received; a received batch is finished.
    - When the entity forwards dead-lettered messages, the result names the target.
    - `WriteGuard` refuses read-only mode, a session-enabled entity, a missing reason, and a reason or description over the caps (`WriteRefusal.InvalidDeadLetterReason`), before the broker is called. Its two refusal texts that list the write actions name dead-letter too.
    - No reason, description or body in any log line or exception message at Trace.
    - `ResendPassAsync` and the re-send tests are unchanged.
  - Verify: `dotnet test tests/ServiceBusEmulatorExplorer.IntegrationTests --filter "FullyQualifiedName~DeadLetterAction|FullyQualifiedName~Resend"` and `dotnet test tests/ServiceBusEmulatorExplorer.UnitTests --filter "FullyQualifiedName~WriteGuard"`. Integration cases: the only message; the first two of five, the other three keep delivery count 0 (R31); a message not at the front is refused and nothing changes; a scheduled message in front is skipped; competing receiver (R33); reason and description at the caps round-trip (R32); session queue refused; read-only refused; log capture at Trace.
  - Files: `Services/IMessageService.cs`, `Services/MessageService.cs`, `Services/WriteGuard.cs`, `Models/WriteResults.cs`, `IntegrationTests/Messages/DeadLetterActionTests.cs`, `IntegrationTests/emulator-config.json` (own queues for these tests), `UnitTests/Services/WriteGuardTests.cs`
  - Depends: 49. Size: M.
  - Commit: `feat: dead-letter the messages at the front of a queue`

- [x] **Task 51: Dead-letter action in the UI** (bUnit green; the browser check is done at checkpoint P)
  - Acceptance:
    - The Messages tab has checkboxes; scheduled and deferred rows cannot be checked. The selection survives paging, as on the Dead-letter tab.
    - A **Dead-letter** button, enabled when something is selected, opens a confirmation naming the entity and the count, with Reason (default `DeadLetteredByExplorer`), Description (optional) and one line saying that only the messages at the front of the queue can be dead-lettered.
    - An invalid reason or description is shown in the dialog and blocks confirming. A refusal by the service (not at the front) is shown with its text; nothing changed.
    - After the action: the outcomes list (like re-send's), both grids peek from the start, counts refresh.
    - Hidden in read-only mode; disabled with the session tooltip on session-enabled entities.
    - Purge and re-send behave as before.
  - Verify: `dotnet test tests/ServiceBusEmulatorExplorer.UnitTests --filter "FullyQualifiedName~Explorer|FullyQualifiedName~MessageGrid"`. Browser check against the running explorer: send a message to `orders`, dead-letter it, see it on the Dead-letter tab with the reason, re-send it back; with two messages, selecting only the second is refused with the explanation.
  - Files: `Components/Pages/Explorer.razor`, `Components/Shared/MessageGrid.razor`, `wwwroot/app.css`, `UnitTests/Pages/ExplorerActionTests.cs`, `UnitTests/Shared/MessageGridTests.cs`
  - Depends: 50. Size: M.
  - Commit: `feat: dead-letter action on the messages tab`

- [x] **Task 52: MCP tool `dead_letter_message`**
  - Acceptance:
    - `DeadLetterSelector` renamed to `MessageSelector`; `resend_dead_letter` behaves and answers exactly as before.
    - A selector overload of `DeadLetterAsync` finds matches by peeking the active sub-queue: no match gives `notFound` and `scanned`; several without `allMatches` change nothing and list the matches; matches that are not at the front are an error result with the service's text.
    - Tool `dead_letter_message`: the entity, one selector (`messageId`, `sequenceNumber`, or `bodyField` with `bodyValue`), `allMatches`, `reason`, `description`; validated through `ToolArguments`, naming the argument; all four hints set; a result with every field always present that matches its output schema.
    - Absent in read-only mode (two tools listed). The descriptions of `list_entities` and `peek_messages` name it among the write tools.
    - `scripts/check-mcp-endpoint.sh` expects six tools (R35).
    - `docs/mcp-server.md` has the tool's reference, in step with its parameters and result fields.
    - Log test at Trace: no reason, description, selector value or body.
  - Verify: `dotnet test ServiceBusEmulatorExplorer.slnx --filter "FullyQualifiedName~Mcp"`; `scripts/check-mcp-endpoint.sh on` against a local image; one real call through the session's `servicebus-explorer` tools after the explorer is restarted.
  - Files: `Services/DeadLetterSelector.cs` → `Services/MessageSelector.cs`, `Services/IMessageService.cs`, `Services/MessageService.cs`, `Mcp/WriteTools.cs`, `Mcp/EntityTools.cs`, `Mcp/MessageTools.cs`, `Mcp/ToolArguments.cs`, `Mcp/Models/DeadLetterToolResult.cs`, `scripts/check-mcp-endpoint.sh`, `docs/mcp-server.md`, unit and integration MCP tests
  - Depends: 50. Size: M.
  - Commit: `feat: dead_letter_message mcp tool`

#### Checkpoint P
- [x] UI and tool both dead-letter against the local stack; re-send brings the messages back
- [x] R31 to R36 retired or recorded
- [x] Full suite, format check and code inspection green
- [x] Maintainer review

### Phase 10c: Documentation

- [x] **Task 53: README, project page, spec structure**
  - Acceptance:
    - README: the action under "Actions" with the front-of-queue rule, the tool in the MCP table, the read-only row.
    - `site/index.html`: feature list and MCP block in step with the README.
    - `tasks/spec.md`: project structure lines for the new files.
    - Invented data only; `scripts/config-guard/check-config-secrets.sh` clean.
  - Verify: links resolve; `scripts/preview-site.sh` shows the page; the full suite green.
  - Files: `README.md`, `site/index.html`, `tasks/spec.md`
  - Depends: 51, 52. Size: S.
  - Commit: `docs: dead-letter action in the readme and project page`

#### Checkpoint Q
- [x] Every Phase 10 success criterion passes
- [x] CI green on the pull request
- [x] Maintainer: merge and close #21

## Phase 11: Receive mode

Plan: [`plan.md`](plan.md), "Implementation Plan: Phase 11".

### Phase 11a: Spec and spike

- [x] **Task 54: Spec section "Phase 11"**
  - Acceptance:
    - `tasks/spec.md` has "Phase 11: Receive mode" (R1 to R5, testing strategy, boundaries, success criteria, decisions).
    - Lines elsewhere agree with it: the user story, the read-only row, the F4 line on receivers.
  - Verify: the section names every option, status and action the later tasks build; no reference to an unwritten section.
  - Files: `tasks/spec.md`, `tasks/plan.md`, `tasks/todo.md`
  - Depends: none. Size: S.
  - Commit: `docs: spec and plan for receive mode`

#### Checkpoint R
- [x] Maintainer approves the Phase 11 spec section and its decisions: no Defer, no lock renewal, no MCP tool, wait in seconds, Peek-mode actions hidden in Receive mode, no second dialog for ReceiveAndDelete

- [x] **Task 55: Spike against the emulator**
  - Acceptance:
    - Recorded in `plan.md` under "Outcomes (task 55)", measured on emulator 2.0.1: whether ReceiveAndDelete removes exactly what it returns (R37); the delivery count a message shows after an abandon and after an expired lock, on the main sub-queue (R38); whether a receiver held for most of a lock duration can still complete (R39).
    - Recorded from the Blazor documentation (`ctx7`): how long a disconnected circuit is kept by default.
    - The measurements stay as integration tests where they assert something the phase relies on; throwaway code is removed.
    - A finding that contradicts the spec is in the spec, agreed with the maintainer, before task 56.
  - Verify: `dotnet test tests/ServiceBusEmulatorExplorer.IntegrationTests --filter "FullyQualifiedName~ReceiveMode"`
  - Files: `IntegrationTests/Messages/ReceiveModeTests.cs`, `tasks/plan.md`, `tasks/spec.md` (only if a finding changes it)
  - Depends: 54. Size: S.
  - Commit: `test: emulator behaviour receive mode relies on`

### Phase 11b: Service

- [x] **Task 56: Receive under a lock, complete, abandon, release**
  - Acceptance:
    - `IMessageService.ReceiveAsync(entity, subQueue, options, ct)` returns an `IReceivedBatch` with the received messages as models (detail, status, `LockedUntil`); `ReceiveMoreAsync` adds to it over the same receiver, up to 100 locked messages. An empty receive is an empty result, not an error.
    - `CompleteAsync` and `AbandonAsync` take sequence numbers and return one outcome per message; the batch's statuses follow.
    - `DisposeAsync` abandons what is still locked and closes the receiver, on its own timeout, without throwing; a cancelled receive releases what had arrived.
    - `WriteGuard` refuses read-only mode, a session-enabled entity, and a number or wait outside 1 to 100 and 1 to 60 s (`WriteRefusal.InvalidReceiveOptions`, naming the argument and the limit). The refusal texts that list the write actions name receiving.
    - Prefetch 0; calls on one handle do not overlap (R42). No body or property value in any log line at Trace.
  - Verify: `dotnet test tests/ServiceBusEmulatorExplorer.IntegrationTests --filter "FullyQualifiedName~ReceiveMode"` and `dotnet test tests/ServiceBusEmulatorExplorer.UnitTests --filter "FullyQualifiedName~WriteGuard|FullyQualifiedName~ReceivedBatch"`. Integration cases: complete removes only that message; abandon makes it receivable at once; dispose releases, a second receive gets the same message; a held message is skipped by a second receive and still peeked and counted; empty queue; dead-letter sub-queue then complete; session queue and read-only refused; log capture.
  - Files: `Services/IMessageService.cs`, `Services/IReceivedBatch.cs`, `Services/MessageService.Receive.cs`, `Services/WriteGuard.cs`, `Models/ReceiveResults.cs`, `IntegrationTests/Messages/ReceiveModeTests.cs`, `UnitTests/Services/WriteGuardTests.cs`, `UnitTests/Services/ReceivedBatchTests.cs`
  - Depends: 55. Size: M.
  - Commit: `feat: receive messages under a lock and settle them`

- [x] **Task 57: Dead-letter held messages, ReceiveAndDelete, lost locks**
  - Acceptance:
    - `IReceivedBatch.DeadLetterAsync(sequenceNumbers, reason, description, ct)` under phase 10's text rules; the result names the forwarding target when the entity has one. Refused on a batch from the dead-letter sub-queue.
    - `ReceiveAsync` with ReceiveAndDelete returns the messages with status Removed, holds nothing and has closed its receiver.
    - A settle call the broker answers with a lost lock gives the outcome and status Lock expired for that message only; a timeout gives Failed with "outcome not known". Texts name the failure reason or exception type only.
    - No reason, description or body in any log line or exception message at Trace.
  - Verify: the filters of task 56. Integration: dead-letter with reason and description, peeked on the dead-letter queue; ReceiveAndDelete 3 of 5 leaves 2. Unit, substituted client: lock lost on each action, timeout, forwarded dead letters, dispose after a failed abandon.
  - Files: `Services/IReceivedBatch.cs`, `Services/MessageService.Receive.cs`, `Models/ReceiveResults.cs`, `IntegrationTests/Messages/ReceiveModeTests.cs`, `UnitTests/Services/ReceivedBatchTests.cs`
  - Depends: 56. Size: M.
  - Commit: `feat: dead-letter held messages and receive-and-delete`

### Phase 11c: UI

- [x] **Task 58: Receive mode on the explorer page (PeekLock path)**
  - Acceptance:
    - A Peek mode / Receive mode switch in the toolbar, default Peek; not rendered in read-only mode; disabled with the session tooltip on a session-enabled entity. Nothing about it in the URL.
    - In Receive mode the open tab shows `ReceiveView` instead of the peeked grid, and Purge, Re-send, the front-of-queue Dead-letter and paging are not shown. Send and the counts stay.
    - **Receive messages** opens the panel: PeekLock, number (1 to 100, default 1), wait (1 to 60 s, default 10), the lock duration, the delivery-count and consumer lines with the wording task 55 settled; invalid values shown as typed, Receive disabled.
    - The received rows show Status and Locked until (time setting applied); a row opens the detail from the held message without a peek; Copy works.
    - Complete and Abandon on the checked Locked rows: outcomes shown, statuses updated, counts read again. "No messages received within {n} s" for an empty receive. A service refusal is shown with its text.
    - Switching the mode, the tab or the entity, and disposing the page, dispose the handle (R40). Peek mode behaves exactly as before.
  - Verify: `dotnet test tests/ServiceBusEmulatorExplorer.UnitTests --filter "FullyQualifiedName~Explorer|FullyQualifiedName~ReceiveView|FullyQualifiedName~MessageDetailPanel"`. Browser check against the running explorer: success criteria 1 and 2 on `orders`.
  - Files: `Components/Pages/Explorer.razor`, `Components/Shared/ReceiveView.razor`, `Components/Shared/ReceivePanel.razor`, `Components/Shared/ReceivedGrid.razor`, `Components/Shared/MessageDetailPanel.razor`, `wwwroot/app.css`, `UnitTests/Shared/ReceiveViewTests.cs`, `UnitTests/Pages/ExplorerReceiveModeTests.cs`
  - Depends: 56. Size: L (split the grid's tests into their own commit if the review asks).
  - Commit: `feat: receive mode on the explorer page`

- [x] **Task 59: Dead-letter, ReceiveAndDelete and lock expiry in the UI**
  - Acceptance:
    - Dead-letter on the checked Locked rows with phase 10's dialog fields and validation, without the front-of-queue line; names the forwarding target; not offered on the Dead-letter tab.
    - The panel offers ReceiveAndDelete with its warning; the button reads "Receive and delete"; the rows show Removed, have no checkbox and can be opened and copied.
    - A row whose `LockedUntil` has passed turns to Lock expired and loses its checkbox, by one timer for the earliest lock; nothing renders after the view was disposed (R41).
    - Receiving again keeps Locked rows, clears the others and caps the number at 100 minus the rows held.
  - Verify: the filter of task 58. Browser check: success criteria 3 to 6.
  - Files: `Components/Shared/ReceiveView.razor`, `Components/Shared/ReceivePanel.razor`, `Components/Shared/ReceivedGrid.razor`, `UnitTests/Shared/ReceiveViewTests.cs`
  - Depends: 57, 58. Size: M.
  - Commit: `feat: dead-letter, receive-and-delete and lock expiry in receive mode`

#### Checkpoint S
- [x] Success criteria 1 to 7 of the spec pass against the local stack, in a browser
- [x] Closing the browser tab with a locked message: the message is receivable again after at most the lock duration
- [x] R37 to R45 retired or recorded
- [x] Full suite, format check and code inspection green
- [x] Maintainer review

### Phase 11d: Documentation

- [x] **Task 60: README, project page, screenshots, spec structure**
  - Acceptance:
    - README: Receive mode under the actions, with its effect on delivery counts and on consumers, the lock duration, what read-only mode hides; the out-of-scope list (Defer, renewal, sessions).
    - `site/index.html`: feature list in step with the README.
    - A screenshot of Receive mode in light and dark, 1440x900, sample entities and invented data.
    - `tasks/spec.md`: project structure lines for the files as built; status line of the phase.
    - `scripts/config-guard/check-config-secrets.sh` clean.
  - Verify: links resolve; `scripts/preview-site.sh` shows the page; the full suite green.
  - Files: `README.md`, `site/index.html`, `docs/images/receive-mode.png`, `docs/images/receive-mode-dark.png`, `tasks/spec.md`
  - Depends: 59. Size: S.
  - Commit: `docs: receive mode in the readme and project page`

#### Checkpoint T
- [x] Every Phase 11 success criterion passes
- [x] CI green on the pull request
- [x] Maintainer: merge
