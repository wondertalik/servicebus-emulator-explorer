# Spec: Code coverage with Codecov

Status: done, merged in #28 (`1f847ff`); requiring `codecov/patch` is issue #30. Kept apart from `tasks/spec.md`, which this change does not touch.

## Assumptions

1. The repository is public: `wondertalik/servicebus-emulator-explorer` on GitHub.
2. Codecov's free plan is used. It is free for public repositories, with unlimited users and uploads.
3. Tests keep running on Microsoft.Testing.Platform (set in `global.json`), with xunit.v3 4.0.4.
4. `build-and-test.yml` runs on every `pull_request` and on `push` to `main`. A change of only `*.md`, `docs/` and `site/` skips `build-test` by `if:`.
5. The maintainer installs the Codecov GitHub App and changes branch protection. No agent does either.

## Objective

Measure how much of the app the tests exercise, and show it where a change is reviewed, so that a pull request that adds untested code is noticed before it is merged.

User stories:
- As the maintainer, I see on every pull request how many of the changed lines the tests cover, and which files gained or lost coverage.
- As the maintainer, I can make a pull request whose changed lines are poorly covered fail a check.
- As a contributor from a fork, I get the same report without any secret.
- As a visitor, I see the coverage of `main` as a badge in the README.

Out of scope:
- GitHub Code Quality coverage and its CodeQL analysis. Its coverage reads Cobertura only, its gate is in public preview, and its price for public repositories is not stated. Either can be looked at later on its own.
- Codecov Test Analytics (JUnit XML test results, flaky tests).
- Coverage of the `container` job.
- A check that fails on the coverage of the whole repository.
- A badge on the project page (`site/`).

## Tech Stack

| Part | Choice |
|---|---|
| Coverage collector | `Microsoft.Testing.Extensions.CodeCoverage`, the Microsoft.Testing.Platform extension. The VSTest form `--collect "XPlat Code Coverage"` does not work on this runner. coverlet and ReportGenerator are not used. |
| Report format | Cobertura XML, which Codecov reads |
| Service | [Codecov](https://codecov.io) |
| Upload | `codecov/codecov-action` v7 (v7.1.1, the latest release; the docs still show v5), signing in by OIDC |
| Configuration | `codecov.yml` at the repository root |

Codecov has no current .NET example. Its only C# example (`codecov/example-csharp`, linked from its supported-languages page) uses OpenCover on AppVeyor with .NET Framework 4.5.2, and none of it applies. This setup follows the Microsoft.Testing.Platform and `codecov-action` documentation instead.

### Service behaviour

Codecov merges the reports of one commit, posts a comment on the pull request and sets two status checks:

- `codecov/patch`: the coverage of the lines the pull request adds or changes. **Fails below 80 %.**
- `codecov/project`: the coverage of the whole app compared with the base commit. **Informational: it reports and never fails.**

### Collection

- The package is added to both test projects, with its version in `Directory.Packages.props`.
- Reports are written as Cobertura: `--coverage --coverage-output-format cobertura --coverage-output <file>`.
- Measured: the `ServiceBusEmulatorExplorer` assembly only. Test assemblies and generated code are excluded through one coverage-settings file passed with `--coverage-settings`.
- The unit and the integration run each write one report, and Codecov merges them. The integration tests run the app in process (`WebApplicationFactory`), so their coverage counts.
- A plain local `dotnet test` stays as it is. Coverage is collected only when asked for.

### CI

- Only the `build-test` job of `build-and-test.yml` changes. No job is renamed and no job is added.
- Its two test steps add the coverage options and write into `TestResults/unit` and `TestResults/integration`.
- A step after them uploads both files with `codecov/codecov-action` v7: `files` with both paths, `disable_search: true`, `plugins: noop`, `use_oidc: true`. `disable_search` stops the search for report files; `plugins: noop` stops the CLI's report generators (xcode, gcov, coverage.py), which run on any OS, find nothing in .NET and only log warnings.
- The upload signs in by OIDC: `build-test` gains `id-token: write`, and the workflow default stays `contents: read`. No upload token is stored. Pull requests from forks upload without a token, because the action names their branch `fork:branch`.
- `fail_ci_if_error` is true on pushes to `main` and false on pull requests. A Codecov outage then does not block a pull request, but a missing report for `main` is noticed.
- On pull requests the upload step also has `continue-on-error`: the action fetches its OIDC token in a step of its own that throws when no token is issued (possible on Dependabot pull requests), and `fail_ci_if_error` does not cover that step. Forks are not affected: the action skips OIDC for them and uploads tokenless.
- The upload does not run when a test step failed.
- A docs-only change still skips `build-test`, so it uploads nothing. Codecov's default `if_not_found: success` then passes the check.

### `codecov.yml`

```yaml
coverage:
  status:
    project:
      default:
        target: auto
        informational: true
    patch:
      default:
        target: 80%
comment:
  layout: "condensed_header, diff, files"
  require_changes: false
```

The file has no flags, components or carryforward, because both test projects run on every build and there is one app assembly.

### Badge

One Codecov badge for `main` at the top of `README.md`, linking to the repository on codecov.io:
`https://codecov.io/gh/wondertalik/servicebus-emulator-explorer/branch/main/graph/badge.svg`.

## Commands

```bash
# Unit tests with coverage, as CI runs them
dotnet test tests/ServiceBusEmulatorExplorer.UnitTests --configuration Release \
  --results-directory TestResults/unit \
  --coverage --coverage-output-format cobertura --coverage-output coverage.cobertura.xml \
  --coverage-settings "$PWD/tests/CodeCoverage.config"

# Integration tests with coverage (Docker required)
dotnet test tests/ServiceBusEmulatorExplorer.IntegrationTests --configuration Release \
  --results-directory TestResults/integration \
  --coverage --coverage-output-format cobertura --coverage-output coverage.cobertura.xml \
  --coverage-settings "$PWD/tests/CodeCoverage.config"

# After the package change
dotnet restore --force-evaluate        # regenerate packages.lock.json
dotnet restore --locked-mode           # as CI does
```

The settings file is `tests/CodeCoverage.config`. Its path must be absolute: the test app resolves a relative one from its own working directory, not the repository root. The options live in the workflow; there is no script.

## Project Structure

```
tasks/spec-code-coverage.md             # this spec
codecov.yml                             # Codecov status checks and comment
tests/CodeCoverage.config               # modules measured (the app assembly only)
.github/workflows/build-and-test.yml    # build-test: coverage options, upload step, id-token: write
Directory.Packages.props                # + Microsoft.Testing.Extensions.CodeCoverage
tests/*/*.csproj, packages.lock.json    # package reference, regenerated lock files
README.md                               # badge
CLAUDE.md                               # coverage command
```

## Code Style

Follow the workflow's existing conventions:

```yaml
      - name: Upload coverage to Codecov
        if: ${{ success() }}
        uses: codecov/codecov-action@<commit sha> # v7.x.y
        with:
          files: TestResults/unit/coverage.cobertura.xml,TestResults/integration/coverage.cobertura.xml
          disable_search: true
          use_oidc: true
          fail_ci_if_error: ${{ github.event_name == 'push' }}
```

- Every action is pinned to a commit SHA, with its version in a comment after it.
- A step name says what the step does. A comment above a step explains a choice that is not obvious, in one or two lines.
- Permissions are granted per job, never workflow-wide.
- In `.csproj` and `.props` files, versions live only in `Directory.Packages.props` (central package management).

## Testing Strategy

- No new test. The change is checked by running it:
  - Locally: both test projects, run with the coverage options, write a Cobertura file that names classes of the app and none of the test assemblies.
  - In CI, on the pull request of this change: the upload succeeds by OIDC, Codecov posts its comment, and `codecov/patch` and `codecov/project` appear.
- The existing tests, the format check and the code inspection pass unchanged. A run without the coverage options behaves as before.
- `tasks/spec.md` says "No coverage percentage gate" under Testing Strategy. It is left as it is, at the maintainer's request; for coverage, this spec applies.

## Boundaries

Always:
- Pin `codecov/codecov-action` to a commit SHA, with the version in a comment.
- Keep the job names `build-test` and `container`, which are required checks.
- Restore with `--locked-mode`, and regenerate the lock files with `--force-evaluate` after the package change.
- Format, build and run both test projects before calling a task done.

Ask first:
- Adding the coverage package, or any other package.
- Each change to `build-and-test.yml`.
- Making `codecov/project` fail a check, changing the patch target, or adding flags or components.
- Sending anything to Codecov other than the Cobertura reports.

Never:
- Store a Codecov upload token in the repository or the workflow.
- Install the Codecov GitHub App or change branch protection; the maintainer does that.
- Push, tag or switch branches.
- Change `global.json`.

## Success Criteria

1. Both test projects, run with the coverage options, write a Cobertura report that covers only the app assembly.
2. On the pull request of this change, the `build-test` job uploads both reports without a token, and Codecov comments with the patch coverage and a file list.
3. `codecov/patch` fails a pull request whose changed lines are less than 80 % covered. `codecov/project` never fails.
4. After the merge, the README badge shows the coverage of `main`.
5. A docs-only pull request still skips `build-test` and is not blocked by Codecov.
6. `build-test`, `container`, the format check and the code inspection pass, and no secret was added.

## Maintainer Setup

Once, before the pull request of this change:

1. Sign in at codecov.io with GitHub and install the Codecov GitHub App on this repository only ("Only select repositories"). Check the permissions it asks for on the install screen.
2. On codecov.io, check that the repository's default branch is `main`.

After the first report on `main`:

3. If pull requests should be blocked by low patch coverage, add `codecov/patch` to the required status checks of `main`. `codecov/project` stays optional.

## Decisions

| Topic | Decision |
|---|---|
| Service | Codecov, not GitHub Code Quality coverage |
| Collector | `Microsoft.Testing.Extensions.CodeCoverage`, Cobertura |
| Measured | The app assembly, from the unit and integration runs |
| Authentication | OIDC, no stored token |
| Checks | `codecov/patch` at 80 %, may be made required; `codecov/project` informational |
| Badge | README only |
| Test Analytics | Not part of this change |

## Open Questions

- ~~Which version of the coverage package matches the Microsoft.Testing.Platform version that xunit.v3 4.0.4 brings in.~~ Settled: 18.12.0, which needs Microsoft.Testing.Platform 2.5.0 or later; the repository resolves 2.5.3.
- Whether the paths in the Cobertura report need path fixing. This shows on the first upload. Codecov fixes paths by default by matching them to the repository's files. If a file shows as missing, `codecov.yml` gets `fixes: ["/home/runner/work/servicebus-emulator-explorer/servicebus-emulator-explorer/::"]`, which turns the runner's absolute paths into repository paths.
