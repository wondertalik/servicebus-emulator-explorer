# Tasks: servicebus-emulator-explorer v0.1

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
    - `docker-compose.yaml` starts SQL Server and the emulator under the project name `servicebus-emulator-explorer`, no fixed container names, SQL Server healthcheck, emulator waits for it (`service_healthy`); the emulator image 2.0.1 has no shell, curl or wget, so an `emulator-health` busybox sidecar probes its `/health` and the emulator has no healthcheck of its own; host ports and image tags are variables; `MSSQL_SA_PASSWORD` is required with a clear error; `ACCEPT_EULA: "Y"` is set in the compose file.
    - `azure-service-bus-emulator-config.json` defines `orders`, `orders-expiring` (TTL 10 s, dead-letter on expiration), `orders-sessions`, and topic `events` with subscriptions `all`, `high-priority` (SQL filter), `by-subject` (correlation filter).
    - Outcomes for R3 (custom AMQP host port) and R6 (each entity type accepted) recorded in `plan.md`; README `.env` section matches the variables used.
  - Verify (maintainer has created `.env`): `docker compose up -d`, `docker compose ps` shows `sqlserver` and `emulator-health` healthy and the emulator running; a scratch console probe lists the 3 queues and the topic with 3 subscriptions; the same with `EMULATOR_AMQP_HOST_PORT=5673 EMULATOR_HTTP_HOST_PORT=5301` peeks successfully; without `.env` values compose prints the missing variable.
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
- [ ] Clean clone: restore (locked), build, test, format all succeed
- [ ] Local stack up: `sqlserver` and `emulator-health` healthy, emulator running
- [ ] R1, R2, R3, R6 outcomes recorded
- [ ] Maintainer review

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
- [ ] Maintainer has read every copied file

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
    - `docker-compose.explorer.yaml` builds the image, waits for `emulator-health: condition: service_healthy` (the busybox sidecar that probes the emulator's `/health`), maps `${EXPLORER_HOST_PORT:-5400}:${EXPLORER_HTTP_PORT:-8080}` and passes every explorer variable.
    - `.dockerignore` keeps `bin`, `obj`, `.git`, `tests` output and `.env` out of the build context.
  - Verify: `docker compose -f docker-compose.yaml -f docker-compose.explorer.yaml up -d --build`; explorer `healthy` within 30 s; repeat with `EXPLORER_HTTP_PORT=9090 EXPLORER_HOST_PORT=5401`; `docker compose stop` the emulator and confirm ready is 503, container still healthy; `docker buildx build --platform linux/amd64,linux/arm64` succeeds.
  - Files: `App/Dockerfile`, `docker-compose.explorer.yaml`, `.dockerignore`, `tasks/plan.md`
  - Depends on: 5, 11. Size: S
  - Commit: `build: docker image with healthcheck and compose overlay`

### Checkpoint C
- [x] Full stack up with the explorer healthy, default and custom ports
- [x] Emulator down: ready unhealthy, live and container healthy
- [ ] Maintainer review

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
- [ ] Maintainer review of the UI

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
- [ ] Maintainer review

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
- [ ] CI green on a pull request
- [ ] Image dry run builds both platforms
- [ ] Maintainer setup steps done on GitHub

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

- [ ] **Task 27: Release 0.1.0**
  - Acceptance:
    - The release-please PR for 0.1.0 is merged by the maintainer; the image job pushes all three tags; the package is public.
    - A compose file with nothing but SQL Server, the emulator and the published image starts with the explorer healthy.
  - Verify: `docker pull ghcr.io/wondertalik/servicebus-emulator-explorer:0.1.0` without login; `docker buildx imagetools inspect` lists both platforms; all 10 success criteria in the spec checked.
  - Files: none (release PR changes `CHANGELOG.md`, `version.txt`, `.release-please-manifest.json`)
  - Depends on: 24, 25, 26. Size: XS
  - Commit: none (release PR)

### Checkpoint G: v0.1.0
- [ ] All 10 spec success criteria pass (1–8 and 10 verified locally; 8 on GitHub and 9 wait for the first push and release)
- [ ] Image pulls without login, both platforms (waits for the release)
- [ ] README compose snippet works on a machine with only Docker (verified with the local image tagged as the published name; the real pull waits for the release)

## Release 1.0.1: re-send on entities with duplicate detection

- [x] **Fix: re-sent copies get a new message ID on entities with duplicate detection** (issue #4)
  - Acceptance:
    - On a queue, or a subscription's topic, with duplicate detection, a re-sent copy gets a new message ID and keeps the original in `OriginalMessageId` (the earliest value when one is already there); without duplicate detection it keeps the message ID. The dead-letter reason and description are still removed.
    - The target's setting is read once per re-send through `IEntityService`; when it cannot be read the re-send is refused before anything is received.
    - Each outcome carries the new ID; the confirmation explains the new IDs only when the target has duplicate detection; the result says "re-sent as <id>".
    - The Properties note says the 00:10:00 window is reported only for entities without duplicate detection.
  - Verify: integration tests on a duplicate-detection queue (PT20S) and topic: the emulator drops a same-ID message inside the window; a re-send inside the window arrives with a new ID and `OriginalMessageId`; a subscription re-send reaches every subscription; a second re-send keeps the earliest ID; queues without duplicate detection keep the ID. Unit and bUnit tests for the ID rule, the refusal and the wording. Browser check on a scratch stack.
  - Files: `Services/ResendCopy.cs` (new), `Services/MessageService.cs`, `Services/IEntityService.cs`, `Services/EntityService.cs`, `Services/WriteGuard.cs`, `Models/WriteResults.cs`, `Components/Pages/Explorer.razor`, `Components/Shared/EntityPropertiesSection.razor`, tests, `emulator-config.json` (tests), `README.md`, `tasks/spec.md`
  - Commits: `fix: give re-sent copies a new message id on entities with duplicate detection`, `fix: correct the duplicate detection note in entity properties`
