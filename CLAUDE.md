# servicebus-emulator-explorer

Blazor Server (.NET 11) web UI for the Azure Service Bus emulator, shipped as a Docker image.
Source of truth: [`tasks/spec.md`](tasks/spec.md) (requirements, boundaries), [`tasks/plan.md`](tasks/plan.md), [`tasks/todo.md`](tasks/todo.md).
Update the spec first when a decision changes.

## Commands

Run from the repository root.

```bash
dotnet tool restore                      # ReSharper CLI (local tool)
dotnet restore --locked-mode             # restore as CI does
dotnet restore --force-evaluate          # regenerate packages.lock.json after a package change

dotnet build ServiceBusEmulatorExplorer.slnx
dotnet test ServiceBusEmulatorExplorer.slnx                       # all tests
dotnet test tests/ServiceBusEmulatorExplorer.UnitTests            # unit + bUnit
dotnet test tests/ServiceBusEmulatorExplorer.IntegrationTests     # integration (Docker for emulator tests)
dotnet test tests/ServiceBusEmulatorExplorer.UnitTests --filter "FullyQualifiedName~HomePage"

scripts/format-csharp.sh                                          # format every project
scripts/format-csharp.sh -p "ServiceBusEmulatorExplorer"          # format the projects you changed
scripts/format-csharp.sh && git diff --exit-code -- '*.cs' '*.razor'   # format check (CI)
scripts/inspect-code.sh                  # code inspection (CI): .cs and .razor, fails on any warning
dotnet build ServiceBusEmulatorExplorer.slnx --configuration Release   # as CI; run from a fresh clone, the working copy may skip analyzer rules

docker compose up -d                     # SQL Server + emulator; needs the hand-made .env (see README)
dotnet run --project src/ServiceBusEmulatorExplorer
docker compose down
docker build -f src/ServiceBusEmulatorExplorer/Dockerfile -t servicebus-emulator-explorer:local .
docker compose -f docker-compose.yaml -f docker-compose.explorer.yaml up -d --build   # + explorer on :5400
docker compose -f docker-compose.yaml -f docker-compose.explorer.yaml down
```

- Tests run on Microsoft.Testing.Platform (set in `global.json`). A `--filter` that matches nothing exits with code 8.
- The formatter covers `.cs` and `.razor`; it does not touch `.csproj`.

## Structure

- `src/ServiceBusEmulatorExplorer/`: the only app project (listed at the solution root, no `src` solution folder).
  `Configuration/`, `Health/`, `Services/`, `Models/`, `Components/{Layout,Pages,Shared}/`, `wwwroot/`.
- `tests/`: `ServiceBusEmulatorExplorer.UnitTests` and `ServiceBusEmulatorExplorer.IntegrationTests`, in the `Tests` solution folder.
- `Directory.Build.props` (net11.0, nullable, warnings as errors, lock files), `Directory.Packages.props` (central versions).
- `docker-compose.yaml` + `azure-service-bus-emulator-config.json`: local emulator stack.
- `scripts/format-csharp.sh`, `.editorconfig`: formatting. `scripts/inspect-code.sh`: ReSharper inspections;
  fix findings at the cause, suppress only a proven false positive with the reason.
- `docs/`: guard guides (`agent-secret-access.md`, `config-secret-guard.md`) and `images/`
  (README screenshots: light theme, 1440x900, sample entities and invented data only).
- `.github/workflows/`: `ci.yml` (`build-test`, `container`), `agent-config-check.yml`,
  `config-secret-guard.yml`, `release-please.yml` (`release-please`, `image`, `image-dry-run`);
  `.github/dependabot.yml`. Job names are required checks: do not rename them.
- `release-please-config.json` lists `README.md` as an extra file: keep
  `# x-release-please-version` on the README's image line so releases update the tag.
- `tasks/`: design history (spec, plan, todo), linked from the README.

## Code style

- File-scoped namespaces; primary constructors; `record` for options, models and DTOs.
- Explicit built-in types; `var` only when the type is obvious. Collection expressions (`[]`).
- Private fields `_camelCase`. Async methods take a `CancellationToken` and pass it on.
- Options records: every member `required`.
- Logs: short fragments, no trailing period, structured placeholders.
- XML docs always multi-line; comments one or two lines, no spec references in code.

## Testing

- xUnit v3, Shouldly for assertions, NSubstitute for mocks, Bogus for test data (fixed seed when asserting on it), bUnit for components.
- Test names are facts with underscores: `Peek_does_not_change_delivery_count`.
- Cancellation via injected `ITestContextAccessor` (`testContextAccessor.Current.CancellationToken`), never static `TestContext.Current`.
- Integration tests share one emulator container and one `ServiceBusClient` per assembly; each test class uses its own entities.

## Boundaries

Always:
- Format, build and run the affected tests before calling a task done.
- Keep every host and port configurable: `appsettings.json` key with default, flat env variable, README row.
- One AMQP connection to the emulator; the explorer never creates, changes or deletes entities.
- Scrub anything copied from other repositories of company names, internal hostnames, tenant ids and emails.

Ask first:
- Adding or upgrading a package, changing a base image, changing `global.json`.
- Changing CI, release or Dependabot workflows, deny rules or the config guard.
- A feature not in the spec, or any action that changes data in the emulator.

Never:
- Push, tag or switch branches; the maintainer does that. Commit only on a feature branch, one commit per reviewed task, never on `main`.
- Read, create or edit `.env` / `.env.*`, `appsettings.*.json`, `certs/`, `*.pfx`, `*.key`, `*.pem` or the user-secrets store; never run `dotnet user-secrets`.
- Put secrets or real connection strings in any file (the emulator's public `SAS_KEY_VALUE` is the only allowed key).
- Use "Azure" or Microsoft branding in the project or image name, or imply Microsoft affiliation.
- Remove or skip a failing test without approval.
