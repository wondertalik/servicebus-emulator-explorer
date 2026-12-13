# Implementation Plan: servicebus-emulator-explorer 1.0.0

> **Closed 2026-12-13.** Every phase of this board was released: phases 1–7 in 1.0.0, phases 8 and 9 in 1.1.0, phases 10 and 11 in 1.2.0. The checkboxes still open at that date were ticked when the board was archived; the manual reviews and browser checks among them were not re-checked one by one. Current behaviour is described in [`docs/features/`](../../../docs/features/README.md).

> Written as the plan for "v0.1"; the work was released as 1.0.0 on 2026-12-02, because release-please starts a new project at 1.0.0. Where a checkpoint below names `0.1.0`, the released tag is `1.0.0`. Phase 8, the MCP server, is specified in `spec.md` for release 1.1.0 and has no plan yet.

Source of truth for requirements: [`spec.md`](spec.md). Task details: [`todo.md`](todo.md).

## Overview

Build a Blazor Server app on .NET 11 that shows the entities and messages of a Service Bus emulator, package it as a Docker image with a health check, and publish it to GHCR through release-please. The work is 27 tasks in 7 phases. Each task leaves the repository building, formatted and green, and ends with a suggested conventional commit message; the maintainer commits.

## Architecture Decisions

- **One app project.** `src/ServiceBusEmulatorExplorer` holds configuration, health, services and components. No library split: there is one consumer and every extra project adds a Dockerfile `COPY`.
- **Two service seams.** `IEntityService` (admin API: entities, counts, rules) and `IMessageService` (AMQP: peek, send, re-send, purge). Components depend only on these, so bUnit tests substitute them and integration tests run them against a real emulator.
- **Clients are singletons.** One `ServiceBusAdministrationClient` and one `ServiceBusClient` for the process, built from `EmulatorOptions`. Receivers and senders are created per operation and disposed. The emulator allows 10 concurrent connections to the namespace by default, shared with the developer's own services, so the explorer must never hold more than one AMQP connection. The transport is AMQP over TCP; the emulator does not support AMQP Web Sockets.
- **Write actions go through one guard.** `IMessageService` write methods check `ExplorerOptions.ReadOnly` and the entity's `RequiresSession` before doing anything, so read-only mode holds even if a control is rendered by mistake. The UI hides or disables the controls on top of that.
- **Configuration is layered once, at startup.** `appsettings.json` defaults, then user-secrets, then standard environment variables, then the flat `EMULATOR_*` / `EXPLORER_*` aliases mapped onto the same keys. Options records have only `required` members and are validated with `ValidateOnStart`.
- **`--healthcheck` is a separate code path.** `Program.cs` branches before building the web host: it reads the same configuration, calls `/health/live` on `127.0.0.1`, and exits 0 or 1.
- **Tests own their emulator.** The fixture also owns the single test-side `ServiceBusClient`; tests never create their own, to stay under the connection quota. One Testcontainers emulator per integration test assembly, started with a test-only config file whose entities are dedicated per test class, so tests can run in parallel without touching each other's messages.
- **Guardrails land before application code.** Agent deny rules, hooks and the config secret guard go in during phase 2, so every later task is written under them.

## Dependency Graph

```
Root build files (global.json, props, slnx)
    ├── Formatter (tool manifest, script, .editorconfig)
    ├── App project (empty Blazor)
    │     ├── Fluent UI shell
    │     ├── Options + configuration layering
    │     │     ├── Kestrel port
    │     │     ├── Liveness + --healthcheck ──────────────┐
    │     │     └── Service Bus clients                     │
    │     │           ├── Readiness check ── UI badge       │
    │     │           ├── IEntityService                    │
    │     │           │     ├── Namespace page (queues, topics)
    │     │           │     └── Topic page (subscriptions, rules)
    │     │           └── IMessageService                   │
    │     │                 ├── Peek ── Explorer page ── Detail panel
    │     │                 └── Write guard ── Send / Purge / Re-send
    │     └── Dockerfile ◄──────────────────────────────────┘
    │           └── docker-compose.explorer.yaml ── CI container job ── Release image job
    └── Test projects
          └── Emulator fixture (Testcontainers) ── every integration test

Local stack (docker-compose.yaml + emulator config)   independent; needed for manual checks from phase 3 on
Guardrails (agent hooks, config guard, git hook)       independent; done early on purpose
```

## Phases

### Phase 1: Foundation (tasks 1–6)
Root build files and an empty app, the formatter, the Fluent UI shell, the test projects, the local emulator stack and `CLAUDE.md`. This phase also retires four of the risks below.

**Checkpoint A**
- [x] `dotnet build`, `dotnet test` and `scripts/format-csharp.sh` all succeed on a clean clone
- [x] `docker compose up -d`: `mssql` and `healthcheck-sidecar-service-bus-emulator` healthy, emulator running
- [x] Risks R1, R2, R3 and R6 have a recorded outcome in this file
- [x] Maintainer review

### Phase 2: Guardrails (tasks 7–8)
Agent deny rules and hooks, the config secret guard and the pre-commit hook, each with its self-tests.

**Checkpoint B**
- [x] All three self-test scripts pass
- [x] `grep -ri` for the company name, internal hosts and emails over the repository returns nothing
- [x] Maintainer review of every copied file before it is committed

### Phase 3: Configuration, health and container (tasks 9–12)
Options and configuration layering, liveness and the self-probe, the emulator test fixture with readiness, then the Dockerfile and the explorer compose overlay.

**Checkpoint C**
- [x] `docker compose -f docker-compose.yaml -f docker-compose.explorer.yaml up -d --build` ends with the explorer `healthy`
- [x] The same with `EXPLORER_HTTP_PORT=5401` is reachable on 5401 and healthy
- [x] Stopping the emulator turns `/health/ready` unhealthy while the container stays healthy
- [x] Maintainer review

### Phase 4: Read features (tasks 13–19)
Queues, topics, the topic page, the connection badge and auto-refresh, then peeking, the dead-letter tab and the detail panel.

**Checkpoint D**
- [x] Every entity in `azure-service-bus-emulator-config.json` is listed with correct counts
- [x] A message sent with a test client can be peeked, paged and opened; an expired one shows on the Dead-letter tab with its reason
- [x] Peek leaves delivery counts unchanged (integration test)
- [x] Maintainer review of the UI in the browser

### Phase 5: Actions (tasks 20–22, then 22a)
Send with the write guard, purge, then re-send from dead-letter. Task 22a (read-only entity properties section, spec F7) was added after the phase was planned; it is built after Checkpoint E is committed, and Checkpoint E does not wait for it.

**Checkpoint E**
- [x] Spec success criteria 4, 5 and 6 pass by hand against the local stack
- [x] With `EXPLORER_READONLY=true` no action control is rendered and service calls are refused
- [x] Maintainer review

### Phase 6: CI and release (tasks 23–25)
The CI workflow with the container job, the guard workflows and Dependabot, then the image job in the release workflow.

**Checkpoint F**
- [x] CI is green on a pull request
- [x] The image job is verified with a manual `workflow_dispatch` dry run that builds both platforms without pushing
- [x] Maintainer setup steps from the spec are done on GitHub

### Phase 7: Documentation and first release (tasks 26–27)
The README with screenshots and the two docs pages, then the release.

**Checkpoint G: v0.1.0**
- [x] All 10 success criteria in the spec pass. Done locally (task 26): 1–7 and 10 on the local stack, 8 from a fresh clone with `CI=true`. Waiting: 8 on GitHub (first push) and 9 (first release).
- [x] `docker pull ghcr.io/wondertalik/servicebus-emulator-explorer:0.1.0` works without login. Waits for the release and the package being made public.
- [x] The README compose snippet works as written on a machine with nothing but Docker. Done locally (task 26): pasted verbatim next to SQL Server and the emulator, with the local image tagged `ghcr.io/wondertalik/servicebus-emulator-explorer:0.1.0`; healthy in 6 s, `/health/ready` Healthy. The real pull waits for the release.

## Parallelization

The plan is written for one session at a time. If split:

- Phase 2 is independent of phases 1 and 3 and can run alongside them.
- In phase 4, the entity pages (13–15) and the message pages (17–19) only share the layout, so they can run in parallel once task 11 is done.
- Task 24 is independent of task 23.
- Everything in phase 5 is sequential: the three actions share the write guard and the same dialogs.

## Risks and Mitigations

| # | Risk | Impact | Mitigation | Retired in | Outcome |
|---|---|---|---|---|---|
| R1 | ReSharper CLI 2026.3.0.2 does not understand `net11.0` or does not format `.razor` | Medium | Run it on the empty app first. If `.razor` is not formatted, the CI diff check covers `.cs` and `.csproj` only and the spec is updated. | Task 2 | Retired (task 2): `dotnet jb cleanupcode` 2026.3.0.2 formats the `net11.0` app, `.cs` and `.razor` (markup and `@code` blocks); a second run gives no diff. `.csproj` is not formatted, so the CI diff check covers `.cs` and `.razor`. |
| R2 | Fluent UI Blazor 5.1.0 has a new API and may not target .NET 11 | High | Build the shell before any feature. Read the current docs with `ctx7` instead of relying on v4 knowledge. Fallback: v4 latest, decided with the maintainer. | Task 3 | Retired (task 3): Components 5.1.0 ships a `net11.0` build; Icons 5.1.0 ships `net8.0` only and declares Components `>= 4.14.5`, which resolves to 5.1.0, and works on .NET 11. Shell verified in headless Chrome: interactive click updates the page, light and dark follow `prefers-color-scheme`, no console errors. API differs from the v5 doc snippets: the nav area is `LayoutArea.Navigation` (not `Menu`) and `FluentNavItem` takes `IconRest` (not `Icon`); check names against the package XML docs. |
| R3 | The .NET SDK rejects a non-default AMQP port in an emulator connection string | Medium | Verify with a custom host port in task 5. Fallback: the container always talks to 5672 inside the compose network; only the host mapping for `dotnet run` is restricted, and the README says so. | Task 5 | Retired (task 5): with host ports 5673/5301, `ServiceBusClient` on `Endpoint=sb://localhost:5673;…;UseDevelopmentEmulator=true` (SDK 7.21.0, `AmqpTcp`) sends and peeks, and the admin client on `sb://localhost:5301` lists entities. A non-default AMQP port works; no fallback needed. |
| R4 | `Testcontainers.ServiceBus` 4.17.0 defaults to an older emulator image or cannot take a custom config | Medium | Pin the image to 2.0.1 and pass the config file in the fixture. Fallback: plain `ContainerBuilder` for SQL Server and the emulator. | Task 11 | Retired (task 11): `new ServiceBusBuilder("mcr.microsoft.com/azure-messaging/servicebus-emulator:2.0.1").WithConfig(path)` runs image 2.0.1 with the test config copied to `/ServiceBus_Emulator/ConfigFiles/Config.json`; the admin API lists exactly the configured entities. No fallback needed. Fixture start about 45 s (SQL Server under amd64 emulation on arm64). |
| R5 | The chiseled .NET 11 image tag or the `dotnet <dll> --healthcheck` probe behaves differently than expected | Medium | Task 12 picks the exact tag from the registry and checks `docker inspect` health, not just the build. | Task 12 | Retired (task 12): runtime `mcr.microsoft.com/dotnet/aspnet:11.0.0-resolute-chiseled`, build `mcr.microsoft.com/dotnet/sdk:11.0.100-resolute` (MCR tag list). `dotnet ServiceBusEmulatorExplorer.dll --healthcheck` works in the chiseled image (exit 0, about 0.1 s); `docker inspect` shows `healthy` 5-7 s after start, user 1654. Restore needed `RequiresAspNetWebAssets=true` in the csproj so the locked restore layer (csproj only) matches the lock file. |
| R6 | Emulator features the sample config relies on are missing: dead-lettering on expiration, session queues, SQL and correlation rules | Medium | Task 5 starts the emulator with the full config and checks each entity. An unsupported entity is replaced and the spec table updated. | Task 5 | Retired (task 5), with findings: every entity exists with the configured settings (`orders`; `orders-expiring` TTL 10 s with dead-lettering on expiration; `orders-sessions` RequiresSession; topic `events` with `all` ($Default TrueFilter), `high-priority` SqlFilter `priority = 'high'`, `by-subject` CorrelationFilter Label `order-created`). Routing checked by peek: all=3, high-priority=1, by-subject=1. A non-session receive on `orders-sessions` is refused; peek works. Expired messages reach the dead-letter queue with reason `TTLExpiredException` after 35–40 s, not at 10 s (the emulator sweeps periodically). See R13 for admin counts. |
| R7 | bUnit cannot render Fluent UI v5 components without extra JS interop setup | Low | First component test is in task 13. Fallback: component tests assert on the service calls and view models, rendering is covered by the manual checkpoint. | Task 13 | Retired (task 13): bUnit 2.15.2 renders Fluent UI 5.1.0 `FluentDataGrid`, `FluentTabs`, `FluentTextInput`, `FluentMessageBar`, `FluentSwitch`, `FluentBadge`, `FluentAccordion` and `FluentSelect` with `JSInterop.Mode = Loose` and `AddFluentUIComponents()`; no extra interop setup. Fallback not needed. Note: `WaitForAssertion` only re-checks on render, so timer tests that do not render poll instead. |
| R8 | Emulator plus SQL Server is heavy for GitHub runners | Low | One fixture for the whole integration assembly; the container job reuses the same compose files. | Task 23 | Mitigated locally, to confirm on the first run (task 23): one emulator fixture per test assembly; from a fresh clone with CI=true the integration tests took 109 s on an arm64 laptop with SQL Server under amd64 emulation (runners are amd64, so it runs natively there). `build-test` has a 30-minute timeout, NuGet is cached by the lock-file hash, test results and container logs are uploaded on failure only. The container job reuses the compose files; `compose up --wait` took 50 s locally. |
| R9 | Copied guard scripts carry paths or values from the source repository | High (public repo) | Task 7 and 8 rewrite paths, start `allowed-values.txt` from empty, and checkpoint B greps the tree. Nothing copied is committed before the maintainer has read it. | Checkpoint B | Retired: scrub verified by grep and review; maintainer accepted the copied files: paths rewritten to `src/`/`tests/`, Codex profile renamed `agent-secrets`, fixtures re-made with invented values, `allowed-values.txt` holds only `SAS_KEY_VALUE`; company grep and source-pattern grep over the new files return nothing. |
| R10 | Pull requests opened by release-please do not trigger CI | Low | Documented in the maintainer setup; closing and reopening the PR triggers it. | Task 25 | Documented (task 25): spec Maintainer Setup step 4 says to close and reopen the release PR (or push an empty commit to its branch) so the required checks run, or merge it through the ruleset bypass. Not verifiable before the repository exists on GitHub. |
| R12 | The emulator is documented for sequential testing and allows 10 connections; parallel integration tests may be flaky | Medium | One app connection and one test connection per assembly. If tests still interfere, the integration assembly runs its collections sequentially. | Task 11 | Retired (task 11): the app holds one AMQP connection (singleton `ServiceBusClient`, readiness uses HTTP only) and the fixture one test-side client, 2 of 10. All emulator tests share one collection fixture, so they run one after another; no interference seen. |
| R11 | Peek and re-send behave differently on the emulator once queues hold real messages (the probe only saw empty queues) | Medium | Task 17 and 22 are test-first against the emulator fixture. | Tasks 17, 22 | Peek part retired (task 17, test-first against the emulator: tests failed on a stub, then passed): 30 messages page as 25 + 5 + 0; after 5 peeks and counts the delivery counts stay `[0, 0, 1]` and counts are unchanged; peek works on a session queue without a session. Browser check: 36 messages kept delivery count 0 and state after a full UI walk. Re-send part retired (task 22, test-first: 4 tests failed on a stub, then passed): 2 of 5 selected move back intact (body, subject, content type, correlation ID, properties; dead-letter reason removed), the other 3 stay; an unknown sequence number is reported not found and changes nothing; a subscription re-send goes to the topic and reaches both subscriptions; a failed send completes nothing (unit test with a substituted client). Finding: emulator 2.0.1 does not raise the delivery count of an abandoned dead-lettered message (peek keeps 0, each receive reports 1); the confirmation states Azure behaviour and the emulator difference. |
| R13 | Emulator 2.0.1 admin API does not report message counts: queue runtime properties return 0 for active, dead-letter, scheduled and total (the raw `MessageCount` is 0 too) while peek finds messages; subscriptions return the right `TotalMessageCount` but 0 for active and dead-letter; topic `SubscriptionCount` is 0 | High (F1, F2, success criteria 3 and 4 rely on admin counts) | Decided: counts are computed by peeking (active and scheduled by message state, dead-letter from the sub-queue), capped at 1000 per sub-queue; admin counts are not used. See spec F1. | Task 13 | Decided; implemented in task 13 |

## Outside This Plan

- Adding the published image to other projects' compose files. That happens in those repositories.
- Anything in the spec's "Out of scope" list.

## Decisions on Order and Commits

- Guardrails stay as phase 2, before application code.
- One commit per task, using the suggested message of the task. The controlling session commits after it has reviewed the task; the worker session never commits. Nobody pushes or tags without the maintainer.

## Open Questions

None.

---

# Implementation Plan: Phase 8, MCP server (release 1.1.0)

Requirements: [`spec.md`](spec.md), section "Phase 8: MCP server (release 1.1.0)". Tasks: [`todo.md`](todo.md), section "Phase 8".

## Overview

Add an MCP endpoint to the running explorer so an AI agent can list entities, peek messages and, unless read-only mode is on, re-send, send and purge on the local emulator. The work is 10 tasks (28 to 37) in three steps: a guarded endpoint with the two read tools, the three write tools, then documentation and the container check. Each task leaves `main`-quality code: formatted, inspected, built from a fresh clone and green.

## Architecture decisions

- **The endpoint is part of the app, not a second host.** `AddMcpServer().WithHttpTransport(stateless)` in the existing `Program.cs`; `MapMcp("/mcp")` only when `Explorer:McpEnabled` is true. Off means the route does not exist.
- **One request guard.** `McpRequestGuard` is an endpoint filter on the `/mcp` route: Host, then Origin, then token. It runs before the SDK and touches nothing else in the app. The SDK has no such checks.
- **Tools are thin adapters.** Three tool classes under `Mcp/` call `IEntityService` and `IMessageService`. Anything the UI and the tools both need (peeking full details, selecting dead letters, the message ID modes) goes into the services, so there is one implementation and one `WriteGuard`.
- **Write tools exist or they do not.** In read-only mode `WriteTools`' tools are taken out of the server's tool collection when its options are built (task 32), which has the same effect as not registering them. No list or call filters for visibility.
- **Errors in one place.** `ToolErrorFilter`, a call-tool filter, turns the explorer's refusal and argument exceptions into error results. Tools validate their own arguments through `ToolArguments` and never put message content into an exception message.
- **Names.** Tool names are snake_case through `Name`. Parameters and result fields are camelCase, written that way in C#.
- **Logging cap in code.** The `ModelContextProtocol.*` categories never log below Debug, whatever the configuration says, because the SDK logs complete results at Trace.
- **Tests talk MCP.** Integration tests use the SDK's `McpClient` over `HttpClientTransport` with the `WebApplicationFactory` client, against the shared emulator fixture. A small test helper owns client creation, so each test is a tool call and assertions.

## Dependency graph

```
Settings (McpEnabled, McpToken, McpAllowedHosts) + package
    └── Endpoint skeleton: AddMcpServer, MapMcp when enabled, server identity, log cap      [28]
          ├── Request guard: Host, Origin, token                                           [29]
          └── Tool foundation: ToolArguments, ToolErrorFilter, MCP test helper             [30]
                ├── list_entities                                                          [30]
                ├── peek_messages  ◄── IMessageService.PeekDetailsAsync, body forms        [31]
                │        ── Checkpoint H: read-only server, tried with a real agent ──
                └── Write tools registered when not read-only                              [32]
                      ├── send_message                                                     [32]
                      ├── purge                                                            [33]
                      └── resend_dead_letter
                            ├── Dead-letter selection in IMessageService                   [34]
                            └── Message ID modes: automatic, new, keep with verification   [35]
                                 ── Checkpoint I: all five tools ──
Compose overlay, README, docs/mcp-server.md, CLAUDE.md                                     [36]
Container job exercises /mcp                                                               [37]
                                 ── Checkpoint J: release 1.1.0 ──
```

Task 29 and tasks 30 to 31 both depend only on 28. The guard goes first on purpose: no tool that returns message bodies exists before the endpoint is protected.

## Phases

### Phase 8a: Guarded endpoint and read tools (tasks 28–31)

**Checkpoint H**
- [x] `dotnet test --filter "FullyQualifiedName~Mcp"` green from a fresh clone; code inspection clean
- [x] With the endpoint off, the explorer behaves as before phase 8 (1.0.0 plus the re-send fix) everywhere else, and every method on `/mcp` answers 404 (before, a POST there reached the Razor components' catch-all, which answered 400)
- [x] Risks R14, R16, R17 and R21 have a recorded outcome in this file (also R19 and R20)
- [x] A real agent connects: the server is registered in Claude Code against the local stack, lists entities and reads a dead letter's reason and body (success criterion 1); the result of R15 is recorded. Waits for the maintainer (morning).
- [x] Maintainer review

### Phase 8b: Write tools (tasks 32–35)

**Checkpoint I**
- [x] Success criteria 2, 3, 4 and 5 pass against the local stack with a real agent. Waits for the maintainer (morning); the same behaviour is proven by the integration tests.
- [x] In read-only mode the agent sees two tools. Waits for the maintainer; `McpReadOnlyTests` prove it with the SDK client.
- [x] The full suite passes three times in a row; no log line contains a message body with the level set to Trace (every write tool has a Trace-level log test)
- [x] Maintainer review

### Phase 8c: Documentation and container check (tasks 36–37)

**Checkpoint J: release 1.1.0**
- [x] All 8 success criteria of phase 8 pass (2 to 7 and 8 proven locally; 1 to 5 with a real agent and 7 in CI wait)
- [x] CI green on the pull request, including the container job's MCP step (proven locally the way CI runs it)
- [x] The README registration command works as written against the published `1.1.0` image
- [x] Release pull request merged by the maintainer; image tags `1.1.0`, `1.1`, `latest`

## Parallelization

Written for one session at a time. If split:
- Task 29 (guard) and tasks 30 to 31 (read tools) only share the endpoint registration from task 28.
- Task 33 (purge) is independent of tasks 34 to 35 (re-send) once task 32 is done.
- Task 36 (documentation) needs the final tool shapes, so it comes last; task 37 needs the compose pass-through from task 36.

## Risks and mitigations

| # | Risk | Impact | Mitigation | Retired in |
|---|---|---|---|---|
| R14 | The MCP package breaks the locked restore or the Docker restore layer (as the web-assets reference did in task 12), or the chiseled image | Medium | Task 28 regenerates the lock files, builds the image and checks its health, not only the local build. | Task 28 |
| R15 | A third-party client (Claude Code) behaves differently from the SDK's own client, which is all the spike used: handshake, headers, how a token is sent | Medium | Checkpoint H tries a real agent before any write tool is built. Fallback: adjust transport options, record the client's requirements in the docs. | Checkpoint H |
| R16 | The output schema cannot express a body that is arbitrary JSON, or the SDK rejects the result against its own schema | Medium | Task 31 starts with the result record and a test for the three body forms. Fallback: the JSON body as a string field plus a `bodyIsJson` flag. | Task 31 |
| R17 | Optional entity parameters (`queue`, or `topic` with `subscription`) and the SDK's generic argument errors make the tools hard for an agent to use | Medium | `ToolArguments` validates and names the offending argument; task 30 tests the messages an agent would see, including every wrong combination. | Task 30 |
| R18 | Tests that wait for a duplicate-detection window are slow or flaky | Low | A 20-second window on dedicated entities; one test waits for it, the rest stay inside it. The re-send fix (merged after 1.0.0, shipping in 1.1.0) already runs such tests. | Task 35 |
| R19 | The Host check refuses legitimate callers: another container using the service name, or a client that sends a port or IPv6 form | Medium | Host names are compared without the port; the allowed list is a setting; tests cover `localhost`, `127.0.0.1`, `[::1]`, with and without port, and a service name. | Task 29 |
| R20 | The SDK's attributes or generated code trip the analyzers or the code inspection | Low | Task 28 runs the inspection on the first tool-less build; fixes at the cause, as the rule says. | Task 28 |
| R21 | A logging configuration lowers an SDK category to Trace despite the cap, because the most specific logging rule wins | High (message bodies in logs) | Task 28 implements the cap so that configuration cannot override it and proves it with a test that sets the exact category to Trace. If the logging filter rules cannot guarantee it, the cap is enforced in a logger provider wrapper instead. | Task 28 |
| R22 | A cancelled tool call (the agent disconnects) leaves messages locked or half re-sent | Medium | The service rules from 1.0.0 apply unchanged; tasks 33 and 35 each have a cancellation test through the MCP client. | Tasks 33, 35 |

### Outcomes (phase 8a)

- **R14, retired (task 28).** `ModelContextProtocol.AspNetCore` 2.4.0 restores in locked mode in all three projects after `dotnet restore --force-evaluate` (transitive: `ModelContextProtocol`, `ModelContextProtocol.Core`, `Microsoft.Extensions.AI.Abstractions`). The Docker image builds with the locked restore layer unchanged (13 s with cached base images), runs on the chiseled runtime, reports `healthy` in about 8 s, and answers `POST /mcp` with server info `servicebus-emulator-explorer` `1.0.0`. The version now comes from `version.txt` through `<Version>` in `Directory.Build.props` (only when the file exists); the Dockerfile copies `version.txt` after the restore layer, so a release does not invalidate it.
- **R16, retired (task 31), no fallback.** `peek_messages` has a real output schema (`type: object` with `messages`); `bodyJson` is a `JsonElement?`, which the schema allows as any JSON. Objects with nested arrays, numbers, booleans and null, a text body and a binary body all round-trip through the SDK client as structured content plus the same JSON as text.
- **R17, retired (task 30).** `ToolArguments` names the offending argument for every wrong entity form (none, queue with topic or subscription, topic alone, subscription alone, blank values) and for every range (`subQueue`, `maxCount`, `fromSequenceNumber`, `maxBodyBytes`). `ToolErrorFilter` returns these messages unchanged (no "An error occurred invoking" prefix), and also turns an unknown entity and an unreachable emulator into error results with the fix. `ToolArgumentException` derives from `Exception`, not `ArgumentException`, which would append "(Parameter 'x')" to the message.
- **R19, retired (task 29).** Hosts are compared without port and without case through `HostString`; tests cover `localhost`, `127.0.0.1` and `[::1]` with and without port, upper case, near misses (`localhost.evil.example`, `127.0.0.2`, `[::2]`), a service name refused by default and accepted once added to `Explorer:McpAllowedHosts`, and a setting entry written with a port. The UI, `/health/live` and `/health/ready` answer the same behind a foreign host.
- **R20, retired (tasks 28 to 31).** Two findings, both fixed at the cause: `HttpServerTransportOptions.EnableLegacySse` is obsolete in 2.4.0 (MCP9004, an error under warnings-as-errors), so it is not set; stateless mode leaves `/sse` and `/message` unmapped, which a test proves. The inspection flags the positional properties of the tool result records as never accessed; they are read by the JSON serializer through reflection, so `.editorconfig` turns that one inspection off for `Mcp/Models/*.cs` only, with the reason.
- **R21, retired (task 28), with the fallback.** Filter rules cannot guarantee the cap: a provider-specific rule (`Logging:<Provider>:LogLevel:<category>`) beats any rule added in code. The cap is in a logger factory decorator (`McpLogging.AddMcpLogCap`) that wraps every logger of a `ModelContextProtocol*` category and drops anything below Debug, whatever the configuration or provider. Proven by a unit test and by an integration test that sets `ModelContextProtocol.Server.McpServer` to Trace globally and for the capturing provider, calls a test tool returning a marker, and finds Trace entries from other categories, Debug entries from the SDK, and no marker. With the cap removed the same test fails (the SDK logs the result at Trace). The peek log test does the same for a body and a property value.

### Outcomes (phase 8b)

- **R22, purge part, retired (task 33).** A client that gives up on a `purge` call through the MCP client cancels the tool's token on the server: the service stops between messages and logs what it removed "before it was cancelled". A peek right after finds exactly the messages it did not remove (peek also shows the ones still locked from the stopped batch, which come back when their lock expires, as the UI says). Over the in-process test server the client sees the abort as an `HttpRequestException` or an `OperationCanceledException`; both are accepted.
- **R22, re-send part, retired (task 35).** A client that gives up on a `resend_dead_letter` call over 60 dead letters cancels the tool's token; the service finishes the message it had started, stops between messages and logs how many it re-sent "cancelled before the rest". Right after, every selected message is in exactly one place (on the queue or still dead-lettered, never both, none lost), the number on the queue equals the logged count, and a second call re-sends the rest at once: the messages received but not processed were released, so nothing is left locked.
- **R18, retired (task 35).** The message ID tests run on a dedicated queue with a 20-second window (`mcp-resend-ids`). Only one test waits for the window (25 seconds) to prove that keeping the ID after it re-sends with the original ID; the others stay inside it, including the one that proves a kept ID inside the window is reported as `droppedAsDuplicate` while the dead letter stays. The keep-ID check peeks the queue for up to 10 seconds for a message with that ID that was not there before the send. Refusing `newMessageId` false on a topic with duplicate detection reuses the re-send fix's fixture topic `resend-dedup-topic`, because the refusal happens before anything is read or changed.

### Outcomes (phase 8c)

- No new risk. R15 (a third-party client) still waits for the maintainer's real-agent check.
- A latent bug from before phase 8 surfaced in the full runs of task 37 (6 of 6) and is fixed: after a cancelled purge or re-send, closing the receiver drains its AMQP link, and on the emulator that drain can time out after 10 seconds. The `TimeoutException` came out of `DisposeAsync`, outside the service's handling, so the UI (or an MCP client) got an error instead of "stopped after N". The receiver of a purge or re-send is now closed through a lease that logs a failed close and lets the locks expire; red-first unit tests cover both paths. Peeks are unaffected (they take no receive credit).
- Found while checking the compose file: `docker compose`, run from the repository root, loads the hand-made environment file by itself, also for `config`. Every compose command in agent runs therefore passes `--env-file /dev/null`; the proposed CLAUDE.md rule is in the 8c report.
- The container job's MCP step (task 37) was proven locally the way CI runs it, under its own compose project and with generated secrets: off 404; on with a token 200 for initialize and `tools/list` (five tools), 401, 403 for a foreign host and for a foreign origin, 405 for GET. `actionlint` is not installed on the maintainer's machine; the workflow checker passed.

### Outcomes (real-agent check)

- **R15, hit and fixed.** In the maintainer's check, Claude Code rejected `purge` ("data must have required property 'note'") and `peek_messages` ("... 'nextSequenceNumber'") on an empty dead-letter queue; `list_entities` worked only because its call counted. Cause: the generated output schemas list every result field as required (nullable ones typed with `null`), while the SDK's default serializer options (`McpJsonUtilities.DefaultOptions`, `WhenWritingNull`) leave nulls out. The SDK's own client, which all tests used, does not validate `structuredContent` against `outputSchema`. Fix: the tools are registered with the SDK options plus `DefaultIgnoreCondition = Never` (`McpEndpoint.ToolSerializerOptions`), so nulls are written and the text block, which mirrors the JSON, matches. Input and output schemas are byte-for-byte unchanged. `ToolOutputSchemaTests` (queue `mcp-schema`, the emulator's 50th and last entity) checks every tool's result against the schema from `tools/list` with a hand-written walker (`required` at every level, `type`, `$ref`, `items`, `additionalProperties`, `pattern`, `date-time`); it failed 6 of 10 cases before the fix, each on exactly the null fields. The rest of R15 (handshake, headers, token) waited for the maintainer's rerun.
- **Rerun with the fix, without a token: passed.** Claude Code, registered over HTTP against the local stack, listed the entities and found the two dead letters in `orders-expiring` with reason `TTLExpiredException` and their bodies; re-sent the one whose `order.id` is `A-1` (same message ID, removed from the dead-letter queue); and purged the dead-letter queue (1 removed). No schema errors. R15 is retired for handshake and headers. Still to try with a real agent: the token header and read-only mode showing two tools; both are proven by the integration tests and the container check.

### Outcomes (review before merge)

- **Compose overlay.** `docker-compose.explorer.yaml` published the explorer on every interface while the README snippet bound `127.0.0.1`; with the endpoint on and no token another machine could call tools by sending `Host: localhost`. The overlay now publishes on `127.0.0.1`. The container job and `scripts/check-mcp-endpoint.sh` call `localhost` and are unchanged; not run in this round (no compose runs), checked by reading.
- **Non-JSON posts, not reproduced, nothing changed.** The suspicion was that a `text/plain` POST from a page on another localhost port (which passes the Origin check and needs no preflight) reaches a tool when no token is set. It does not: the SDK maps the endpoint for `application/json` only, so routing refuses `text/plain`, form and multipart posts before the guard (400 through the status code pages), a POST without a content type fails in the SDK (500, an unhandled-exception log entry that names only the content type), and a preflight gets no CORS grant. Kept as regression tests (`McpEndpoint_never_handles_a_post_that_is_not_json`, `McpEndpoint_grants_no_cross_origin_preflight`); the spec says where a 415 check would go if an upgrade changes this.
- **Start-up warning.** With the endpoint on and no token the explorer logs one warning naming the setting.
- **Token comparison.** `FixedTimeEquals` returns at once on a length difference, so the comparison now runs on SHA-256 digests of both sides. No test can show a timing difference; the existing token tests (wrong, longer, shorter, empty) cover the behaviour.
- **Deeply nested JSON body, reproduced and fixed.** A body nested 60 levels made `peek_messages` end without a reply ("Streamable HTTP POST response completed without a reply"): the body parsed (limit 64) but the result serializer, also limited to 64, nests it further. JSON deeper than 48 levels is now returned as `bodyText`.
- **Small corrections.** A body that is the JSON literal `null` came back with all three body fields null; it is now `bodyText` "null". `scheduledEnqueueTimeUtc` took "10:30", "12/02/2026" and times without an offset through `DateTimeOffset.TryParse`; it now takes ISO 8601 with `Z` or `+hh:mm` only and names the format. `messageIdMode` is mapped explicitly. The guide now says that `resent` includes `resentOriginalKept`, that purge `complete` is false for a stopped call, that `bodyValue` "null" matches a JSON null, and how `timeToLive` is written.
- **Re-send and purge outcomes, reproduced with substitutes and fixed.** (1) An error from a later receive or peek threw away the outcomes of messages already re-sent, and the count of a purge; both now stop, return what was done and say they stopped on an error (new `Error` text on `ResendResult` and `PurgeResult`; the tool contracts are unchanged, `note` carries it). An error before anything was done is still thrown. (2) False `notFound`: a selected message that stayed dead-lettered (failed send, dropped duplicate, failed verification) was abandoned at once, came back in the next batch, ended the pass as "came round again", and every later selected message was reported `notFound`. Such messages are now held until the pass ends. (3) `notFound` is reported only after a peek at the sequence number finds nothing; a message still there is `notProcessed` with the reason. The after-empty-receive check uses the same exact peek instead of the first 1000 messages. (4) With a verified kept ID, dead letters are received one at a time, so no lock waits behind another message's 10-second verification. Not covered by a test: the 30-second stall with a message locked by another receiver (the reporting after it is the same code as the tested wrap case), and a real lock expiry on the emulator. Known limit, documented: a kept-ID call that outlasts the lock duration ends when a held message comes round, with the rest `notProcessed`.
- **Options and the token.** The options record's generated `ToString()` printed the token; it now prints only whether one is set. A token with whitespace at either end passed validation but could never match (header values are trimmed); it now stops the explorer at start-up, naming the setting. `SentMessage` moved to its own file, which gives `OutgoingMessage` its summary back.
- **Log tests were not vacuous, and now say so.** In the three tool log tests the capture provider does receive Trace entries (from ASP.NET Core categories), Debug and Information entries of `ModelContextProtocol.Server.McpServer` (never below Debug, because of the cap) and the tools' own Information lines. Only the peek test asserted that; all three now assert it through `ShouldHaveCapturedAtTrace`.
- **Cancel tests no longer race the emulator.** The three tests that stop a purge or re-send midway cancelled on a timer (300 or 400 ms). They now cancel at an exact point: the service logs a Debug line after each purge batch and after each re-sent message, and the test cancels on the thread that writes the first such line; for the MCP tests that thread also waits until the server has seen the request abort (`ClientGivesUp`). The direct purge test now asserts exactly 100 removed and cancelled, instead of accepting a purge that finished.
- **Re-send confirmation.** Opening it set no busy flag, so a double click read the admin API twice, and it cleared the previous action's result before the dialog opened, so cancelling lost it. It now ignores a second click while reading, disables the buttons meanwhile, and leaves the previous result until the re-send is confirmed.
- **Unexpected exception while handling one message (found in the review of this round).** The message was taken out of the wanted set before its handling, so an exception outside the handled failures left it with no outcome: building the result threw `KeyNotFoundException`, the earlier outcomes were lost and its lock was not released. It is now reported as failed with a "not known, check the queue" text, released at the end, the pass stops, and the result building has a fallback for a missing outcome. Reproduced with a logger that throws inside the handling.

## Outside this plan

- The release itself (merging the release pull request) and branch protection on `main`: the maintainer's.
- Issue #3 (`actionlint` in CI) and issue #5 (sample queue with duplicate detection): separate small pull requests. Issue #5 is useful before checkpoint I, because the manual check of success criterion 3 needs such a queue.
- A stdio transport, OAuth, resources and prompts: out of scope in the spec.

## Order and commits

- One commit per task with the suggested message, made by the control session after review, on `feat/mcp-server`. The maintainer pushes.
- One pull request for the phase, merged with a merge commit so each tool has its own changelog line. The `feat:` commits make the release 1.1.0.

## Open questions

None.

---

# Implementation Plan: Phase 9, navigation, links and settings (release 1.1.0)

Requirements: [`spec.md`](spec.md), section "Phase 9: Navigation, links and settings (release 1.1.0)". Tasks: [`todo.md`](todo.md), section "Phase 9".

## Overview

Replace the header and the Queues/Topics tab strip with one navigation bar, give every tab and open message its own URL, link the counts, tighten the list pages, add a settings panel and a copy button for the body. The work is 11 tasks (38 to 48) in four steps: bar and list pages, URLs and count links, settings and copy, then documentation. It is UI only: no service, MCP tool, setting on the server or package changes. Each task leaves `main`-quality code: formatted, inspected, built from a fresh clone and tested.

## Architecture decisions

- **Two list pages from one.** `Namespace.razor` becomes `Queues.razor` (`/` and `/queues`) and `Topics.razor` (`/topics`). Each loads only what it shows, so the Topics page no longer counts 41 queues by peeking.
- **The bar lives in the layout and gets its numbers from shared state.** `EntityCountState` (scoped, one per browser tab) holds the queue and topic counts and raises an event. A list page writes to it after loading; the bar reads once on first render when nothing is there yet. The bar never peeks: the numbers are entity counts from the admin API.
- **The tab is a route, not component state.** `Explorer.razor` gets two more routes ending in `/dead-letter`. Switching the tab calls `NavigationManager.NavigateTo`; the active tab is derived from the route in `OnParametersSet`. Blazor reuses the page instance between routes of the same component, and the page already keeps its state while the entity is unchanged, so both grids stay loaded (confirmed by a spike in task 41).
- **The open message is a query parameter.** `[SupplyParameterFromQuery(Name = "message")]`; selecting and closing navigate with `replace: true`, so Back leaves the entity instead of walking through every message looked at.
- **Links are anchors.** Count cells and bar items render `<a href>` through one small `CountLink` component and plain markup; nothing navigates from `@onclick` except the tab switch, which mirrors a real link's target.
- **Theme through the library.** Fluent UI Blazor 5 has `ThemeService.SetThemeAsync(ThemeMode)`, which also remembers the choice in local storage. The settings panel calls it; the app does not write its own theme code beyond the pre-paint background in `App.razor`.
- **One settings service, one small script.** `UiSettings` (scoped) holds time display, default page size and the browser's time zone, loaded once per circuit through `wwwroot/explorer.js` (an ES module: local storage read/write, time zone, clipboard). Components read `UiSettings` and re-render on its change event. No build step.
- **One place formats a time.** A `TimeText` helper takes a `DateTimeOffset` and `UiSettings` and returns the shown text and the hover text; grid, detail panel and properties all use it.
- **Copy sends text the server already has.** The detail panel builds the full text (pretty JSON, text, or base64) and hands it to the clipboard function; the body is not logged on the way.

## Dependency graph

```
Queues.razor + Topics.razor, routes /, /queues, /topics; NavBar with links and current marker   [38]
    ├── Counts in the bar: EntityCountState                                                   [39]
    └── Compact list pages: one toolbar row, no heading, sticky header, ?filter=              [40]
             ── Checkpoint K: the maintainer looks at the bar and the lists ──
Explorer tab in the path: /dead-letter routes, tab switch navigates                           [41]
    ├── Open message in the URL: ?message=, note when it is gone                              [42]
    └── Count links on the Queues list and the Topic page                                     [43]
             ── Checkpoint L: every view has a link ──
explorer.js + UiSettings + settings panel with Theme                                          [44]
    ├── Time: Local (browser zone) or UTC, everywhere                                         [45]
    ├── Default page size                                                                     [46]
    └── Copy the message body (uses explorer.js)                                              [47]
             ── Checkpoint M: settings and copy ──
README, screenshots, spec project structure                                                   [48]
             ── Checkpoint N: release 1.1.0 ──
```

Tasks 39 and 40 depend only on 38. Tasks 42 and 43 depend only on 41. Tasks 45, 46 and 47 depend only on 44. Task 41 does not depend on 39 or 40.

## Phases

### Phase 9a: Bar and list pages (tasks 38–40)

**Checkpoint K**
- [x] Unit and integration tests green from a fresh clone; code inspection clean
- [x] `/`, `/queues`, `/topics` and every 1.1.0 URL answer 200
- [x] Measured in a browser at 1440x900: the first queue row starts at most 120 px from the top; the bar is one row at 1024 px
- [x] Maintainer looks at the bar and both lists in the browser, light and dark

### Phase 9b: URLs and count links (tasks 41–43)

**Checkpoint L**
- [x] The seven URLs of the spec's table open the view they name
- [x] In a browser: Back and Forward move between the two tabs; a copied dead-letter URL with `message` opens the same tab and message in a new browser tab; Cmd-click on a count opens a new tab
- [x] R23 and R24 have a recorded outcome in this file
- [x] Maintainer review

### Phase 9c: Settings and copy (tasks 44–47)

**Checkpoint M**
- [x] Theme, time and page size survive a reload and a restart of the explorer (browser check)
- [x] No light flash on reload with the dark theme chosen while the system is light (browser check)
- [x] Copy works on `localhost` for a JSON, a text and a binary body; R25 and R26 have a recorded outcome
- [x] Read-only mode still hides every write control; the MCP tests are untouched and green
- [x] Maintainer review

### Phase 9d: Documentation (task 48)

**Checkpoint N: release 1.1.0**
- [x] All five success criteria of phase 9 pass
- [x] CI green on the pull request
- [x] README shows the new screens; no screenshot contains real data
- [x] Maintainer merges the pull request, then the release pull request for 1.1.0, together with phase 8; image tags `1.1.0`, `1.1`, `latest`

## Parallelization

Written for one session at a time. If split:
- Tasks 39 and 40 touch the same two list pages: one after the other.
- Phase 9c can start before phase 9b is finished: tasks 44 to 47 touch the layout, `MessageGrid` and `MessageDetailPanel`, while 41 to 43 touch the explorer page and the count cells. Tasks 42 and 47 both edit `MessageDetailPanel.razor`: not at the same time.

## Risks and mitigations

| # | Risk | Impact | Mitigation | Retired in |
|---|---|---|---|---|
| R23 | Navigating between the explorer's two tab routes re-creates the page, so the grids reload and checked messages are lost | Medium | Spike first in task 41. Fallback: keep one route and put the tab in the query string, which is a spec change to ask the maintainer about | 41 |
| R24 | An entity name with a slash or one that ends in `dead-letter` is matched by the wrong route | Medium | Names stay escaped as one path segment; tests with `a/b`, `dead-letter` and `orders/dead-letter` as names against the route table | 41 |
| R25 | The chiseled runtime image has no time zone data, so the browser's zone name cannot be resolved on the server | Medium | Test in the container in task 45. Fallback: use the browser's current UTC offset for every shown time and label the setting with it, for example "Local (UTC+01:00)" | 45 |
| R26 | Fluent UI's theme service does not offer System, stores under its own key, or applies the theme after the first paint | Low | Check the 5.1.0 API in task 44. Fallbacks: map System to the operating system's preference in the script; keep the existing pre-paint background rule and extend it to the stored choice | 44 |
| R27 | With the heading gone, focus after navigation (`FocusOnNavigate` on `h1`) and screen-reader orientation break on the list pages | Low | Keep a visually hidden `h1` on the list pages; bUnit asserts it exists | 40 |
| R28 | A sticky column header does not work inside the grid's scroll container, or hides the first row | Low | Browser check in task 40. Fallback: leave the header as it is and record it; the 120 px measure does not depend on it | 40 |
| R29 | Existing page tests assert the old markup (tab headers, heading, breadcrumb text) and are rewritten carelessly | Medium | Each old assertion is moved to the test class of the page that now owns it or deleted with the reason in the commit body; the test count per area is compared before and after | 38 |
| R30 | A large body makes the copy call slow or exceeds a SignalR limit | Low | Test with a 256 KB body in task 47. Fallback: cap the copy at the size that works and say so next to the button | 47 |

## Outcomes

### Outcomes (phase 9a)

- **Task 38.** `Namespace.razor` became `Queues.razor` (`/`, `/queues`) and `Topics.razor` (`/topics`). The Topics page reads only the topics and counts nothing. `NavBar.razor` holds logo and name (one link), Home, Queues, Topics and the connection badge; all are `<a href>`, and the current area is marked with `aria-current="page"`, derived from the first path segment. Breadcrumbs link to `queues` or `topics`. All app URLs now come from one `Components/Hrefs.cs`: ReSharper reported every literal `href="queues"` as a missing file under `wwwroot`, and the helper also keeps the escaping of entity names in one place.
- **R29: retired.** Every assertion of `NamespacePageTests` (7 tests) is accounted for. Moved to `QueuesPageTests`: queue list with counts, namespace name, namespace name left out, case-insensitive filter, error bar, refresh not started twice. Moved to `TopicsPageTests`: topics with subscription count. Removed: "Queues (2)" and "Topics (1)" as tab headers (the tab strip is gone; the counts are asserted on the bar in `NavBarTests`) and the visible `h1` "Queues and topics" (replaced by the hidden `h1` tests of task 40). `TopicPageTests` asserted the not-found link "Back to queues and topics" with `href=''`; it now asserts "Back to topics" with `href='topics'`. Unit tests 368 before, 388 after task 38.
- **Task 39.** `EntityCountState` (scoped) is the only way the list pages read their entities, so one read gives the page its list and the bar its number. The bar reads on first render only the counts the current page does not read itself: on the Queues list only the topics, on the Topics list only the queues, elsewhere both. A read that runs while another caller arrives is shared. A failed read makes the count unknown again, so the label drops its number; the bar shows no error. bUnit asserts one `GetQueuesAsync` and one `GetTopicsAsync` when the Queues list opens with the bar, and the same for the Topics list.
- **Task 40.** Both list pages share `Shared/ListToolbar.razor`: filter, Refresh, auto-refresh, spinner, and the namespace name pushed to the end of the row. The filter lives only in the address (`[SupplyParameterFromQuery]`); typing navigates with `replace: true`, and an empty filter removes the parameter. The content area's top padding went from 1rem to 0.5rem and the toolbar's margins from 0.5rem/1rem to 0.25rem/0.5rem.
- **R27: retired.** Each list page keeps an `h1` with the class `visually-hidden`, so `FocusOnNavigate` still finds it; bUnit asserts it and that no visible `h1` or `h2` is left.
- **R28: built, not checked in a browser.** The list grids are no longer wrapped in `grid-scroll` (which made its own scroll container); the column header cells are `position: sticky; top: 0` against the layout's content area, which is the scroll container. Whether it sticks and does not cover the first row is open for the maintainer's browser check.
- **Open browser checks at the time:** first queue row at most 120 px from the top at 1440x900; the bar in one row at 1024 px; the sticky header; light and dark look of the bar. The estimate written here (about 120 px) was wrong: measured 148 px. See "Outcomes (review fixes)".

### Outcomes (phase 9b)

- **R23: retired, no fallback.** Spike: `ExplorerRouteTests` runs the app's real route table through the framework `Router` in bUnit, navigates from `queues/orders` to `queues/orders/dead-letter` and back, and asserts the same `Explorer` instance, the same two `MessageGrid` instances and one peek per sub-queue. `RouteView` renders the page by its type, so the routes of one component share the instance. The spike was written together with the task's code, not run before it; what it proves (instance reuse) is the framework's behaviour, not this code's. Because only the literal `/dead-letter` segment differs, no route parameter changes and Blazor does not call `OnParametersSet` on Back and Forward; the page therefore also listens to `LocationChanged` and takes the tab from the address there. `ExplorerPageTests` asserts that checked messages and the loaded page stay across a tab switch.
- **R24: retired.** Names are escaped as one segment (`Hrefs`), and the tab is told by the number of segments, not by the name: `Hrefs.IsDeadLetterTab` and the router tests cover `dead-letter`, `orders/dead-letter`, `a/b` as queue, topic and subscription names, and the not-found page for any other last segment.
- **Task 42.** The open message is `[SupplyParameterFromQuery] message`; the detail panel follows it. Opening and closing navigate with `replace: true`; the tab links carry no query, so a tab switch drops it. A value that is not a non-negative integer is ignored. The panel's note now reads "Message {n} is no longer here. It may have been received, moved or expired." One existing test, `Changing_the_queue_in_the_route_resets_counts_selection_and_messages`, changed only the route parameter while the address still held `?message=7`; it now navigates to the new queue's address first, as the router does.
- **Task 43.** `Shared/CountLink.razor` renders a count: "…" while loading, plain text for 0, otherwise a link (also for `1000+`) with an accessible name such as "3 dead letters of orders" (singular for 1). Sorting by a count column is asserted by clicking the grid's sort button.
- **Open browser checks:** Back and Forward across the two tabs; a copied dead-letter URL with `message` in a new browser tab; Cmd-click and middle click on a count.

### Outcomes (phase 9c)

- **Task 44.** Settings open from a "Settings" button at the end of the bar as a modal drawer from the right (`IDialogService.ShowDrawerAsync`); Escape and the Close button close it. `Services/UiSettings.cs` (scoped) holds theme, time and default page size, reads them once per circuit through `wwwroot/explorer.js` (local storage, prefix `explorer.`), and raises `Changed` so open pages redraw without a reload. A damaged stored value falls back to the default. The code of this task was written before its tests; the tests were added before the task was closed.
- **R26: materialized in part, fallback used.** Fluent UI 5.1.0 offers `ThemeMode.System` (follows the operating system, also later changes), but stores its choice under its own key `fluentui-blazor:theme-settings` and applies it in its startup script, after the first paint. The explorer keeps its own `explorer.theme` as the source of truth, sets the Fluent theme from it, and an inline script in `App.razor` sets `data-explorer-theme` on `<html>` before the first paint so the background matches the stored choice. The spec's storage line (N5) now names the Fluent key.
- **Task 45.** Times in the grid, the detail panel and the send dialog's result go through `Services/TimeText.cs`: Local shows the browser's zone with UTC as hover text, UTC shows UTC with the local time as hover text. Tests and code were written together.
- **R25: materialized, fallback in effect.** In the runtime image (`aspnet:11.0.0-resolute-chiseled`) `/usr/share/zoneinfo` is empty and `DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=true` is set, so an IANA name from the browser cannot be resolved. `UiSettings.ResolveZone` uses the zone when it resolves (local runs, tests) and otherwise a fixed zone with the browser's current offset, labelled for example "Local (UTC+01:00)". In the image, a time on the other side of a daylight-saving change is therefore off by the change. A full fix is a base image with time zone data (the `-extra` variant), which is a base-image change for the maintainer to decide.
- **Task 46.** The default page size (10, 25, 50, 100; default 25) applies to the first peek of a grid; changing the page size on a page does not change the setting, and changing the setting does not reload a grid already shown.
- **Task 47.** The detail panel has a Copy button next to the body description ("Copy as base64" for a body that is not valid UTF-8; none for an empty body). It copies the whole body, also when the display is truncated: pretty JSON, text, or base64. "Copied" or "Copy is not available on this address" shows in a `role="status"` span for two seconds. A script error is logged at Debug with its type only, because a script error message may quote the argument; a Trace-level test asserts that no log line contains the body.
- **R30: tested in bUnit, not in a browser.** A 256 KB body reaches the script call whole. The body travels from server to browser; SignalR's 32 KB receive limit applies to messages from the browser, and the reply is a boolean. No cap was added. Whether the browser copies 256 KB promptly is open for the browser check.
- **Open browser checks:** the three themes after a reload and after a restart of the app, and no flash of the wrong background; Local and UTC in the image (offset label); paste of a JSON, a text and a binary body copied from `localhost`; the 256 KB body; the refusal message on a plain-HTTP address other than `localhost`.

### Outcomes (review fixes)

- **Send dialog.** The time is typed in UTC, so the confirmation names its form: "… for 2026-12-02 18:00:00 UTC." with the UTC setting or while the browser zone is unknown, and "… for 2026-12-03 03:00:00 local time (2026-12-02 18:00:00 UTC)." with Local.
- **One owner for the script module.** `Services/BrowserScript.cs` (scoped) imports `explorer.js` once per circuit and is the only place with the fail-soft catch list; a script error is logged at Debug with the function name and the exception type, never the arguments or the script's message. `UiSettings` and the detail panel's Copy call it; no component holds an `IJSObjectReference`.
- **Leaving an explorer page bounced back (bug).** While the page was torn down, the tabs reported tab changes and `SwitchTab` navigated, so a click on Topics, Queues or Home from a queue or subscription ended back on it. `Hrefs.TabOf` tells whether an address is one of this entity's two tab URLs; `SwitchTab`, opening and closing a message navigate only then, and a location change to another page leaves the tab as it is. Explorer page tests now render at the page's own address, as the router does. Browser: after the click the URL is `/topics` with exactly one history push.
- **Sticky header gap.** The content area (the scroll container) has no top padding, so the header sticks at its top edge and no row shows between the bar and the header; the header background is opaque in light and dark.
- **Bar.** Settings is a gear icon (`Icons.Regular.Size20.Settings`, icon-only, accessible name and title "Settings"); Home stays text. The links keep the bar's text colour on hover, focus and visited; hover and keyboard focus show a translucent background, and the current page's underline uses the text colour.
- **Settings panel.** The three settings are `FluentRadioGroup`s with Fluent's field labels (14 px regular, below the 20 px semibold title) and tighter spacing. The groups render once the stored settings are loaded: a group keeps the labels of its first render, so before this the time option showed "Local" without the zone in the browser (a bUnit test with a late zone answer covers it).
- **1024 px.** The queues grid fits: the name column's minimum is 6rem, a few fixed columns are 0.5 to 1rem narrower, and the content area's side padding is 1rem below 1100 px. Long names are cut with an ellipsis at that width; the full name stays in the cell's title.
- **First row measured, not estimated:** 128 px from the top at 1440x900 (was 148): bar 44, toolbar row 44 (the text field is 36 px with its own spacing), column header 40. The target of 120 px is not met: the grid writes `min-height: 40px` inline on header cells, and 5.1.0 has no parameter for it; overriding an inline library style with `!important` was left out.
- **Browser checks run (headless Chrome, read-only against the local emulator):** the control session's `check1.mjs`, `check2.mjs` and `check3.mjs` up to its theme step (that step targets the old native radio inputs); my own scripts for the header gap in light and dark, hover and focus colours, the gear button, the settings panel in light and dark, the zone label, keyboard order and arrow keys in the panel, theme Dark on a light system stored, applied at once and present at first paint after a reload, Escape, and the 1024 px width.

### Outcomes (Home, breadcrumbs and page size)

- **Home removed from the bar.** Logo and product name are the one link to `/`, which shows the Queues list with Queues marked current.
- **Breadcrumbs removed.** A queue explorer and a topic page have none; the bar's Queues and Topics lead back, and the topic page's not-found message keeps "Back to topics". A subscription explorer has one small link "Topic {topic}" above its heading. With the content area's top padding gone (sticky header), headings got their own 0.75rem top margin, so they do not touch the bar.
- **Default page size setting removed** (maintainer's decision, reverses task 46): no `DefaultPageSize` in `UiSettings`, nothing read from or written to `explorer.page-size` (an old value stays in the browser untouched), and the panel shows Theme and Time only. Every grid starts at 25. Tests removed with it: the panel's "Default page size offers the four sizes and stores the choice"; the grid's "first peek uses the default page size setting" (six cases), "changing the setting does not reload a grid already shown" and "changing the page size on the page does not change the setting". Replaced by: the first peek takes 25 also with an old stored value; an old stored value is neither read nor removed.
- **Page size reloads at once.** Changing a grid's Page size selector peeks from the start with the new size, through the same path as "Peek from start": the checked messages stay, as they do on "Peek from start" (only a reload after an action clears them). A change while a peek runs starts no second peek; the next peek uses the new size.

### Outcomes (toolbar and narrow windows)

- **Name filter** sized with the window: `clamp(12rem, 30vw, 24rem)` on the field (24rem at 1440 px, about 19rem at 1024, 15rem at 800); the toolbar stays one row at 1024 px.
- **Refresh** is an icon button (`ArrowClockwise`, subtle, title and accessible name "Refresh") on the Queues and Topics lists (shared toolbar) and on the topic page's own Refresh; it stays disabled while a load runs and the spinner stays.
- **Narrow windows.** The reported "only the Name column" did not reproduce in headless Chrome at 975 px: every column fitted, but the name column was squeezed to about 6rem. Below 1024 px the queues grid now keeps a minimum width of 65rem (name column about 12rem) and the content area, still the one scroll container, scrolls sideways; the column header keeps sticking under the bar, and the toolbar stays in view while the list scrolls sideways. Measured: at 975 and 800 px every column can be scrolled to and the header sticks at 44 px; at 1024 and 1440 px nothing changed (no sideways scroll, header at 44 px). The Topics list fits at 800 px and is unchanged.

## Outside this plan

- A density setting, an overview page, a Scheduled tab, sort order or page size in the URL: out of scope in the spec.
- Issues #3 (`actionlint` in CI) and #5 (sample queue with duplicate detection): separate small pull requests.
- The release itself and closing issue #9: the maintainer's.

## Order and commits

- One commit per task with the suggested message, made by the control session after review, on `feat/navigation-links-settings`. The maintainer pushes.
- One pull request for the phase. The `feat:` commits, with a merge commit or a squash, went into the 1.1.0 release pull request, together with phase 8.

## Open questions

None. The two questions the spec left for the plan are risks R23 and R26, each with a fallback.

---

# Implementation Plan: Phase 10, dead-letter action

Requirements: issue #21 until task 49 writes them into [`spec.md`](spec.md) as "Phase 10: Dead-letter action". Tasks: [`todo.md`](todo.md), section "Phase 10".

## Overview

Let a developer, and an agent through MCP, move the messages at the front of a queue or subscription to its dead-letter queue with a reason and description they choose. The action works only when the selected messages are the first receivable ones; otherwise it refuses and says how many messages are in front. That covers the test case it is for (send a message, dead-letter it) and never has to put other messages back. The work is 5 tasks (49 to 53): the spec section, the service with its integration tests, the UI action, the MCP tool with its guide, then README and project page. No package, setting, base image or workflow change; the only script change is the tool count in `scripts/check-mcp-endpoint.sh`. The re-send code is not touched.

## Architecture decisions

- **Front of the queue only.** `IMessageService.DeadLetterAsync(entity, sequenceNumbers, reason, description, ct)` first peeks the active sub-queue and checks that the selected messages are exactly its first receivable ones (scheduled and deferred messages are skipped: they cannot be received). If not, it refuses with `WriteRefusal.NotAtFront` before anything is received, and the text says how many receivable messages are in front. A selected scheduled or deferred message is refused with `WriteRefusal.NotReceivable`. No message content in that text.
- **Receive exactly as many as selected.** The pass receives N messages for N selected and dead-letters each with `DeadLetterMessageAsync`. It is its own small method: it uses the existing private helpers (`PeekRawAsync`, `ReceiverLease`, `AbandonQuietlyAsync`) and leaves `ResendPassAsync` as it is.
- **The queue can change between the peek and the receive.** A consumer of the developer's app may take a selected message (reported as not found), or the receive may return a message that was not selected. Such a message is put back at once and listed in the result as released, with the note that this raises its delivery count by one. This is the only side effect left, and only in that race.
- **Outcomes per selected message:** dead-lettered, not found, failed (with the reason), not processed (cancelled or stopped on an error). Cancellation is honoured before a batch is received; a received batch is finished, so no message is left locked.
- **Forwarded dead letters.** When the entity forwards its dead-lettered messages, the result says where they went, because they will not show on its Dead-letter tab.
- **Reason and description are validated in `WriteGuard`.** Reason required, description optional, both with a length cap set in the spec; `WriteRefusal.InvalidDeadLetterReason`. Default reason `DeadLetteredByExplorer`, one constant for the UI and the tool.
- **Reason and description are content.** They never reach a log line or an exception message; the Trace-level log tests cover them.
- **Selectors are shared.** `DeadLetterSelector` becomes `MessageSelector` (internal name only; nothing the MCP server exposes is renamed). The tool finds matches by peeking the active sub-queue, then calls the same service method, so the front rule is enforced in one place.
- **UI reuses what exists.** `MessageGrid` already has the checkbox column and `ConfirmDialog` already takes child content. New: rows that cannot be received (scheduled, deferred) are not checkable, and the dialog shows the Reason and Description fields.
- **The tool follows the write-tool rules.** `dead_letter_message` in `WriteTools.cs`, all four hints (changes state, not destructive, not idempotent, closed world), removed in read-only mode like the others, a result record with every field always present. The read tools' descriptions and the guard's refusal texts name the new action.

## Dependency graph

```
Spec section "Phase 10"; plan and tasks committed with it                                  [49]
             ── Checkpoint O: maintainer approves the spec and the two ask-first items ──
    └── Service: DeadLetterAsync (front rule, pass, guard) + integration tests           [50]
            ├── UI: select on the Messages tab, Dead-letter dialog, outcomes             [51]
            └── MCP tool dead_letter_message + selector + guide + container check        [52]
             ── Checkpoint P: both paths work against the local stack ──
README, project page, spec structure lines                                                [53]
             ── Checkpoint Q: merge ──
```

Tasks 51 and 52 depend only on 50. Both read `IMessageService.cs`; 52 adds the selector overload to it.

## Phases

### Phase 10a: Spec (task 49)
Nothing is built before checkpoint O.

### Phase 10b: Service, UI and tool (tasks 50–52)
The service with its integration tests first, then the two front ends on top of it.

### Phase 10c: Documentation (task 53)
README and the project page change together. The MCP guide changes in task 52, with the tool.

## Parallelization

Written for one session at a time. If split: 51 and 52 can run in parallel after 50.

## Risks and mitigations

| # | Risk | Impact | Mitigation | Retired in |
|---|---|---|---|---|
| R31 | The emulator's receive order differs from its peek order, so the front check passes but other messages are received | Medium | Integration test: five messages, the first two selected, the other three keep delivery count 0. If the order differs, the unselected message is released and reported (the race path), and the finding goes to the maintainer before task 51 | 50 |
| R32 | A long reason or description is refused or cut by the emulator without a clear error | Low | Integration test round-trips 4096 characters for each (the SDK's limit, set in the spec); if the emulator refuses or cuts them, the finding goes to the maintainer before the cap is lowered | 50 |
| R33 | The developer's own consumer takes a selected message between the peek and the receive | Low | Reported as not found; test completes a selected message from a second receiver first | 50 |
| R34 | An empty receive while the selected messages are still there (the emulator lags after heavy work) | Low | Retry while a peek still finds a selected message, up to `StallLimit`, like purge and re-send | 50 |
| R35 | A sixth tool breaks the container check or the read-only test | Low | `check-mcp-endpoint.sh` expects six in task 52, run locally; the read-only count stays two | 52 |
| R36 | The refusal "not at the front" reads as a bug in the UI | Low | The text names the number of messages in front and what to do (select them too, or receive or purge them); the dialog says the rule before confirming | 51 |

## Outcomes

### Outcomes (task 50)

- R31 retired: on emulator 2.0.1 a receive hands out messages in peek order. Of five messages the first two were dead-lettered and the other three kept delivery count 0.
- R32 retired: a reason and a description of 4096 characters each round-trip unchanged.
- R33 retired: a selected message another receiver completed first is reported as not found, the rest is dead-lettered.
- R34: the retry after an empty receive is in the code as planned; no test produces the lag on demand.
- **The emulator allows 50 queues and topics together, and the fixture was at exactly 50.** Only one queue was added (`dead-letter-action`); the slot came from `purge-sessions`, whose one refusal test now uses `resend-sessions` (already shared with the MCP list test). Therefore the cases that would have needed more entities are unit tests with a substituted client (`DeadLetterPassTests`): forwarded dead letters, the subscription address, a message received in the race, a refusing broker, cancellation. The subscription case against the emulator comes with the tool in task 52, on `mcp-write-topic`.
- The failure text of a refused dead-letter call names the broker's failure reason or the exception type, not the exception's message: the message is not known to be free of the reason text.
- Found, not changed: `SendMessage_refuses_a_limit_before_the_broker_is_called` ("too-large") fails on a machine whose region formats numbers with a point (`307.236`), because `WriteGuard` formats the size with the current culture. CI is not affected. The new texts of this task use plain digits.
- Found, not changed: the integration tests read `EXPLORER_MCP_TOKEN` from the shell, so with that variable set every MCP test gets 401. Run them with the variable unset.

### Outcomes (tasks 51 and 52)

- Task 51: the dialog uses native inputs, so the text is checked as it is typed and Confirm is disabled while it is invalid. `ConfirmDialog` got an optional `ConfirmDisabled`; `MessageGrid` an optional `CanCheck`. A refusal by the service does not reload the tabs, so the selection stays.
- Task 52, R35 retired: `scripts/check-mcp-endpoint.sh on` passes against the explorer run from source with six tools; the read-only list stays at two.
- Task 52: the tool's integration tests share the queue `dead-letter-action` with the service's tests (the 50-entity limit) and use `mcp-write-topic` for the subscription case, which they empty before and after.
- Task 52: `resend_dead_letter` is unchanged, including the hint of its missing-selector error; the new tool's hint says `peek_messages shows them.`
- Checked against the local stack through `/mcp`: with two messages on `orders`, dead-lettering the second was refused with "1 message is in front", the first was dead-lettered, `resend_dead_letter` brought it back, and both sub-queues were purged afterwards. The queue page renders the "Dead-letter selected (0)" button.
- Still open for the maintainer: clicking through the dialog in a browser (checkpoint P).

## Outside this plan

- Dead-lettering a message from the middle of a queue. It needs other messages to be received and put back, which raises their delivery counts and can make the broker dead-letter them. It can be added later without a breaking change: the same tool and button would then accept what they refuse now.
- Dead-lettering scheduled or deferred messages, and session-aware receive: out of scope in the spec.
- Closing issue #21 and releasing: the maintainer's.

## Order and commits

- Branch `feat/is-21-dead-letter-selected-messages`, made by the maintainer. One commit per task after review.
- The edits already in `tasks/spec.md`, `tasks/plan.md` and `tasks/todo.md` (uncommitted on `main`) move to that branch and are committed in task 49.
- One pull request for the phase.

## Open questions

None.

---

# Implementation Plan: Phase 11, Receive mode

Requirements: [`spec.md`](spec.md), "Phase 11: Receive mode". Tasks: [`todo.md`](todo.md), section "Phase 11".

## Overview

Add the portal's Receive mode to the explorer page: a switch next to Peek mode, a panel to receive the next messages in PeekLock or ReceiveAndDelete, and Complete, Abandon and Dead-letter on the locked ones. The page that received the messages holds their locks over one open receiver and lets go of them when it goes away. The work is 7 tasks (54 to 60): the spec, a spike against the emulator, the service in two slices, the UI in two slices, then README, project page and screenshots. No package, setting, base image, workflow or MCP change; the tool list stays at six.

## Architecture decisions

- **A handle, not a pass.** `IMessageService.ReceiveAsync(entity, subQueue, options, ct)` returns an `IReceivedBatch` (`IAsyncDisposable`). It owns one `ServiceBusReceiver` and the `ServiceBusReceivedMessage` objects, and exposes models only. Complete, Abandon and Dead-letter take sequence numbers and return one outcome per message. Purge, re-send and the phase 10 dead-letter keep their per-operation receivers and are not touched.
- **Receiving again goes through the handle** (`ReceiveMoreAsync`), so the held messages and the new ones share one receiver and one AMQP link.
- **Prefetch stays 0** on that receiver, set explicitly: with a prefetch the broker would lock messages the page never showed.
- **Dispose releases.** `DisposeAsync` abandons every message still locked and closes the receiver, on its own timeout and without throwing. A failed abandon is logged with the sequence number only; the lock then runs out by itself.
- **ReceiveAndDelete uses the same handle type** with nothing to settle: its messages have the status Removed from the start and its receiver is closed before the method returns.
- **Lock state comes from the message.** `LockedUntil` is copied into the model; the handle reports Lock expired when the broker answers `MessageLockLost`, and the UI turns a row on its own when the time has passed.
- **Dead-letter reuses phase 10's rules**: `WriteGuard.ValidateDeadLetterText`, the default reason, the forwarding target from the entity's properties. Failure texts name the failure reason or the exception type, never the exception's message.
- **`WriteGuard` is the gate.** `EnsureCanReceiveAsync` already refuses read-only mode and session entities; it gains the check of number and wait (`WriteRefusal.InvalidReceiveOptions`), and the two refusal texts that list the write actions name receiving too.
- **One component owns the handle.** `Explorer.razor` is already large, so Receive mode is its own component, `ReceiveView.razor` (panel, grid, actions, the handle). The explorer renders it instead of the tab's `MessageGrid` while the mode is on, keyed by entity and sub-queue: a tab switch, an entity change, the switch back to Peek mode and leaving the page all dispose the component, and its `DisposeAsync` disposes the handle. No separate release code per case.
- **The detail panel takes a message.** `MessageDetailPanel` loads by peeking today; it gets an optional `Detail` parameter and then shows that without a call, so a removed message can still be read.
- **One timer for lock expiry**, set to the earliest `LockedUntil` among the locked rows, disposed with the view. No timer per row and no polling.
- **Nothing in the URL, nothing stored.** The mode is a field of the page. `?message=` is not set in Receive mode.

## Dependency graph

```
Spec section "Phase 11"; plan and tasks committed with it                                   [54]
             ── Checkpoint R: maintainer approves the spec and its decisions ──
    └── Spike: ReceiveAndDelete, delivery counts, a held receiver, circuit retention        [55]
            └── Service: PeekLock receive, Complete, Abandon, release on dispose            [56]
                    ├── Service: Dead-letter on held messages, ReceiveAndDelete, lock lost  [57]
                    └── UI: switch, panel, received grid, detail, Complete and Abandon      [58]
                            └── UI: Dead-letter, ReceiveAndDelete, lock expiry   (needs 57) [59]
             ── Checkpoint S: every success criterion against the local stack ──
README, project page, screenshots, spec structure lines                                     [60]
             ── Checkpoint T: merge ──
```

## Phases

### Phase 11a: Spec and spike (tasks 54–55)
Nothing is built before checkpoint R. The spike answers the spec's open questions; an answer that contradicts the spec goes to the maintainer and into the spec before task 56.

### Phase 11b: Service (tasks 56–57)
The handle with its integration tests. After 56 a locked message can be received, completed, abandoned and released from a test.

### Phase 11c: UI (tasks 58–59)
After 58 the main path works in a browser: receive in PeekLock, read, complete or abandon, leave. 59 adds the rest.

### Phase 11d: Documentation (task 60)
README and the project page change together; screenshots in light and dark.

## Parallelization

Written for one session at a time. If split: 57 and 58 can run in parallel after 56 (57 touches the service and its tests, 58 the components); 59 needs both.

## Risks and mitigations

| # | Risk | Impact | Mitigation | Retired in |
|---|---|---|---|---|
| R37 | Emulator 2.0.1 does not support ReceiveAndDelete, or behaves differently from Azure | High | Spike first. If it fails, ReceiveAndDelete is replaced by receive-then-complete under the same name in the UI, after the maintainer agrees | 55 |
| R38 | Delivery counts after an abandon or an expired lock differ from Azure on the main sub-queue (they do in the dead-letter sub-queue) | Medium | The spike records the values; the panel's text and the spec say what the emulator does and what Azure does | 55 |
| R39 | A receiver that stays open for minutes is closed by the SDK or the emulator (idle link), and settling then fails | Medium | Spike: hold a lock for most of the lock duration, then complete. If the link drops, the outcome is Lock expired with its text, which is already a specified state | 55 |
| R40 | The release does not run when the page goes away: Blazor disposes components of a dead circuit late, or `DisposeAsync` is cut short | Medium | The release is fire-and-finish on its own timeout, independent of the circuit; bUnit test disposes the view and asserts the handle was disposed; browser check at checkpoint S (close the tab, the message is back after at most the lock duration). The lock's own expiry is the fallback and the spec says so | 58 |
| R41 | The expiry timer renders after the component was disposed, or navigates during teardown (the fault fixed in #14) | Medium | Timer disposed first in `DisposeAsync`; callbacks check a disposed flag before `InvokeAsync`; bUnit test with a fake time provider | 59 |
| R42 | Two receives on one handle overlap (double click), or an action runs while a receive waits | Low | The view's busy flag disables Receive and the actions; the handle serializes its calls with a semaphore | 56, 58 |
| R43 | The fixture is at the emulator's limit of 50 queues and topics | Medium | The tests share `dead-letter-action` (emptied first by every test) with phase 10's, in one sequential collection. No new entity; the expiry case is a unit test with a substituted client | 56 |
| R44 | A held lock makes other tests or the developer's own purge look broken (a purge skips locked messages) | Low | Peek-mode actions are not shown in Receive mode; README names the effect on consumers | 58, 60 |
| R45 | `Explorer.razor` grows past what one task can review | Low | The view is its own component; the explorer gains the switch and one `@if` | 58 |

## Outcomes

### Outcomes (task 55)

Measured on emulator 2.0.1, queue `dead-letter-action` (lock 1 minute, max delivery count 5), with the test-side client:

- R37 retired: ReceiveAndDelete works. Asked for 3 of 5 messages, it returned the first three and exactly those were gone.
- R38 retired: on the main sub-queue the emulator counts deliveries as Azure does. A first receive shows delivery count 1 on the received message, while a peek of the locked message still shows 0. After an abandon the peek shows 1 and the next receive 2. After an expired lock the same: peek 1, next receive 2.
- R39 retired: a receiver that held a lock for 50 of its 60 seconds completed the message without an error.
- A locked message is not handed to a second receiver, and a peek still shows it as Active. `LockedUntil` is the entity's lock duration from the receive.
- After the lock ran out, Complete and Dead-letter fail with `ServiceBusFailureReason.MessageLockLost`. **Abandon does not fail on the emulator**: it returns without an error and the message stays active. So an abandon of an expired lock is reported as abandoned, which is true for the user (the message is back). The page turns a row to Lock expired by its `LockedUntil` anyway.
- The spec's question on a timer is answered by the plan (one timer for the earliest lock); the question on the fixture by R43 (shared queue, no new entity).
- Blazor keeps a disconnected circuit for `CircuitOptions.DisconnectedCircuitRetentionPeriod`, which the explorer does not set (framework default, 3 minutes). That is longer than the sample entities' 1-minute lock: when the browser vanishes without closing the page, the lock usually runs out before the release runs. A page that is closed or left ends its circuit at once. The spec's R4 already says both.
- Kept as tests (`ReceiveModeTests`, three `Emulator_…` cases): ReceiveAndDelete, the delivery count after an abandon, a held message against a second receiver and a peek. The 50-second hold and the expiry were measured once and not kept: they would add two minutes to every run. The handle's behaviour on a lost lock is a unit test in task 57.

### Outcomes (tasks 56 to 60)

- R40: the release is covered by bUnit (the view disposes its handle on leaving the mode, the tab, the entity and the page) and by the integration test that disposes a handle and receives the message again at once. In a browser, switching to Peek mode released a held message and it was received again with delivery count 2. The closed-browser-tab check of checkpoint S passed (maintainer, in a browser on `orders`, lock 1 minute): a message locked by a tab that was then closed was peeked with delivery count 1 and received again with delivery count 2. On `orders` the lock runs out before Blazor lets go of the closed tab, so this shows the lock expiring; the release line in the log was not read.
- Page load, checked in a browser with Fluent's script delayed by 1.2 seconds: before the fix the prerendered page showed unstyled on white, with Properties open and both tabs' toolbars, also on a dark system with the System theme. After it only the theme's background shows until the Fluent elements are defined, in all four combinations of system scheme (light, dark) and a theme chosen in Settings (none, the opposite one). With the script blocked the page shows after three seconds. A shimmering placeholder was added afterwards on the maintainer's request and checked the same way in light and dark.
- Review of the last fixes found that a selection made in Peek mode outlived a visit to Receive mode: the row came back unticked while "Dead-letter selected (1)" and "Re-send selected (1)" stayed on. Changing the mode now clears both selections.
- R41 retired, with a different test than planned: the two bUnit tests use real, short locks (0.3 to 0.6 seconds) and not a fake time provider, because the view reads the clock through the handle. One asserts the row turns to Lock expired and loses its check mark, the other that nothing renders and the handle is not asked after disposal. In a browser a 1-minute lock on `orders` turned its row to Lock expired on its own.
- R42 retired: busy flag in the view, semaphore in the handle, both tested.
- R43 retired: no new entity; the tests share `dead-letter-action`.
- R44 retired: Peek-mode actions are not rendered in Receive mode; the README names the effect on consumers.
- R45 retired: `Explorer.razor` gained the select, the view and the mode state only.
- Browser checks on `orders` (lock 1 minute, max delivery count 3) with messages sent for the check: receive, read, complete; abandon by switching mode; ReceiveAndDelete of 3 of 5; dead-letter of a held message with reason and description, seen on the Dead-letter tab; lock expiry; `orders-sessions` disables the select with its title.
- After the browser check the maintainer asked for two changes, both in the spec: the mode switch is the same Fluent select as Page size (it was a native select), and the receive options open in a side panel at the right edge (they were a modal dialog).
- The README's explorer-page screenshots (`queue-message-detail`, `dead-letter-dialog`, `send-dialog`, `dead-letter-reason`) were retaken with the Mode select, on the same sample orders.

## Outside this plan

- Defer, lock renewal, session-aware receive, an MCP tool for receiving: out of scope in the spec.
- An issue for the phase, the branch and the release: the maintainer's.

## Order and commits

- A feature branch made by the maintainer (suggested `feat/receive-mode`). One commit per task after review.
- The edits already in `tasks/spec.md`, `tasks/plan.md` and `tasks/todo.md` (uncommitted on `main`) move to that branch and are committed in task 54.
- One pull request for the phase.

## Open questions

- None for the maintainer beyond checkpoint R. The spec's five open questions are answered by task 55.
