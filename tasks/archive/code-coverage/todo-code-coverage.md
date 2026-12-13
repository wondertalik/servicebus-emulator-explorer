# Todo: Code coverage with Codecov

Spec: [`spec-code-coverage.md`](spec-code-coverage.md). Plan: [`plan-code-coverage.md`](plan-code-coverage.md).
One commit per reviewed task, on `ci/code-coverage`.

### Before Task 2: maintainer

- [x] Sign in at codecov.io and install the Codecov GitHub App on this repository only. Check the permissions on the install screen.
- [x] On codecov.io, the repository's default branch is `main`.

### Phase 1: Collect

- [x] **Task 1: Collect coverage locally as Cobertura, app assembly only** (approved)
  - Outcome: 18.12.0 restores with no warning; only the test lock files changed. Unit: 596 passed, 83 % lines, one `<package>` (the app), 251 classes, no `obj/` or test files. Integration: 197 passed, 63 % lines, 351 s with coverage against about 343 s for the whole suite without it, so the overhead is negligible. Without the options all 793 pass; format check and inspection clean.
  - Learned: `--coverage-settings` needs an **absolute path**, because a relative one is resolved from the test app's working directory. An XML comment containing `--` makes the file invalid, and the extension only says "doesn't exist or is invalid". The report's `filename`s are absolute paths, with no `<sources>`.
  - Acceptance:
    - `Microsoft.Testing.Extensions.CodeCoverage` 18.12.0 is in `Directory.Packages.props` (Tests group) and referenced by both test projects, and the lock files are regenerated.
    - `tests/CodeCoverage.config` includes only `ServiceBusEmulatorExplorer.dll` and excludes sources under `obj/`.
    - Both test projects, run with `--coverage --coverage-output-format cobertura --coverage-output coverage.cobertura.xml --coverage-settings tests/CodeCoverage.config`, write `TestResults/<unit|integration>/coverage.cobertura.xml`. Each has one `<package>`, the app, with app classes and no test classes.
    - Without the options, `dotnet test` behaves and passes as before.
  - Verify:
    - `dotnet restore --force-evaluate`, then `dotnet restore ServiceBusEmulatorExplorer.slnx --locked-mode`
    - `dotnet build ServiceBusEmulatorExplorer.slnx --configuration Release`
    - Unit and integration runs with the options, timed; count the `<package name=` entries in both reports.
    - `dotnet test ServiceBusEmulatorExplorer.slnx` without the options.
    - `scripts/inspect-code.sh`
  - Files: `Directory.Packages.props`, `tests/CodeCoverage.config`, both test `.csproj`, both `packages.lock.json`
  - Depends: none. Size: M.
  - Commit: `test: collect code coverage as cobertura`

### Phase 2: Report

- [x] **Task 2: Upload both reports from `build-test` to Codecov by OIDC** (approved)
  - Outcome: `codecov/codecov-action` v7.1.1 (`303a32d`), not v5: v6 moved to Node 24 and v7 changed the account that signs the CLI; the inputs used here are unchanged. The settings path is `"$GITHUB_WORKSPACE/tests/CodeCoverage.config"` (an environment variable, not an expression in `run:`). Both YAML files parse; codecov.io/validate says "Valid!"; the workflow's unit-test command, run locally, writes the trx and the Cobertura report. The workflow comment on permissions now names the exception. Forks: the action skips OIDC itself and uploads tokenless as `fork:branch`. Its OIDC token is fetched in a separate `github-script` step that throws when no token is issued (possible on Dependabot PRs), which `fail_ci_if_error` does not cover, so the step has `continue-on-error` on pull requests.
  - Acceptance:
    - `build-test` declares `permissions: contents: read, id-token: write`. Workflow-level permissions are unchanged.
    - Both test steps add the coverage options from Task 1, with the settings path as `${{ github.workspace }}/tests/CodeCoverage.config`. The trx options and the result directories are unchanged.
    - A step "Upload coverage to Codecov" after the integration tests uses `codecov/codecov-action`, pinned to the commit SHA of its latest release with the version in a comment. It sets `files` to both reports, `disable_search: true`, `use_oidc: true`, and `fail_ci_if_error: ${{ github.event_name == 'push' }}`.
    - `codecov.yml` at the root holds exactly the spec's configuration.
    - No job is renamed. The `changes` job and the docs-only skip are unchanged.
  - Verify:
    - Both YAML files parse (`ruby -ryaml -e 'YAML.load_file(ARGV[0])' <file>`, or another parser on hand).
    - Diff review: only `build-test` changed.
    - `curl --data-binary @codecov.yml https://codecov.io/validate` returns "Valid!". The file has no secrets and is public in the repository anyway.
    - The real check is Checkpoint A.
  - Files: `.github/workflows/build-and-test.yml`, `codecov.yml`
  - Depends: 1, and the maintainer steps above. Size: S.
  - Commit: `ci: upload code coverage to codecov`

#### Checkpoint A: first upload
- [x] The maintainer pushes `ci/code-coverage` and opens the PR (#28)
- [x] The upload step succeeds by OIDC: the CLI got the OIDC token as `-t <redacted>`, found both files and queued the upload, on the PR and on `main` (`1f847ff`). Its warnings about xcrun, gcov and coverage.py come from search plugins and are harmless
- [x] `codecov/patch` and `codecov/project` appear and pass on #28. The first comment was Codecov's welcome message, because `main` had no report to compare against yet; the coverage comment starts with the next PR
- [x] The files open as repository files on codecov.io: everything is under `src/ServiceBusEmulatorExplorer`, so default path fixing works and Task 3 is not needed

### Phase 3: Finish

- [x] ~~**Task 3: Path fixes**~~ Not needed: Checkpoint A showed every file resolving
  - Acceptance: `codecov.yml` gets `fixes: ["/home/runner/work/servicebus-emulator-explorer/servicebus-emulator-explorer/::"]`, or the prefix the report actually shows. After the next upload, every file resolves.
  - Verify: codecov.io file view of the next upload; `codecov.yml` still validates.
  - Files: `codecov.yml`
  - Depends: Checkpoint A. Size: XS.
  - Commit: `ci: fix codecov paths`

- [x] **Task 4: Badge and docs**
  - Outcome: badge under the README title (the URL answers with an SVG; it reads "unknown" until `main` has a report). Coverage bullet and command in "Contributing"; the command, run as written, passes and writes the report. One line in `CLAUDE.md` Commands. Config guard clean. Done in the same PR as Tasks 1 and 2, at the maintainer's request.
  - Acceptance:
    - `README.md`: a Codecov badge for `main` under the title, linking to the repository on codecov.io. In "Contributing", the coverage command and one sentence: Codecov comments on pull requests and the changed lines need 80 % coverage.
    - `CLAUDE.md` Commands: the coverage command, one line.
    - `site/` unchanged (no badge on the project page).
  - Verify: the README renders (badge image URL and link correct); `scripts/config-guard/check-config-secrets.sh` clean; the docs-only change rule would skip CI for this commit alone.
  - Files: `README.md`, `CLAUDE.md` (`tasks/spec.md` is left untouched, at the maintainer's request)
  - Depends: 2 (the command matches the workflow). Size: S.
  - Commit: `docs: coverage badge and command`

#### Checkpoint B: complete
- [x] Success criteria 1, 2, 4 and 6 pass. 3 (a PR below 80 % fails `codecov/patch`) and 5 (a docs-only PR is not blocked) are by configuration and are seen on the first such PR. Requiring the check is issue #30
- [x] CI green on the PR; the maintainer merged #28 as `1f847ff`
- [x] After the first `main` report the badge shows 92 % (unit and integration merged; 2841 of 3085 lines). `codecov/patch` stays optional; making it required is issue #30
