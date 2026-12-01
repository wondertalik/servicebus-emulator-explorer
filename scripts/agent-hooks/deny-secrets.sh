#!/bin/sh
# Agent hook that refuses any use of credential-bearing files.
# Usage: deny-secrets.sh claude|copilot   (hook JSON on stdin)
# Patterns come from protected-patterns.txt next to this script.
# A backstop for shell commands: each agent's native deny rules are the primary layer.
set -eu

here=$(cd "$(dirname "$0")" && pwd)
patterns="$here/protected-patterns.txt"
adapter=${1:-}

case "$adapter" in
  claude|copilot) ;;
  *) echo "deny-secrets: usage: $0 claude|copilot" >&2; exit 1 ;;
esac

input=$(cat)

# json_field JQ_EXPR: best-effort extraction of a string field.
json_field() {
  if command -v jq >/dev/null 2>&1; then
    printf '%s' "$input" | jq -r "$1 // empty" 2>/dev/null || true
  else
    # No jq: return the whole payload so the matchers still see every path in it.
    printf '%s' "$input"
  fi
}

# Build one ERE from the glob patterns and one from the cmd: lines.
# "*" never spans "/" or whitespace, so two file names on one line stay two tokens.
path_re=$(
  grep -v -e '^#' -e '^cmd:' -e '^[[:space:]]*$' "$patterns" \
  | sed -e 's/\./\\./g' \
        -e 's|^~/|(~\|\\$HOME\|/Users/[^/]+\|/home/[^/]+)/|' \
        -e 's|\*\*/|@@ANYDIR@@|g' -e 's|/\*\*|/@@ANY@@|g' \
        -e 's|\*|[^/[:space:]]*|g' \
        -e 's|@@ANYDIR@@|([^[:space:]]*/)?|g' -e 's|@@ANY@@|[^[:space:]]*|g' \
  | paste -sd '|' -
)
# Words in a cmd: line may be separated by any amount of whitespace in the real command.
cmd_re=$(grep '^cmd:' "$patterns" | sed -e 's/^cmd://' -e 's/ /[[:space:]]+/g' | paste -sd '|' - || true)

# A recursive search reads every file under a directory, so it reaches protected files without naming them.
# It is refused unless limited to file types that are never protected (*.json is never one of them).
recursive_re='(^|[;&|[:space:]])(rg|ag|ack|git[[:space:]]+grep|e?f?grep[[:space:]]([^;&|]*[[:space:]])?-([A-Za-z]*[rR][A-Za-z]*|-recursive|-dereference-recursive)|find[[:space:]][^;&|]*-(exec|execdir|ok|okdir))([[:space:]]|$)'
safe_type_re='[*][.](cs|csproj|props|slnx|razor|css|js|md|sh|yml|yaml|ts|tsx|http|txt)([^A-Za-z0-9]|$)'
json_type_re='[*][.]json'

case "$adapter" in
  claude)
    command=$(json_field '.tool_input.command')
    file=$(json_field '.tool_input.file_path // .tool_input.path')
    ;;
  copilot)
    # toolArgs is a JSON string; decode it before reading fields.
    command=$(json_field '.toolArgs | fromjson? | .command')
    file=$(json_field '.toolArgs | fromjson? | (.file_path // .path)')
    ;;
esac

reason=""
if [ -n "$command" ]; then
  if [ -n "$cmd_re" ] && printf '%s\n' "$command" | grep -Eq "(^|[;&|[:space:]])($cmd_re)([^A-Za-z0-9_-]|$)"; then
    reason="command prints secrets"
  elif printf '%s\n' "$command" | grep -Eq "(^|[^A-Za-z0-9_-])($path_re)([^A-Za-z0-9_.-]|$)"; then
    # Any command that names a protected file is refused, whatever it does with it:
    # cat, sed, docker compose --env-file, cp, a redirect, or a heredoc that quotes it.
    reason="command references a protected file"
  elif printf '%s\n' "$command" | grep -Eq "$recursive_re" \
    && ! { printf '%s\n' "$command" | grep -Eq "$safe_type_re" \
           && ! printf '%s\n' "$command" | grep -Eq "$json_type_re"; }; then
    # Limit it to safe file types, for example --include='*.cs', or search named files instead.
    reason="recursive search could reach protected files"
  fi
elif [ -n "$file" ]; then
  if printf '%s\n' "$file" | grep -Eq "(^|/)($path_re)$"; then
    reason="protected file"
  fi
fi

[ -z "$reason" ] && exit 0

case "$adapter" in
  claude)
    echo "deny-secrets: $reason (see docs/agent-secret-access.md)" >&2
    exit 2
    ;;
  copilot)
    printf '{"permissionDecision":"deny","permissionDecisionReason":"deny-secrets: %s (see docs/agent-secret-access.md)"}\n' "$reason"
    exit 0
    ;;
esac
