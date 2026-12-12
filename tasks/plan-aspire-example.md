# Implementation Plan: Aspire example

Spec: [`tasks/spec-aspire-example.md`](spec-aspire-example.md). Task list: [`tasks/todo-aspire-example.md`](todo-aspire-example.md).
Branch: `docs/aspire-example`, from `main` at `a835571` (release 1.2.0).

## Overview

`examples/aspire/` gets its own solution: an AppHost that runs the emulator, a sender that fills it with sample
messages, and the explorer in one of three modes. CI builds and format-checks it in a workflow of its own, not a required check.
Release-please keeps its image tag current and ignores commits that touch only the example. Dependabot updates it
in its own pull request. `docs/aspire.md` is the user guide; the README links to it. There are seven tasks and one
pull request. The explorer's code does not change.

## Findings from the codebase and the throwaway AppHost

- **The format check would break.** `build-and-test.yml` runs `scripts/format-csharp.sh` without `-s`, and the
  script then takes the first `.sln`/`.slnx` that `find .` returns, anywhere in the tree. Once
  `examples/aspire/AspireExample.slnx` exists, CI could format and check the wrong solution. Task 1 fixes this
  first.
- **NuGet cache:** `setup-dotnet` keys its cache on `**/packages.lock.json`, so the example's lock files join the
  key with no change. An example bump also renews the explorer's cache. That is acceptable.
- **Config guard:** the pre-commit hook and CI check every tracked `appsettings*.json` anywhere, the example's
  included. The AppHost's `appsettings.json` holds only the `Example` settings, with no token and no
  `Parameters` section. Only `appsettings.json` is created: agents may not create `appsettings.*.json`, so there
  is no `appsettings.Development.json`, unlike Aspire's template.
- **Aspire CLI files:**
  - `aspire run` writes `aspire.config.json` (`{"appHost": {"path": ...}}`) next to the AppHost. One committed
    at `examples/aspire/aspire.config.json` lets `aspire run` work from that folder.
  - `aspire publish` writes to `aspire-output/`, which goes into `.gitignore`.
- **Root build props** apply to the example once imported: `net11.0`, warnings as errors, code style on build, lock
  files, locked restore in CI, the version from `version.txt`, and the git-hook registration target (harmless).
- **Proved on 2026-12-12 with the scratch AppHost:**
  - All three modes reached the emulator.
  - `Microsoft.NET.Sdk` with `Aspire.Hosting.AppHost` and `Aspire.Hosting.Dotnet` builds.
  - `AddProject` and `AddProject<T>` are obsolete, and no `Projects.*` types are generated.
  - `Microsoft.Bcl.Cryptography` 11.0.1 clears NU1903.
  - Without the `IsRunMode` check, a Docker Compose publish fails; with it, the publish succeeds and has no
    explorer.
  - `AddDotnetProject(name, path, Action<ProjectResourceOptions>)` exists, so `ExcludeLaunchProfile` works in
    source mode.

## Architecture Decisions

- **Format script first.** The solution lookup is limited to the repository root (`-maxdepth 1`), so the default
  run keeps meaning `ServiceBusEmulatorExplorer.slnx`. It is its own commit, because it changes what CI checks.
- **The explorer block is one method.** A static local function `AddServiceBusExplorer(builder, serviceBus)` at the
  end of `AppHost.cs`, between `// <explorer>` and `// </explorer>`: the published image wired to the emulator,
  exactly what users copy. The example applies its settings afterwards (`WithExampleSettings`), and the Dockerfile
  and source modes use the same wiring through `WithEmulator` in `ExplorerResourceExtensions.cs`. `docs/aspire.md`
  copies the function, and Task 7 compares the two with a one-line `diff`, after formatting.
- **Settings are bound once** into an `ExampleSettings` record (`ExplorerMode` as an enum), validated at start.
  An unknown mode throws with the setting's name.
- **The sender is plain and short.** `Host.CreateApplicationBuilder`, `AddAzureServiceBusClient("messaging")`, one
  method that sends the fixed set, then the host stops. No ServiceDefaults project, to keep the example to what is
  needed for the explorer.
- **Sample data is fixed and invented.** It is not Bogus-generated, so every run looks the same and the doc can
  describe it.
- **Dependabot and release-please change in one task**, because both exist only to keep the example's versions in
  step and both need approval.
- **Commits use `docs:`.** The example is documentation that runs, and a `docs:` squash commit releases nothing
  new by itself.

## Dependency Graph

```
Task 1: format script finds only the root solution
        │
Task 2: example runs with the published image (solution, props, AppHost, gate)   ← packages need approval
        │
        ├── Task 3: sender fills the emulator
        │
        └── Task 4: settings: explorer modes, read-only, MCP, persistent emulator
                │
        Checkpoint A: every mode runs; maintainer reviews the AppHost code
                │
        ├── Task 5: workflow example-aspire.yml               ← CI change needs approval
        ├── Task 6: release-please and Dependabot settings    ← needs approval
        └── Task 7: docs (docs/aspire.md, example README, README, CLAUDE.md)
                │
        Checkpoint B: PR green; after merge: release PR and Dependabot behave
```

Tasks 3 and 4 both need Task 2 but not each other. Tasks 5, 6 and 7 need Checkpoint A but not each other. Task 7
goes last, so that it copies the final code.

## Task List

### Phase 1: Runs

- [x] Task 1: The format script finds only the root solution
- [x] Task 2: The example runs the emulator and the published explorer image
- [x] Task 3: The sender fills the emulator with sample messages
- [x] Task 4: Settings choose the explorer mode, read-only, MCP and a persistent emulator

### Checkpoint A: Every mode runs

- [ ] The spec's manual steps 1-6 pass. Containers, networks and images are removed afterwards.
- [ ] The explorer's own build, tests, format check and inspection pass.
- [ ] The maintainer reviews `AppHost.cs` and the sender, the code users will copy.

### Phase 2: Kept current

- [x] Task 5: CI builds and format-checks the example (workflow `example-aspire.yml`)
- [x] Task 6: Release-please updates the image tag and skips example-only commits; Dependabot updates the example
- [x] Task 7: Docs: `docs/aspire.md`, the example README, the README section, `CLAUDE.md`
- [x] Task 8: The project page shows how to use the explorer with Aspire (added at the maintainer's request)

### Checkpoint B: Complete

- [ ] Spec success criteria 1, 2, 3 and 6 pass on the pull request.
- [ ] After the merge: the next release PR updates the tag (criterion 4), and the first example-only Dependabot PR
      stays out of the changelog (criterion 5).

## Risks and Mitigations

| Risk | Impact | Mitigation |
|---|---|---|
| CI only builds the example; a runtime break (a new Aspire endpoint name, a changed emulator) goes unnoticed | Medium | The example README names the Aspire version it was last run with; whoever merges an Aspire bump runs `aspire run` once. Running it in CI is out of scope (spec) |
| The format script change makes CI check a different solution set | Low | Task 1 checks that the default run formats `ServiceBusEmulatorExplorer.slnx` as before, and CI on the PR shows it |
| `jb cleanupcode` formats the AppHost differently from what the doc shows | Low | Task 7 copies the block after formatting and diffs it |
| Dependabot rejects `exclude-paths` on a `nuget` entry | Low | GitHub validates `dependabot.yml` on push; then drop the root exclusion and watch the first run |
| The generic updater changes more than the tag on the marked line | Low | The marked line holds only the tag constant; Task 6 checks it with release-please's regex |
| A later Aspire release brings a patched `Microsoft.Bcl.Cryptography`, or a newer one than the pin | Low: downgrade warning NU1605 fails the build | The pin's comment says when to remove it; the build fails loudly, not silently |
| The Dockerfile mode's first build is slow (restore and publish inside Docker) | Low | Only in `dockerfile` mode; the README says so |
| An MCP token typed into the dashboard lands in user secrets | Low: local only | Nothing goes into the repository; the doc names where Aspire keeps it |

## Open Questions

- None blocking. Task 2 adds packages, and Tasks 5 and 6 change CI and release settings. Each needs the
  maintainer's approval before it starts.
- The spec, this plan and the task list are committed together after the plan is approved:
  `docs: spec and plan for the aspire example`.
