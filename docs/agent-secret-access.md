# Agent secret access

AI coding agents working in this repository must not read files that hold real credentials.
Every control lives in the repository: a fresh clone is protected with no setup step, and
nothing depends on a developer's home directory or machine settings. CI verifies that the
config still carries every protected pattern: `.github/workflows/agent-config-check.yml`, job
`agent-config-check`, runs the verifier and both hook self-tests on every pull request and push to
`main`, with no path filter. Make the job a required status check on `main` (see the spec's
Maintainer Setup); the required check is bound to the job name, so do not rename it.

This is a policy layer, not a security boundary. Agents run as the developer's own account.
See "Known gaps" below.

## Protected set

The single source of truth is `scripts/agent-hooks/protected-patterns.txt`:

| Pattern | What it covers |
|---|---|
| `.env`, `.env.*` | the hand-made compose file with the SQL Server password (see README) |
| `**/appsettings.*.json` | per-environment variants (`Development`, `Production`, ...); none is committed, and none should exist |
| `certs/**`, `**/*.pfx`, `**/*.key`, `**/*.pem` | TLS keys and certificate bundles |
| `~/.microsoft/usersecrets/**` | the dotnet user-secrets store, outside the repo |
| `dotnet user-secrets list` | prints every user secret in plain text |

Not protected on purpose: the committed `appsettings.json` (the configuration template, kept
clean by the config secret guard in `docs/config-secret-guard.md`) and `global.json`.

## Per-agent mechanism

**Claude Code**, `.claude/settings.json` (committed):

- `permissions.deny` holds a `Read(//**/...)` rule for every pattern. The `//**/` prefix
  anchors the rule to the whole disk, so it holds whether the session was started at the
  repo root or in a subdirectory. A Read deny also blocks Edit, Write, Grep, Glob, `@file`
  mentions, and the file commands Claude Code recognises inside Bash (`cat`, `head`, `tail`,
  `sed`, `ls`, redirections, and file arguments such as `--env-file`). Deny rules apply in
  every permission mode, including bypass.
- `Bash(dotnet user-secrets list*)` is denied; other `dotnet user-secrets` subcommands ask.
- `permissions.blockReadsOutsideWorkingDirectories: false` lets the file tools read paths
  outside the clone. The user-secrets store is then covered only by its
  `Read(~/.microsoft/usersecrets/**)` deny rule and the Bash hook below, so neither may be
  removed.
- A `PreToolUse` hook on Bash runs `scripts/agent-hooks/deny-secrets.sh claude` and refuses
  any shell command that names a protected file, whatever it does with it (`cat`, `sed`,
  `cp`, a redirect, `docker compose --env-file`, a heredoc that quotes the name), any
  `dotnet user-secrets list`, and any recursive search (`grep -r`, `rg`, `git grep`, `find -exec`)
  that is not limited to safe file types. Hook changes are picked up by new sessions.

**Codex**, `.codex/config.toml` (committed, loaded once the project is trusted in Codex):

- `default_permissions = "agent-secrets"` selects a permission profile that extends
  `:workspace` and denies the same patterns at the sandbox level. The deny is enforced by the
  OS sandbox, so a subprocess cannot open the file either.
- On Linux the glob matches are enumerated when the sandbox starts; a protected file created
  mid-session stays readable until the next session.

**Copilot CLI and VS Code agent mode**, `.github/hooks/deny-secrets.json`:

- A `preToolUse` hook runs `scripts/agent-hooks/deny-secrets.sh copilot` and returns a deny
  decision for the same cases. Copilot has no path-based exclusion that reaches outside the
  workspace, so the hook is the only layer for the user-secrets store.

Other agents (Cursor, Gemini CLI, ...) are not covered.

## Known gaps

1. **Path-less recursive reads.** `grep -r Password src/` reaches protected files without
   naming them. Claude Code's rules only cover recognised file commands, so the hook refuses
   recursive searches (`grep -r`/`-R`/`--recursive`, `rg`, `ag`, `ack`, `git grep`,
   `find -exec`) unless the command is limited to a safe file type (`cs`, `csproj`, `props`, `slnx`, `razor`,
   `css`, `js`, `md`, `sh`, `yml`, `yaml`, `ts`, `tsx`, `http`, `txt`), for example
   `--include='*.cs'`, `-g '*.razor'` or `-- '*.cs'`. Naming `*.json` anywhere in the command
   cancels that exception, and `*.jsonl` is not a safe type. The hook matches text, so a search assembled at runtime still gets
   through (gap 5); Codex's sandbox is the only layer that stops that. Use the agent's
   built-in search tool, which honours the deny rules, where there is one.
2. **Subprocesses that open files themselves.** A script run through `python`, `node` or
   `dotnet run` can open any file the developer can. Only Codex's sandbox stops this.
3. **Secrets loaded at `dotnet run`.** The app loads the user-secrets store at startup in
   Development, so an agent allowed to run and edit code can print them.
4. **Deliberate edits of the committed config.** A developer can delete a rule. CI fails the
   pull request; it cannot prevent the local session.
5. **Shell tricks.** The hook matches text, so a protected name assembled at runtime
   (`cat .en*`, a variable, `$(printf ...)`) is not seen. Whitespace variants are covered.
6. **Quoting a protected name anywhere in a command is refused**, including in a commit
   message or a heredoc. Write such text to a file with the agent's file tool and pass the
   path instead.

## Commands agents cannot run

No agent may use an `.env*` file for any purpose, so these are refused by design and are the
developer's to run (in a Claude Code session, `! <command>` runs it in your own shell):

- `docker compose ... --env-file .env.<name> ...`
- `dotnet user-secrets list`
- anything that copies, moves, prints or templates from a protected file

`docker compose up` without `--env-file` reads `.env` inside compose itself, so agents can
start the local stack without naming the file.

## Adding a pattern

1. Add the line to `scripts/agent-hooks/protected-patterns.txt`.
2. Add the matching `Read(...)` rule to `.claude/settings.json` and the matching `"..." =
   "deny"` line to `.codex/config.toml`.
3. Run `scripts/agent-hooks/verify-agent-config.sh`; it names anything you missed.
4. Run `scripts/agent-hooks/test-deny-secrets.sh` and add a case for the new pattern.

## Files

```
scripts/agent-hooks/protected-patterns.txt       source of truth
scripts/agent-hooks/deny-secrets.sh              shared hook; adapters: claude | copilot
scripts/agent-hooks/test-deny-secrets.sh         self-test for both adapters
scripts/agent-hooks/verify-agent-config.sh       CI self-check of the native configs (section-aware for the Codex profile)
scripts/agent-hooks/test-verify-agent-config.sh  self-test of the verifier against broken copies of the configs
.claude/settings.json                            Claude Code rules, flag and hook registration
.codex/config.toml                               Codex permission profile
.github/hooks/deny-secrets.json                  Copilot hook registration
.github/workflows/agent-config-check.yml         CI job
```
