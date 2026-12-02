# Config secret guard

Committed `appsettings*.json` and `local.settings.json` files are templates. They stay
readable to AI coding agents (see `docs/agent-secret-access.md`), so they must never hold a
real credential. This guard enforces that by machine instead of by review.

## The rule

`scripts/config-guard/check-config-secrets.sh` parses every tracked `appsettings*.json` and
`local.settings.json`, anywhere in the repository, with `jq`. A string value is **sensitive**
when its key ends with `Key`, `Secret`, `Password`, `Pwd`, `Token`, `ConnectionString`, `Dsn`
or `Certificate` (case-insensitive), or when the value itself carries a credential segment
such as `AccountKey=`, `SharedAccessKey=`, `AccessKey=`, `Password=`, `Pwd=` or
`client_secret=`.

Key matching also covers plural forms (`ApiKeys`), `Credential` and `Passphrase`, and the
value rule covers SAS tokens (`SharedAccessSignature=`, `sig=`). Control characters inside a
value are treated as `?`, so a value cannot hide behind a line break.

A sensitive value passes only when it is one of:

1. an empty string;
2. a placeholder: `<SET VIA ENV>`, `[secret]`, `${SOME_VAR}`;
3. a value listed in `scripts/config-guard/allowed-values.txt`. Connection strings are checked
   segment by segment over every credential segment the detector knows, so
   `Endpoint=sb://localhost;SharedAccessKeyName=RootManageSharedAccessKey;SharedAccessKey=SAS_KEY_VALUE;UseDevelopmentEmulator=true;`
   passes because the emulator key is on the list, and an allowed value cannot mask an unknown
   `client_secret` next to it.

Anything else fails with `file:key:path: reason`. Exit codes: 0 clean, 1 findings, 2 for
invalid JSON, a missing allowlist, or `jq` not installed.

The guard parses `appsettings.json` as plain JSON, so that file must not contain comments.

## The allowlist

`allowed-values.txt` holds one value per line with a trailing `# reason`. It starts with only
the Service Bus emulator's public key, `SAS_KEY_VALUE`. Only three kinds of value belong there:

- well-known local emulator keys;
- documented placeholders and descriptive names used as template values;
- test values that are fake by construction.

Exceptions are always by value, never by path. Test projects' `appsettings.json` files are not
exempt: a real secret pasted there still fails. Adding a value is a review question in the
pull request that adds it. A new real credential is never the answer; use environment
variables or user secrets.

## Where it runs

- **CI, the gate.** `.github/workflows/config-secret-guard.yml`, job `config-secret-guard`, runs
  the self-test and the full validator on every pull request and push to `main`, with no path
  filter. Make the job a required status check on `main` (see the spec's Maintainer Setup); the
  required check is bound to the job name, so do not rename it.
- **Locally, the convenience.** `.githooks/pre-commit` validates the staged config files.
  The hooks directory is registered per clone by the `RegisterGitHooks` target in
  `Directory.Build.props`, which runs `git config core.hooksPath .githooks` during
  `dotnet restore`. Nothing is written outside the clone's own `.git/config`. The target is
  skipped when `CI=true`, when `SKIP_GIT_HOOKS=1`, and in Docker builds (no `.git`). Because
  `core.hooksPath` replaces the default hooks directory, the repo hook first runs your own
  `.git/hooks/pre-commit` if one exists and is executable, then the validator.

Local validation needs `jq`: `brew install jq` on macOS, `apt install jq` on Ubuntu. Without it
the hook prints one warning line and lets the commit through; CI still enforces.

## Commands

```bash
# Everything CI checks
scripts/config-guard/test-check-config-secrets.sh
scripts/config-guard/check-config-secrets.sh

# Only staged files (what the hook runs)
scripts/config-guard/check-config-secrets.sh --staged

# One or more explicit files
scripts/config-guard/check-config-secrets.sh path/to/appsettings.json

# Skip the local hook once (CI still enforces)
SKIP_GIT_HOOKS=1 git commit -m "..."
```

## Files

```
scripts/config-guard/check-config-secrets.sh       validator (POSIX sh + jq)
scripts/config-guard/sensitive-leaves.jq           jq program listing sensitive string leaves
scripts/config-guard/allowed-values.txt            allowlist with reasons
scripts/config-guard/test-check-config-secrets.sh  self-test over fixtures/
scripts/config-guard/fixtures/                     good, bad and error samples (invented values only)
.githooks/pre-commit                               local hook
Directory.Build.props                              RegisterGitHooks target
.github/workflows/config-secret-guard.yml          CI job
```
