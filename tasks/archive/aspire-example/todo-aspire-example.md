# Todo: Aspire example

Spec: [`spec-aspire-example.md`](spec-aspire-example.md). Plan: [`plan-aspire-example.md`](plan-aspire-example.md).
One commit per reviewed task, on `docs/aspire-example`.

### Phase 1: Runs

- [x] **Task 1: The format script finds only the root solution**
  - Outcome: the lookup now runs `find "$REPO_ROOT" -maxdepth 1`, sorted, with `REPO_ROOT` taken from the script's own location as in `inspect-code.sh`. From `src/`, from a folder holding a dummy `examples/tmp/Dummy.slnx`, and from the root it uses `ServiceBusEmulatorExplorer.slnx`; `-s` still picks the given file. Before the fix a run from `src/` exited 1 with no message at all: the "no solution" error was printed inside `$(...)` and swallowed. It now goes to stderr and names the folder searched. The CI format check (`scripts/format-csharp.sh && git diff --exit-code`) formats the same 3 projects and stays clean. shellcheck is not installed, so it was not run.
  - Acceptance:
    - Without `-s`, `scripts/format-csharp.sh` uses only a `.sln`/`.slnx` in the repository root, whatever the
      current directory; the error message for "none found" still names `-s`.
    - With `-s PATH` it behaves as before.
    - CI's format step needs no change.
  - Verify:
    - With a dummy `examples/tmp/Dummy.slnx` present (removed afterwards), a plain run reports
      `ServiceBusEmulatorExplorer.slnx`.
    - `scripts/format-csharp.sh && git diff --exit-code -- '*.cs' '*.razor'` is clean.
  - Files: `scripts/format-csharp.sh`
  - Depends: none. Size: XS.
  - Commit: `build: format script uses the root solution only`

- [x] **Task 2: The example runs the emulator and the published explorer image** (approved)
  - Outcome: the four packages restore; `Microsoft.Bcl.Cryptography` resolves as `CentralTransitive` 11.0.1, and the Release build has 0 warnings. `jb cleanupcode` wraps the `AddContainer` call so that the tag sits alone on a line with its marker, and a second run changes nothing. `aspire run` in `examples/aspire` (found through `aspire.config.json`): the explorer's `/health/ready` reports "Emulator answered and listed queues", its container is healthy, and the generated emulator config holds `orders` and `events` with `audit` and `billing`. The explorer pages load their lists after start, so the server HTML does not show them, and the browser was in use elsewhere; the counts are seen in Task 3. With a temporary `AddDockerComposeEnvironment` (and `Aspire.Hosting.Docker`, then restored byte for byte), `aspire publish` succeeds and `docker-compose.yaml` has no explorer. After the run no containers or networks are left, and `aspire run` created no files. Config guard clean; the explorer's Release build is unchanged.
  - Changed from the plan: the tag is written in the `AddContainer` call, not in a constant, so the copied block needs nothing else (spec updated).
  - Acceptance:
    - `examples/aspire/` has:
      - `AspireExample.slnx`;
      - `Directory.Build.props`, which imports the root one;
      - `Directory.Packages.props`: central management and transitive pinning on, `Aspire.Hosting.AppHost`,
        `Aspire.Hosting.Dotnet` and `Aspire.Hosting.Azure.ServiceBus` at 17.0.1, and `Microsoft.Bcl.Cryptography`
        11.0.1 with a comment naming GHSA-jhxf-6qff-p2jg and GHSA-7rv9-x6r7-hp7m;
      - `aspire.config.json`;
      - `AspireExample.AppHost/`: a `Microsoft.NET.Sdk` csproj, `AppHost.cs` and `packages.lock.json`.
    - The AppHost:
      - runs the emulator with `orders`, `events`, `audit` and `billing`;
      - adds the explorer image block from the spec, inside `IsRunMode` and between `// <explorer>` markers;
      - writes the image tag in the `AddContainer` call, on a line with `// x-release-please-version`.
    - `.gitignore` ignores `aspire-output/`.
  - Verify:
    - `dotnet restore examples/aspire/AspireExample.slnx --force-evaluate`, then `--locked-mode`.
    - `dotnet build examples/aspire/AspireExample.slnx --configuration Release` has no warnings.
    - `scripts/format-csharp.sh -s examples/aspire/AspireExample.slnx` makes no change.
    - `aspire run` from `examples/aspire`: the explorer is healthy in the dashboard and lists the four entities.
    - Publish check, with a temporary `AddDockerComposeEnvironment` that is not committed: the publish succeeds
      and `docker-compose.yaml` has no explorer.
    - `scripts/config-guard/check-config-secrets.sh` is clean.
    - The root solution's build is unchanged.
  - Files: `examples/aspire/{AspireExample.slnx,Directory.Build.props,Directory.Packages.props,aspire.config.json}`,
    `examples/aspire/AspireExample.AppHost/*`, `.gitignore`
  - Depends: 1. Size: M (mostly small files).
  - Commit: `docs: aspire example with the explorer image`

- [x] **Task 3: The sender fills the emulator with sample messages** (approved)
  - Outcome: `Microsoft.Extensions.Hosting` 11.0.1 was added with the maintainer's approval: `AddAzureServiceBusClient` needs a host builder, and neither `Aspire.Azure.Messaging.ServiceBus` nor the Worker SDK brings one in. Transitive pinning of it raised the AppHost's `Microsoft.Extensions.*` packages from 11.0.0 to 11.0.1 (patch only, no downgrade). `Azure.Messaging.ServiceBus` comes in transitively at 7.20.2. The sender is a `BackgroundService`: it sends, then calls `StopApplication`. `aspire describe sender` shows `Finished (exit code: 0)`, and its log reads "Sent 10 messages to orders" and "Sent 4 messages to events". A peek-only script in the scratchpad counted `orders` 10 (subject `order-created`, `application/json`, property `priority`), `events/audit` 4 and `events/billing` 4. The explorer UI was not opened: the Playwright browser was in use by another session. The Azure SDK logs every link at Information, so the sender filters `Azure` to Warning (checked in Task 4's runs). Build, format (stable on a second run) and locked restore clean; no containers left.
  - Acceptance:
    - `AspireExample.Sender` (Worker SDK, `Aspire.Azure.Messaging.ServiceBus` 17.0.1 and `Microsoft.Extensions.Hosting` 11.0.1, `AddAzureServiceBusClient`)
      sends 10 invented JSON orders to `orders` (subject, correlation ID, application property `priority`) and
      4 events to `events`, enough that both subscriptions hold messages, then exits with code 0.
    - The AppHost adds it with `AddDotnetProject(name, path)`, `WithReference(serviceBus)` and
      `WaitFor(serviceBus)`.
    - Its logs carry counts and entity names only, never bodies or property values.
  - Verify:
    - Restore (locked), Release build and format of the example solution are clean.
    - `aspire run`: the sender shows Finished, and the explorer counts 10 in `orders` and the expected numbers in
      `audit` and `billing`.
  - Files: `examples/aspire/AspireExample.Sender/{AspireExample.Sender.csproj,Program.cs,packages.lock.json}`,
    `AppHost.cs`, `AspireExample.slnx`, `Directory.Packages.props`
  - Depends: 2. Size: M.
  - Commit: `docs: sample messages in the aspire example`

- [x] **Task 4: Settings choose the explorer mode, read-only, MCP and a persistent emulator**
  - Outcome: `ExampleSettings` (record, every member `required`) reads the `Example` section by hand: an unknown mode stops the AppHost with "Example:ExplorerMode must be image, dockerfile or source, got 'bogus'", a flag that is not a bool with "Example:ReadOnly must be true or false, got 'yes'". The users' block is the static local function `AddServiceBusExplorer` between the markers; `ExplorerResourceExtensions` holds `WithEmulator` (the same wiring for the Dockerfile and source modes) and `WithExampleSettings`. The AppHost got a `UserSecretsId`, where Aspire keeps parameter values typed into the dashboard. Three runs:
    1. Image, MCP on, persistent emulator: healthy; `/mcp` 401 without the token, six tools with it; the explorer's `list_entities` counts `orders` 10, `audit` 4, `billing` 4 (the check Task 3 could not make in the browser); the sender log has no Azure link lines.
    2. Dockerfile, read-only, MCP on, persistent emulator again: the emulator containers of run 1 were reused (same names); the explorer runs `servicebus-explorer:<hash>` built from the repository; MCP lists only `list_entities` and `peek_messages`; `EXPLORER_READONLY=true`. `orders` held 20: the sender sends again into a reused emulator (for the docs).
    3. Source, defaults: the explorer project is healthy on a dynamic port; the dashboard shows every resource healthy and the sender `Finished (exit code: 0)`.
    - Afterwards the persistent containers, the persistent network and the built image were removed by hand, and the test token deleted. The UI's hidden controls in read-only mode were not looked at (the browser was in use elsewhere); the MCP tool list shows the setting reaches the explorer. The publish check of Task 2 was not repeated: the `IsRunMode` check is unchanged, only the code inside it.
  - Changed from the plan: `ExplorerResourceExtensions.cs` and the `UserSecretsId` are added; settings are applied after `AddServiceBusExplorer`, which takes no settings.
  - Acceptance:
    - `appsettings.json` holds `Example:ExplorerMode` (`image`), `ReadOnly`, `McpEnabled` and
      `PersistentEmulator` (all `false`), bound to a record with every member `required`.
    - An unknown mode stops the AppHost with a message naming `Example:ExplorerMode`.
    - `dockerfile` mode uses `AddDockerfile` on the repository root and `src/ServiceBusEmulatorExplorer/Dockerfile`.
      `source` mode uses `AddDotnetProject(..., o => o.ExcludeLaunchProfile = true)`. All modes share the endpoint
      mapping, the health check and the settings.
    - MCP takes `EXPLORER_MCP_TOKEN` from the secret parameter `explorer-mcp-token`. No token is committed.
  - Verify:
    - The example's build and format are clean.
    - Spec manual steps 2-5: `dockerfile` and `source` are healthy with the same counts; read-only hides the
      changing controls; MCP answers 401 without the token and 200 to `initialize` with it; a persistent emulator
      is reused by a second run.
    - An unknown mode gives the message.
    - Containers, the persistent network and the built images are removed afterwards.
  - Files: `AppHost.cs`, `ExampleSettings.cs`, `appsettings.json`
  - Depends: 2. Size: S.
  - Commit: `docs: explorer modes and settings in the aspire example`

#### Checkpoint A: every mode runs
- [x] Spec manual steps 1-6 pass (Tasks 2 and 4 above; step 6 in Task 2)
- [x] Explorer: Release build 0 warnings, unit tests 680 passed, format check clean (Task 1),
      `scripts/inspect-code.sh` no findings. The integration tests were not run: no explorer code changed
- [ ] The maintainer reviews `AppHost.cs` and `Program.cs` of the sender

### Phase 2: Kept current

- [x] **Task 5: CI builds and format-checks the example** (approved, as a workflow of its own)
  - Outcome: at the maintainer's request a separate workflow, `.github/workflows/example-aspire.yml`, not a job in `build-and-test.yml`: the example is a project of its own, and a path filter keeps it from running on unrelated changes (safe, as the check is not required). Triggers: `pull_request` and `push` to `main` on `examples/aspire/**`, `global.json`, `Directory.Build.props`, `.editorconfig`, `.config/dotnet-tools.json`, `scripts/format-csharp.sh` and the workflow file; `workflow_dispatch`. Steps as planned, actions pinned to the SHAs of `build-and-test.yml`, the NuGet cache keyed by the example's lock files. The YAML parses (Ruby); actionlint is not installed. The steps, run locally with `CI=true`, pass; with a misformatted line committed temporarily the format step exits 1 (the commit was then dropped with `git reset --hard HEAD~1`). `CLAUDE.md` lists the workflow. The real run is on the pull request.
  - Acceptance:
    - `.github/workflows/example-aspire.yml`, job `example-aspire`, `contents: read`, a timeout of 15 minutes, its own concurrency group.
    - Steps: checkout; setup-dotnet from `global.json` with the lock-file cache; tool restore; locked restore of the example; the format check with `-s examples/aspire/AspireExample.slnx`, then `git diff --exit-code -- 'examples/**/*.cs'`; Release build.
    - `build-and-test.yml` unchanged.
  - Files: `.github/workflows/example-aspire.yml`, `CLAUDE.md`
  - Depends: Checkpoint A. Size: S.
  - Commit: `ci: build the aspire example`

- [x] **Task 6: Release-please updates the image tag and skips example-only commits; Dependabot updates the
      example** (approved)
  - Outcome: `release-please-config.json` has `AppHost.cs` as a `generic` extra file and `"exclude-paths": ["examples/aspire"]` on the `.` package. The config validates against release-please's schema (ajv-cli, draft 7), but the schema allows unknown keys, so that proves little; the schema itself defines `exclude-paths` among the package options as an array of strings. Release-please's generic updater (`VERSION_REGEX`, first match on each line with `x-release-please-version`), simulated on `AppHost.cs`, changes only the tag line. `dependabot.yml`: a `nuget` entry for `/examples/aspire` (weekly, prefix `deps`, group `aspire-example-minor-and-patch`) and `exclude-paths: ["examples/**"]` on the root entry; the YAML parses. Whether GitHub accepts `exclude-paths` on a `nuget` entry shows when the file reaches the default branch (Checkpoint B).
  - Acceptance:
    - `release-please-config.json`: `extra-files` gains `{"type": "generic", "path":
      "examples/aspire/AspireExample.AppHost/AppHost.cs"}`, and the `.` package gains
      `"exclude-paths": ["examples/aspire"]`.
    - `dependabot.yml`: a `nuget` entry for `/examples/aspire` (weekly, prefix `deps`, group
      `aspire-example-minor-and-patch`), and `exclude-paths: ["examples/**"]` on the root `nuget` entry. The
      header comment says why.
  - Verify:
    - Both files parse.
    - The release-please schema (`$schema`) validates the config, for example with `npx ajv-cli` or by review
      against the schema.
    - The marked line holds only the tag constant.
    - The real checks come after the merge (Checkpoint B).
  - Files: `release-please-config.json`, `.github/dependabot.yml`
  - Depends: Checkpoint A. Size: XS.
  - Commit: `ci: keep the aspire example current`

- [x] **Task 7: Docs**
  - Outcome: `docs/aspire.md` (endpoint table, the `AddServiceBusExplorer` function and its call in run mode, why `WithReference` is not enough, health, port and a fixed one for MCP, read-only, MCP with a secret parameter, persistent emulator and its cleanup and repeated messages, connections, other AppHost languages); `examples/aspire/README.md` (prerequisites, licence note, what the dashboard shows, settings, mode commands, cleanup, build, "last run with Aspire 17.0.1"); a short "Use it with Aspire" section in the README after the compose section; `CLAUDE.md` Structure and Commands. The block in the doc and the function between the markers are identical (`diff` of both extracts). `docs/aspire.md` carries the tag with the release marker, so it was added to release-please's `extra-files`; the simulated update changes only that line, as in the README. Checked by a run: with MCP on and no token the parameter shows `ValueMissing` and the explorer waits (the dashboard's own prompt was not looked at, and the docs do not claim it). Aspire's SQL Server sets `ACCEPT_EULA=Y` (source, v17.0.1), as the licence note says. Relative links and anchors resolve; config guard and agent-config verifier clean. `site/` unchanged.
  - Changed from the plan: `release-please-config.json` gains `docs/aspire.md` (part of the release settings approved for Task 6).
  - Acceptance:
    - `docs/aspire.md`:
      - the endpoint table;
      - the image-mode explorer block, copied from `AppHost.cs`;
      - why `WithReference` is not enough;
      - read-only, MCP and its token, a persistent emulator and how to clean it up;
      - the `IsRunMode` check;
      - the connection budget;
      - TypeScript and Go AppHosts in one sentence;
      - the three modes and how to run them.
    - `examples/aspire/README.md`: prerequisites, commands, and the Aspire version it was last run with.
    - `README.md`: "Use it with Aspire" after "Add it to your compose file", a sentence and a link.
    - `CLAUDE.md`: the example under Structure, its commands, and "`docs/aspire.md` and the AppHost's explorer
      block change together".
    - `site/` unchanged.
  - Verify:
    - The block in the doc and the block between the markers in `AppHost.cs` are identical: extract both and
      `diff`.
    - Links resolve.
    - The config guard is clean.
  - Files: `docs/aspire.md`, `examples/aspire/README.md`, `README.md`, `CLAUDE.md`
  - Depends: Tasks 2-4 (final code). Size: S.
  - Commit: `docs: aspire guide`

- [x] **Task 8: The project page shows how to use the explorer with Aspire** (maintainer's request)
  - Outcome: section `#aspire` between Quick start and MCP server, with the function (generated from `AppHost.cs`, HTML-escaped, the tag marked with `<!-- x-release-please-version -->`) and the call, each with a Copy button, and links to the guide and the example; the footer links the guide. The text the Copy button copies (the code element's text: no comments, entities decoded) equals the function in `AppHost.cs` without the `// x-release-please-version` comment. Simulated release: the tag line and the compose image line change, nothing else. Previewed with `scripts/preview-site.sh` and headless Chrome under a throwaway profile (the Playwright browser was in use elsewhere): the section reads correctly in light and dark; long lines scroll inside the block (`pre { overflow-x: auto }`). `CLAUDE.md` names the page as the third copy of the block.
  - Acceptance:
    - `site/index.html` has a section `#aspire` after `#quick-start`: one paragraph, the `AddServiceBusExplorer`
      function in a code block with a Copy button, the call in run mode in a second one, and links to
      `docs/aspire.md` and `examples/aspire` on GitHub. The tag carries `<!-- x-release-please-version -->`.
    - The footer links the Aspire guide.
    - `CLAUDE.md` says the page's Aspire block mirrors `docs/aspire.md`.
  - Verify:
    - The block's text, as the Copy button copies it, equals the function in `AppHost.cs` without the
      `// x-release-please-version` comment.
    - The page parses; the simulated release changes only the tag on the marked line.
    - `scripts/preview-site.sh` serves it; the section looks right in light and dark.
  - Files: `site/index.html`, `CLAUDE.md`
  - Depends: 7. Size: S.
  - Commit: `docs: aspire on the project page`

#### Checkpoint B: complete
- [ ] The maintainer pushes `docs/aspire-example` and opens the PR
- [ ] `example-aspire`, `build-test` and `container` pass; `dependabot.yml` is accepted
- [ ] Spec success criteria 1, 2, 3 and 6 pass
- [ ] After the merge: the next release PR changes the tag in `AppHost.cs` (criterion 4). The first Dependabot PR
      for `examples/aspire` is not in the following changelog (criterion 5)
