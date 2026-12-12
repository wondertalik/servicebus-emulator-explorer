# Implementation Plan: Code coverage with Codecov

Spec: [`tasks/spec-code-coverage.md`](spec-code-coverage.md). Task list: [`tasks/todo-code-coverage.md`](todo-code-coverage.md).
Branch: `ci/code-coverage`, from `main` at `5c3050a`.

## Overview

The tests get coverage collection, reported as Cobertura and limited to the app assembly. The `build-test` job uploads both reports to Codecov by OIDC. `codecov.yml` sets a patch check at 80 % and an informational project check. The README gets a badge and the coverage command. There are four tasks and one pull request. The maintainer sets up Codecov before the pull request is pushed.

## Findings from the codebase

- Tests run on Microsoft.Testing.Platform **2.5.3** (brought in by xunit.v3 4.0.4, resolved in both `packages.lock.json`).
- **`Microsoft.Testing.Extensions.CodeCoverage` 18.12.0** is the latest stable version and depends on `Microsoft.Testing.Platform` >= 2.5.0, so it matches. This settles the spec's first open question. The package asks for licence acceptance (Microsoft's licence, free to use). That goes in the commit message and the PR description.
- Package versions are central (`Directory.Packages.props`), with `CentralPackageTransitivePinningEnabled`. A new transitive package that a project already pins could raise a restore warning, which the build treats as an error.
- `.gitignore` ignores `coverage*.xml` and `[Tt]est[Rr]esult*/`. Report files therefore stay out of git. A settings file named `coverage*.xml` would be ignored too, so it is named **`tests/CodeCoverage.config`** (verified with `git check-ignore`).
- `build-test` already writes test results to `TestResults/unit` and `TestResults/integration`, and uploads them as an artifact on failure.
- Every action in the workflow is pinned to a commit SHA, with its version in a comment.
- The workflow's permissions default is `contents: read`. No job declares its own permissions yet.
- The README's "Contributing" section lists the `dotnet test` commands (lines 303 and 304).
- `actionlint` is not installed. The workflow is checked by a YAML parse and by its first run.

## Architecture Decisions

- **Settings file, not a script.** `tests/CodeCoverage.config` lists the modules: the regex `.*[\\/]ServiceBusEmulatorExplorer\.dll$` includes the app only, and `obj/` sources are excluded so that source-generated code (logging, regex) is not counted. The workflow passes the options. A plain `dotnet test` is unchanged.
- **One upload step for both reports.** Codecov merges them, so no flags are needed.
- **`id-token: write` on `build-test` only.** It replaces that job's inherited `contents: read`, so the job declares both permissions.
- **`fail_ci_if_error: ${{ github.event_name == 'push' }}`.** A failed upload blocks `main`, but not a pull request.
- **The badge lands in the same pull request.** Until the first report on `main`, it shows "unknown".

## Dependency Graph

```
Maintainer: install the Codecov App (spec: Maintainer Setup 1-2)
        │
Task 1: coverage collected locally (package, settings file, lock files)
        │
Task 2: CI uploads to Codecov (workflow, codecov.yml)
        │
Checkpoint A: first upload on the PR (paths, comment, checks)
        │
Task 3: path fixes, only if Checkpoint A shows missing files
        │
Task 4: badge, docs, tasks/spec.md line
        │
Checkpoint B: merge; badge shows main; maintainer may require codecov/patch
```

Task 4 does not depend on Task 3, and can be done before it.

## Task List

### Phase 1: Collect

- [ ] Task 1: Collect coverage locally as Cobertura, app assembly only

### Phase 2: Report

- [ ] Task 2: Upload both reports from `build-test` to Codecov by OIDC

### Checkpoint A: First upload

- [ ] Maintainer pushes the branch and opens the pull request
- [ ] `build-test` uploads both reports; Codecov comments; `codecov/patch` and `codecov/project` appear
- [ ] Every source file in the comment resolves to a repository file (otherwise do Task 3)

### Phase 3: Finish

- [ ] Task 3 (only if needed): path fixes in `codecov.yml`
- [ ] Task 4: README badge and coverage command, `CLAUDE.md` command, `tasks/spec.md` gate line

### Checkpoint B: Complete

- [ ] Every success criterion of the spec passes
- [ ] Maintainer merges, and decides whether `codecov/patch` becomes a required check

## Risks and Mitigations

| Risk | Impact | Mitigation |
|---|---|---|
| The coverage package's transitive dependencies (System.Text.Json 10.0.10 and others) clash with central pinning | Medium: restore or build fails | Restore with `--force-evaluate`, then build in Release. If a downgrade warning appears, report it before pinning anything |
| The integration run under coverage gets slower or times out (the job has a 30-minute limit) | Medium | Time both runs locally with and without coverage, and record the difference in Task 1 |
| The module regex also matches the test assemblies, or matches nothing | Medium: wrong or empty report | Task 1 checks the report's `<package>` names |
| Codecov does not map the runner's absolute paths | Low: files show as missing | Task 3, one `fixes:` line |
| The OIDC upload fails on the first PR (App not installed, wrong permission) | Low: PR uploads do not fail CI | `fail_ci_if_error` is false on PRs. Check the step log at Checkpoint A |
| A fork PR cannot get an OIDC token | Low | The action falls back to a tokenless upload for `fork:branch`. Confirm on the first fork PR |

## Open Questions

- None blocking. Task 1 adds a package and Task 2 changes CI, and both need the maintainer's approval before they start.
