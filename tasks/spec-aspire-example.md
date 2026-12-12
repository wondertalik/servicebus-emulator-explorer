# Spec: Aspire example

Status: draft, for review. Kept apart from `tasks/spec.md`, which this change does not touch.

## Assumptions

1. Aspire 17.0.1 is current: the CLI and the `Aspire.Hosting.*` packages. It runs on the .NET 11 SDK that
   `global.json` pins (11.0.101). From Aspire 17 a C# AppHost is a `Microsoft.NET.Sdk` project with the
   `Aspire.Hosting.AppHost` and `Aspire.Hosting.Dotnet` packages; `Aspire.AppHost.Sdk` is no longer used.
2. `RunAsEmulator()` gives the emulator two named endpoints: `emulator` (container port 5672, AMQP) and
   `emulatorhealth` (container port 5300, HTTP, left out of `WithReference`). Its emulator image is
   `mcr.microsoft.com/azure-messaging/servicebus-emulator:2.0.1`, the tag the repository's compose file uses.
3. The explorer needs no change to run under Aspire. A throwaway AppHost proved it on 2026-12-12, before this spec:
   - The image, the local Dockerfile and the source project all reported `/health/ready` healthy against
     Aspire's emulator.
   - The containers saw `messaging.dev.internal:5672/5300`. The source project saw `localhost` and the host ports.
   - Aspire published every container port on `127.0.0.1` only.
   - With MCP on, `/mcp` through Aspire's proxy answered 401 without the token and 200 with it, for `localhost`
     and `127.0.0.1`, with the default `EXPLORER_MCP_ALLOWED_HOSTS`.
   - A persistent emulator and session-lifetime explorers shared one network and worked.
4. Aspire releases often. An example that CI does not build stops compiling unnoticed: in 17.0 both
   `AddProject(name, path)` and `AddProject<TProject>()` are obsolete, replaced by `AddDotnetProject(name, path)`
   in `Aspire.Hosting.Dotnet`. Without `Aspire.AppHost.Sdk` no `Projects.*` types are generated.
5. `Aspire.Hosting.Azure.ServiceBus` 17.0.1 brings in `Microsoft.Bcl.Cryptography` 10.0.15 (through
   `Aspire.Hosting.SqlServer` and `Microsoft.Data.SqlClient`). It has two high-severity advisories
   (GHSA-jhxf-6qff-p2jg, GHSA-7rv9-x6r7-hp7m), and its NU1903 warning fails a build with warnings as errors.
   11.0.1 is patched and resolves for every path.
6. The maintainer merges, tags and changes branch protection. No agent does.

## Objective

Show users how to run the explorer next to the emulator that Aspire starts, with a project that builds and runs as
it is. Give contributors a way to run their working copy of the explorer under Aspire.

User stories:
- As an Aspire user, I copy one block into my AppHost and the explorer appears in the dashboard, connected to the
  emulator, with a link to open it.
- As an Aspire user, I run the example with `aspire run` and see queues and a topic that already hold messages.
- As an Aspire user, I can turn on read-only mode or the MCP endpoint from the example's settings.
- As a contributor, I run the explorer from my working copy (as a project, or built from the Dockerfile) under the
  same AppHost.
- As the maintainer, a release updates the example's image tag, and an Aspire update in the example neither
  starts a release nor fills the changelog.

Out of scope:
- A NuGet hosting package (`WithExplorer()` or similar). If it comes, it gets its own spec and perhaps its own
  repository.
- Any change to the explorer itself: reading Aspire's `ConnectionStrings__*` or the `messaging` connection
  properties, new settings, new health endpoints.
- TypeScript and Go AppHosts. `docs/aspire.md` says that the same calls exist there, without an example.
- Running the AppHost in CI, and tests with `Aspire.Hosting.Testing`.
- Deploying with Aspire (`aspire publish`, `aspire deploy`). The example only makes sure that the explorer stays
  out of them.
- Skipping `build-test` and `container` for a change that only touches `examples/`.

## Tech Stack

| Part | Choice |
|---|---|
| AppHost | A project-based AppHost (`.csproj`, `Microsoft.NET.Sdk`), C#, `Aspire.Hosting.AppHost` 17.0.1 |
| Emulator | `Aspire.Hosting.Azure.ServiceBus` 17.0.1, `RunAsEmulator()` |
| .NET projects | `Aspire.Hosting.Dotnet` 17.0.1, `AddDotnetProject(name, path)` for the sender and the explorer's source mode |
| Sender | A worker (`Microsoft.NET.Sdk.Worker`) with `Aspire.Azure.Messaging.ServiceBus` 17.0.1 (`AddAzureServiceBusClient`) and `Microsoft.Extensions.Hosting` 11.0.1 |
| Explorer image | `ghcr.io/wondertalik/servicebus-emulator-explorer`, the latest release's tag |
| Security pin | `Microsoft.Bcl.Cryptography` 11.0.1, pinned in the example's `Directory.Packages.props` (transitive pinning) |

A file-based AppHost (one `apphost.cs`) would be smaller, but it is untested with central package management and
lock files. The project-based AppHost is what the throwaway AppHost proved.

### Isolation from the explorer's build

- The example has its own solution, `examples/aspire/AspireExample.slnx`. `ServiceBusEmulatorExplorer.slnx` does
  not list it, so the explorer's build, restore, tests and inspection do not change.
- `examples/aspire/Directory.Packages.props` holds the example's versions and does not import the root one. Aspire
  versions never appear in the root file. It turns on central management and transitive pinning, as the root file
  does, and pins `Microsoft.Bcl.Cryptography` 11.0.1 with a comment naming the advisories. The pin goes when an
  Aspire release brings in a patched version itself.
- Every version, Aspire's included, is a `PackageVersion` there, so Dependabot updates all of them. No version
  sits in a `Sdk` attribute.
- `examples/aspire/Directory.Build.props` imports the root `Directory.Build.props`. The example therefore builds
  with the repository's target framework, warnings as errors, code style and lock files.
- `global.json` is not copied and not changed. The example uses the root SDK pin.

### The AppHost

```csharp
IResourceBuilder<AzureServiceBusResource> serviceBus = builder.AddAzureServiceBus("messaging")
    .RunAsEmulator(emulator => { /* persistent lifetime when Example:PersistentEmulator is true */ });
serviceBus.AddServiceBusQueue("orders");
IResourceBuilder<AzureServiceBusTopicResource> events = serviceBus.AddServiceBusTopic("events");
events.AddServiceBusSubscription("audit");
events.AddServiceBusSubscription("billing");

builder.AddDotnetProject("sender", "../AspireExample.Sender/AspireExample.Sender.csproj")
    .WithReference(serviceBus)
    .WaitFor(serviceBus);

// RunAsEmulator does nothing in publish mode, so the emulator endpoints exist only when running.
if (builder.ExecutionContext.IsRunMode)
{
    EndpointReference amqp = serviceBus.GetEndpoint("emulator");
    EndpointReference management = serviceBus.GetEndpoint("emulatorhealth");

    builder.AddContainer("servicebus-explorer", "ghcr.io/wondertalik/servicebus-emulator-explorer", "1.2.0") // x-release-please-version
        .WithHttpEndpoint(targetPort: 8390, env: "EXPLORER_HTTP_PORT")
        .WithEnvironment("EMULATOR_HOST", amqp.Property(EndpointProperty.Host))
        .WithEnvironment("EMULATOR_AMQP_PORT", amqp.Property(EndpointProperty.Port))
        .WithEnvironment("EMULATOR_HTTP_PORT", management.Property(EndpointProperty.Port))
        .WithHttpHealthCheck("/health/ready")
        .WaitFor(serviceBus)
        .WithParentRelationship(serviceBus);
}
```

- This block is what `docs/aspire.md` shows users. The AppHost keeps the explorer part in one static local function,
  `AddServiceBusExplorer(builder, serviceBus)`, called inside the `IsRunMode` check, so the doc and the code stay
  the same text.
- The image tag is written in the `AddContainer` call, on a line with the `x-release-please-version` marker, so the
  block users copy needs nothing else, like the README's compose snippet.
- The explorer gets the emulator's address only through endpoint references, never through fixed host names or
  ports. Aspire resolves them for the network the explorer runs in.
- `/health/ready` is the health check, so the dashboard shows the explorer as unhealthy while it cannot reach the
  emulator. `WaitFor(serviceBus)` starts it only after the emulator's own `/health` check passes.
- The explorer's port is dynamic. The dashboard shows its link, so it never collides with a compose explorer on
  8390.

### Settings

The AppHost reads these from its `appsettings.json` (committed, no secrets) and from environment variables
(`Example__ExplorerMode` and so on):

| Setting | Default | Effect |
|---|---|---|
| `Example:ExplorerMode` | `image` | `image`: the published image. `dockerfile`: built from `src/ServiceBusEmulatorExplorer/Dockerfile` with `AddDockerfile`. `source`: the project, run with `AddDotnetProject`. Any other value stops the AppHost with a message naming the setting. |
| `Example:ReadOnly` | `false` | Sets `EXPLORER_READONLY` |
| `Example:McpEnabled` | `false` | Sets `EXPLORER_MCP_ENABLED`, and `EXPLORER_MCP_TOKEN` from the secret parameter `explorer-mcp-token`. With no value set, the dashboard asks for it. |
| `Example:PersistentEmulator` | `false` | Gives the emulator and its SQL Server a persistent lifetime |

- All three modes share the endpoint mapping, the health check and the settings. Only the way the explorer starts
  differs.
- In `source` mode the explorer is `AddDotnetProject(name, path, o => o.ExcludeLaunchProfile = true)` with
  `WithHttpEndpoint(env: "EXPLORER_HTTP_PORT")`.
  The launch profile's fixed port 8390 then does not compete with the port Aspire assigns.
- The MCP token is set by the user, in the AppHost's user secrets or as `Parameters__explorer-mcp-token`. It is
  never committed.

### The sender

- `AspireExample.Sender` is a console app. It gets its client from `AddAzureServiceBusClient("messaging")`, the
  connection that `WithReference(serviceBus)` passes in.
- At start it sends a fixed set of sample messages, then exits. The dashboard then shows it as finished.
  - `orders`: about ten JSON orders, with a subject, a correlation ID and an application property.
  - `events`: a few events, enough that `audit` and `billing` both hold messages.
- The messages are invented data, with no company names, real addresses or personal data.
- It sends nothing else and never receives.

### Release and dependency updates

- `release-please-config.json`:
  - adds `examples/aspire/AspireExample.AppHost/AppHost.cs` to `extra-files`, as `{"type": "generic", "path": ...}`,
    and `docs/aspire.md`, so the tag on the marked line follows each release in both;
  - adds `"exclude-paths": ["examples/aspire"]` to the `.` package. A commit that touches only files under
    `examples/aspire` then neither starts a release nor appears in the changelog. A commit that also touches
    another file still counts.
- `.github/dependabot.yml` gets a `nuget` entry for `/examples/aspire`: weekly, prefix `deps`, minor and patch
  grouped. Aspire bumps come as one pull request, apart from the explorer's.
- The root `nuget` entry gets `exclude-paths: ["examples/**"]` now, whether or not it would find the example: it
  costs nothing and rules out two pull requests for one package.

### CI

- A workflow of its own, `.github/workflows/example-aspire.yml`, with one job `example-aspire`. It is not a required
  check; `build-and-test.yml` does not change.
- It runs on `pull_request` and on `push` to `main` with a `paths:` filter: `examples/aspire/**` and what the example
  builds with (`global.json`, `Directory.Build.props`, `.editorconfig`, `.config/dotnet-tools.json`,
  `scripts/format-csharp.sh`, the workflow itself), and by `workflow_dispatch`. A path filter is safe because the
  check is not required. `src/` is not in the filter: the example's build does not compile the explorer.
- Steps: checkout, set up the SDK from `global.json`, `dotnet tool restore`, restore the example with
  `--locked-mode`, build it in Release (warnings are errors), and run the format check on its solution.
- Actions pinned to commit SHAs as in the rest of the workflow; permissions `contents: read`.
- It does not start Docker, the emulator or the AppHost.

### Format script

`scripts/format-csharp.sh` without `-s` uses the first `.sln` or `.slnx` that `find` returns, anywhere in the tree.
With a second solution under `examples/` that choice becomes arbitrary. The script looks only in the repository
root from now on. The example is formatted with `-s examples/aspire/AspireExample.slnx`.

### Docs

- `docs/aspire.md`, for users:
  - The endpoint table: `emulator` → `EMULATOR_HOST` and `EMULATOR_AMQP_PORT`, `emulatorhealth` →
    `EMULATOR_HTTP_PORT`.
  - The block from the AppHost, and why `WithReference(serviceBus)` alone is not enough.
  - Read-only, MCP with a secret parameter, and a persistent emulator, with the persistent containers and network
    that stay after the AppHost stops.
  - The `IsRunMode` check and why.
  - That each explorer holds one of the emulator's 10 AMQP connections.
  - That TypeScript and Go AppHosts have the same calls.
  - How to run the example in each mode.
- `examples/aspire/README.md`: prerequisites (Docker, the Aspire CLI) and the commands. Links to `docs/aspire.md`
  for the rest.
- `README.md`: a short "Use it with Aspire" section, a sentence and a link, after "Add it to your compose file".
- `site/index.html` (the project page): an "Aspire" section after "Quick start", added at the maintainer's request
  after the first draft. It shows the `AddServiceBusExplorer` function with a Copy button (the text of
  `docs/aspire.md` without the `// x-release-please-version` comment; the tag is marked with an HTML comment, as the
  compose snippet is), the call in run mode, and links to the guide and the example. The footer links the guide.
- `CLAUDE.md`: the example under Structure, its commands, and the rule that `docs/aspire.md` and the AppHost change
  together.

## Commands

```bash
# Run the example (Docker running)
aspire run --apphost examples/aspire/AspireExample.AppHost

# Other explorer modes
Example__ExplorerMode=dockerfile aspire run --apphost examples/aspire/AspireExample.AppHost
Example__ExplorerMode=source aspire run --apphost examples/aspire/AspireExample.AppHost

# Build and format as CI does
dotnet restore examples/aspire/AspireExample.slnx --locked-mode
dotnet build examples/aspire/AspireExample.slnx --configuration Release --no-restore
scripts/format-csharp.sh -s examples/aspire/AspireExample.slnx && git diff --exit-code -- 'examples/**/*.cs'

# After a package change in the example
dotnet restore examples/aspire/AspireExample.slnx --force-evaluate
```

## Project Structure

```
tasks/spec-aspire-example.md                       # this spec
examples/aspire/
  AspireExample.slnx                               # the example's own solution
  Directory.Build.props                            # imports the root one
  Directory.Packages.props                         # Aspire versions, separate from the root
  README.md
  AspireExample.AppHost/
    AspireExample.AppHost.csproj, AppHost.cs, appsettings.json, packages.lock.json
  AspireExample.Sender/
    AspireExample.Sender.csproj, Program.cs, packages.lock.json
docs/aspire.md                                     # the user guide
README.md                                          # "Use it with Aspire" section
CLAUDE.md                                          # structure, commands, change-together rule
scripts/format-csharp.sh                           # solution lookup in the repository root only
release-please-config.json                         # extra-files, exclude-paths
.github/dependabot.yml                             # nuget entry for /examples/aspire
.github/workflows/example-aspire.yml               # build and format check of the example
```

## Code Style

- The repository's C# style applies (CLAUDE.md): file-scoped namespaces, explicit types, `var` only when the type
  is obvious, `CancellationToken` passed on, XML docs multi-line.
- The AppHost is written for users to read and copy. Short comments say why a call is there, in one or two lines.
- Log lines in the sender are short fragments and never contain message bodies or property values.
- No secrets, real connection strings, company names or internal host names. The emulator's connection string comes
  from Aspire at runtime.

## Testing Strategy

- No new test project. The `example-aspire` job checks that the example restores, builds without warnings and is
  formatted.
- Before the pull request, run by hand and noted in it:
  1. `image` mode: the dashboard shows the emulator, its SQL Server, the sender (finished) and the explorer (healthy).
     The explorer lists `orders` and `events` with message counts.
  2. `dockerfile` and `source` modes: the explorer is healthy and shows the same counts.
  3. `Example:ReadOnly=true`: send, dead-letter, re-send, purge and the Mode select are gone.
  4. `Example:McpEnabled=true` with a token: `/mcp` answers 401 without it and 200 to `initialize` with it.
  5. `Example:PersistentEmulator=true`: a second `aspire run` reuses the emulator. The leftover containers and
     network are then removed by hand.
  6. Publish mode: with a temporary `AddDockerComposeEnvironment("compose")` (package `Aspire.Hosting.Docker`, not
     committed), `aspire publish` succeeds and the generated `docker-compose.yaml` has no explorer. A plain
     `aspire publish` proves nothing: without a compute environment it skips containers anyway. Without the
     `IsRunMode` check the same publish fails with `KeyNotFoundException: ... AzureServiceBusResource`; both
     results were seen on 2026-12-12.
- The explorer's tests, format check and inspection pass unchanged.

## Boundaries

Always:
- Build the example with the root SDK pin and warnings as errors.
- Pass the emulator's address only through endpoint references.
- Keep `docs/aspire.md` and the AppHost's explorer block the same.
- Remove the containers, networks and images a manual run created.
- Run docker commands only on the example's own Aspire resources. The compose stack is not touched.

Ask first:
- Adding the Aspire packages, and every later package or version change outside Dependabot.
- Each change to the workflows, `dependabot.yml` and `release-please-config.json`.
- Making `example-aspire` a required check, or skipping `build-test` and `container` for example-only changes.
- Any change to the explorer's code or settings that the example seems to need.

Never:
- Add the example to `ServiceBusEmulatorExplorer.slnx`, or Aspire versions to the root `Directory.Packages.props`.
- Change `global.json`.
- Commit an MCP token, a password or a real connection string.
- Push, tag or merge.

## Success Criteria

1. `aspire run --apphost examples/aspire/AspireExample.AppHost` starts the emulator, the sender and a healthy
   explorer that lists the example's entities with messages in them, in all three modes.
2. The `example-aspire` workflow runs and passes on the pull request, and fails when the example does not build or
   is not formatted.
3. The explorer's own build, tests, inspection and the `build-test` and `container` jobs are unchanged and pass.
4. The next release pull request updates the image tag in `AppHost.cs` along with the README and the project page.
5. A Dependabot pull request that touches only `examples/aspire` is not listed in the next changelog and does not
   start a release on its own.
6. `docs/aspire.md` contains the AppHost's explorer block word for word, and the project page the same block without
   the release marker comment.

## Decisions

| Topic | Decision |
|---|---|
| Where | This repository, `examples/aspire/`, with its own solution |
| AppHost | Project-based, C#, `Microsoft.NET.Sdk` with Aspire 17.0.1 packages, `net11.0` |
| .NET resources | `AddDotnetProject(name, path)`; no `AddProject`, no `Projects.*` types |
| Vulnerable transitive package | `Microsoft.Bcl.Cryptography` pinned to 11.0.1 |
| Explorer modes | `image` (default), `dockerfile`, `source`, chosen by `Example:ExplorerMode` |
| Explorer port | Dynamic; the dashboard links to it |
| Health | `/health/ready`, plus `WaitFor` on the emulator |
| Publish mode | The explorer is added only in run mode |
| Sample data | A sender that sends a fixed set of invented messages and exits |
| Versions | Separate `Directory.Packages.props`; root build props imported |
| Release | Tag updated by release-please; `examples/aspire` excluded from release commits |
| CI | Own workflow `example-aspire.yml` with a path filter, build and format only, not required |

## Open Questions

None.

Settled on 2026-12-13 from GitHub's Dependabot options reference:
- ~~Whether Dependabot accepts `exclude-paths` on a `nuget` entry.~~ Yes: it is a general option, set per ecosystem
  entry ("Each ecosystem can have its own `exclude-paths` settings"), with glob patterns relative to `directory`, so
  `examples/**` under `directory: /` covers the example.

Settled on 2026-12-12 with a throwaway AppHost:
- ~~Whether Dependabot updates the version in `Sdk="Aspire.AppHost.Sdk/..."`.~~ Not needed: Aspire 17 AppHosts use
  `Microsoft.NET.Sdk`, and every version is a `PackageVersion`.
- ~~How to check the publish-mode exclusion.~~ A publish with a temporary Docker Compose environment (Testing
  Strategy, step 6).
- ~~Whether the format script touches the generated `Projects.*` types.~~ None are generated any more.
