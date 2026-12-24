# servicebus-emulator-explorer

Blazor Server (.NET 11) web UI for the Azure Service Bus emulator, shipped as a Docker image.
Source of truth: [`docs/features/`](docs/features/README.md), one page per feature (behaviour, rules, decisions).
A new feature gets its own board in `tasks/` (`spec-<feature>.md`, `plan-<feature>.md`, `todo-<feature>.md`); when it
ships, its page in `docs/features/` is written or updated and the board moves to `tasks/archive/<feature>/`.
Change the feature page when a decision changes. `tasks/archive/` is history: do not edit it.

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
node --test tests/explorer-js/keys.test.mjs                       # key handling of wwwroot/explorer.js (Node, no packages)
dotnet test tests/ServiceBusEmulatorExplorer.UnitTests --filter "FullyQualifiedName~HomePage"
dotnet test tests/ServiceBusEmulatorExplorer.UnitTests --results-directory TestResults/unit --coverage --coverage-output-format cobertura --coverage-output coverage.cobertura.xml --coverage-settings "$PWD/tests/CodeCoverage.config"   # coverage as CI collects it (absolute settings path)

scripts/format-csharp.sh                                          # format every project
scripts/format-csharp.sh -p "ServiceBusEmulatorExplorer"          # format the projects you changed
scripts/format-csharp.sh && git diff --exit-code -- '*.cs' '*.razor'   # format check (CI)
scripts/inspect-code.sh                  # code inspection (CI): .cs and .razor, fails on any warning
dotnet test ServiceBusEmulatorExplorer.slnx --filter "FullyQualifiedName~Mcp"   # MCP tests only
dotnet build ServiceBusEmulatorExplorer.slnx --configuration Release   # as CI; run from a fresh clone, the working copy may skip analyzer rules

docker compose up -d                     # SQL Server + emulator; needs the hand-made .env (see README)
dotnet run --project src/ServiceBusEmulatorExplorer
EXPLORER_MCP_ENABLED=true dotnet run --project src/ServiceBusEmulatorExplorer   # + MCP endpoint on http://localhost:8390/mcp
docker compose down
docker build -f src/ServiceBusEmulatorExplorer/Dockerfile -t servicebus-emulator-explorer:local .
docker compose -f docker-compose.yaml -f docker-compose.explorer.yaml up -d --build   # + explorer on :8390
docker compose -f docker-compose.yaml -f docker-compose.explorer.yaml down

dotnet build examples/aspire/AspireExample.slnx --configuration Release   # the Aspire example (own solution)
scripts/format-csharp.sh -s examples/aspire/AspireExample.slnx            # format the example
(cd examples/aspire && aspire run)                                         # run it (Docker; see examples/aspire/README.md)
```

- The plain `docker compose` commands above are for the maintainer; agents follow the compose rule under Boundaries.
- Tests run on Microsoft.Testing.Platform (set in `global.json`). A `--filter` that matches nothing exits with code 8.
- The formatter covers `.cs` and `.razor`; it does not touch `.csproj`.

## Structure

- `src/ServiceBusEmulatorExplorer/`: the only app project (listed at the solution root, no `src` solution folder).
- `examples/aspire/`: an Aspire AppHost (emulator, sample sender, the explorer in image, Dockerfile or source mode)
  with its own solution and `Directory.Packages.props`; not in `ServiceBusEmulatorExplorer.slnx`. Its
  `AddServiceBusExplorer` function (between the `// <explorer>` markers), the block in `docs/aspire.md` and the one on
  the project page are the same text: change them together. Release-please updates the image tag in all three and
  ignores example-only commits.
- `Mcp/` in the app project: the MCP server; tools are thin (validate, call the services, map).
- `docs/mcp-server.md`: tool reference and client setup; keep it in step with tool parameters and result fields.
- `scripts/inspect-code.sh`: ReSharper inspections;
  fix findings at the cause, suppress only a proven false positive with the reason.
- `docs/`: `features/` (see above), guard guides (`agent-secret-access.md`, `config-secret-guard.md`) and `images/`
  (README screenshots: light and dark, the dark copy with a `-dark.png` suffix and shown through `<picture>`;
  1440x900, sample entities and invented data only).
- `.github/workflows/`: `build-and-test.yml` (`build-test`, `container`), `agent-config-check.yml`,
  `config-secret-guard.yml`, `release-please.yml` (`release-please`, `image`, `image-dry-run`);
  `.github/dependabot.yml`. Job names are required checks: do not rename them.
  A change of only `*.md` files, `docs/` and `site/` skips `build-test` and `container` (by `if:`, so the checks still pass).
  `pages.yml` (`pages-build`, `pages-deploy`) deploys the project page from `main`.
  `playground.yml` (`playground`, not a required check): scratch workflow for trying an Actions step on a
  `playground/**` branch or by `workflow_dispatch`; read-only, no secrets.
  `preview-image.yml` (`preview-image`, `preview-prune`, not required checks): pushes `preview` and
  `preview-<short sha>` for every code change on `main`; weekly, `scripts/prune-preview-images.sh` deletes pinned
  previews past the newest 10. `latest` and version tags stay release-only.
  `example-aspire.yml` (`example-aspire`, not a required check): builds and format-checks `examples/aspire`, only when
  it or what it builds with changes (`paths:`).
  `dependabot-lockfiles.yml` (`dependabot-lockfiles`, not a required check): on a Dependabot pull request that changes
  package versions or `global.json`, regenerates every `packages.lock.json` and pushes the difference to its branch
  as the release App (its private key is also a Dependabot secret, `RELEASE_PLEASE_APP_PRIVATE_KEY`).
- `site/`: the project page (GitHub Pages, `index.html` + `style.css`); `scripts/assemble-site.sh` builds the
  artifact folder and `scripts/preview-site.sh` previews it locally. Its quick start and MCP blocks mirror the
  README's compose snippet and `docs/mcp-server.md`, and its Aspire block `docs/aspire.md` (without the release marker
  comment): change them together.
- `release-please-config.json` lists `README.md` and `site/index.html` as extra files: keep the
  `x-release-please-version` marker on their image lines so releases update the tag.

## Code style

- File-scoped namespaces; primary constructors; `record` for options, models and DTOs.
- Explicit built-in types; `var` only when the type is obvious. Collection expressions (`[]`).
- Private fields `_camelCase`. Async methods take a `CancellationToken` and pass it on.
- Options records: every member `required`.
- Logs: short fragments, no trailing period, structured placeholders.
- XML docs always multi-line; comments one or two lines, no spec references in code.
- MCP tools: names snake_case through `Name`; parameters and result fields camelCase, written that way in C#;
  every parameter optional with a default and validated by the tool through `ToolArguments`, naming the offending
  argument; all four hints set explicitly on every tool.
- Renaming or removing an MCP tool, a parameter or a result field is a breaking change (major release).

## Testing

- xUnit v3, Shouldly for assertions, NSubstitute for mocks, Bogus for test data (fixed seed when asserting on it), bUnit for components.
- Test names are facts with underscores: `Peek_does_not_change_delivery_count`.
- Cancellation via injected `ITestContextAccessor` (`testContextAccessor.Current.CancellationToken`), never static `TestContext.Current`.
- Integration tests share one emulator container and one `ServiceBusClient` per assembly; each test class uses its own entities.
- `tests/explorer-js/`: tests of `wwwroot/explorer.js` with Node's own runner (`node:test`) against a stand-in page; no
  `package.json`, no packages.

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
- Put message content (bodies, application property values, selector values) or the MCP token into a log line or
  an exception message, at any level. Tests at Trace level assert this.
- Run `docker compose` without `--env-file /dev/null` and an own `COMPOSE_PROJECT_NAME`: compose otherwise loads
  the hand-made env file. Pass the values it needs on the command line.
- Use "Azure" or Microsoft branding in the project or image name, or imply Microsoft affiliation.
- Remove or skip a failing test without approval.
