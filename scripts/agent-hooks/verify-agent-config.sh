#!/bin/sh
# Asserts that the agent configs still enforce every protected pattern and the extra rules
# the spec requires. Exit 0 when complete, 1 naming every missing rule. Needs jq.
set -eu

here=$(cd "$(dirname "$0")" && pwd)
root=$(cd "$here/../.." && pwd)
patterns="$here/protected-patterns.txt"
claude="$root/.claude/settings.json"
codex="$root/.codex/config.toml"
copilot="$root/.github/hooks/deny-secrets.json"
out=$(mktemp)
trap 'rm -f "$out"' EXIT

if ! command -v jq >/dev/null 2>&1; then
  echo "verify-agent-config: jq is required" >&2
  exit 2
fi

# claude_deny RULE: the rule must sit in permissions.deny (allow or ask do not count).
claude_deny() {
  jq -e --arg r "$1" '.permissions.deny | index($r) != null' "$claude" >/dev/null 2>&1 \
    || echo "missing in .claude/settings.json permissions.deny: $1"
}

# Match a setting only in its TOML table (the empty table is the document root).
# Require the canonical config syntax; unfamiliar syntax fails closed.
codex_setting() {
  awk -v table="$1" -v setting="$2" '
    { sub(/^[[:space:]]+/, ""); sub(/[[:space:]]+$/, "") }
    /^\[/ { section = $0; next }
    section == table && $0 == setting { found = 1 }
    END { exit !found }
  ' "$codex"
}

# Absolute/home paths belong to filesystem; relative globs belong to :workspace_roots.
codex_deny() {
  case "$1" in
    '~/'*) table='[permissions.agent-secrets.filesystem]' ;;
    *) table='[permissions.agent-secrets.filesystem.":workspace_roots"]' ;;
  esac
  codex_setting "$table" "\"$1\" = \"deny\"" \
    || echo "missing in .codex/config.toml $table: \"$1\" = \"deny\""
}

# Claude Code: Read(//**/<pattern>) so the rule holds wherever the session was started;
# Bash(<cmd>*) for commands. Codex: exact-path deny for ~/ patterns, workspace-root glob deny
# otherwise; commands have no Codex rule because the sandbox makes the file itself unreadable.
grep -v -e '^#' -e '^[[:space:]]*$' "$patterns" | while IFS= read -r line; do
  case "$line" in
    cmd:*)
      claude_deny "Bash(${line#cmd:}*)"
      ;;
    "~/"*)
      claude_deny "Read($line)"
      codex_deny "${line%/\*\*}"
      ;;
    "**/"*)
      claude_deny "Read(//$line)"
      codex_deny "$line"
      ;;
    */*)
      claude_deny "Read(//**/$line)"
      codex_deny "$line"
      ;;
    *)
      claude_deny "Read(//**/$line)"
      codex_deny "**/$line"
      ;;
  esac
done > "$out"

{
  jq -e '.permissions.blockReadsOutsideWorkingDirectories == false' "$claude" >/dev/null 2>&1 \
    || echo "missing in .claude/settings.json: permissions.blockReadsOutsideWorkingDirectories = false"
  jq -e '.permissions.ask | index("Bash(dotnet user-secrets *)") != null' "$claude" >/dev/null 2>&1 \
    || echo "missing in .claude/settings.json permissions.ask: Bash(dotnet user-secrets *)"
  jq -e '[.hooks.PreToolUse[]? | select(.matcher == "Bash") | .hooks[]?.command | select(test("deny-secrets\\.sh claude"))] | length > 0' "$claude" >/dev/null 2>&1 \
    || echo "missing in .claude/settings.json: PreToolUse Bash hook running deny-secrets.sh claude"
  codex_setting '' 'default_permissions = "agent-secrets"' \
    || echo "missing in .codex/config.toml: default_permissions = \"agent-secrets\""
  jq -e '[.hooks.preToolUse[]? | .bash // .command | select(test("deny-secrets\\.sh copilot"))] | length > 0' "$copilot" >/dev/null 2>&1 \
    || echo "missing in .github/hooks/deny-secrets.json: preToolUse hook running deny-secrets.sh copilot"
} >> "$out"

if [ -s "$out" ]; then
  cat "$out"
  echo "agent config is missing protected patterns or rules; see docs/agent-secret-access.md"
  exit 1
fi
echo "agent config carries every protected pattern and rule"
