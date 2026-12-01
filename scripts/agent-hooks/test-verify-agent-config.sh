#!/bin/sh
# Exercise the verifier against isolated copies of the agent configuration.
set -eu

here=$(cd "$(dirname "$0")" && pwd)
root=$(cd "$here/../.." && pwd)
repo=$(mktemp -d)
trap 'rm -rf "$repo"' EXIT
mkdir -p "$repo/scripts/agent-hooks" "$repo/.claude" "$repo/.codex" "$repo/.github/hooks"
cp "$here/verify-agent-config.sh" "$here/protected-patterns.txt" "$repo/scripts/agent-hooks/"
cp "$root/.claude/settings.json" "$repo/.claude/"
cp "$root/.github/hooks/deny-secrets.json" "$repo/.github/hooks/"
original="$root/.codex/config.toml"
config="$repo/.codex/config.toml"
failures=0

expect() {
  want=$1
  label=$2
  got=0
  sh "$repo/scripts/agent-hooks/verify-agent-config.sh" > "$repo/output" 2>&1 || got=$?
  if [ "$got" -eq "$want" ]; then
    echo "PASS [agent config exit $want]: $label"
  else
    echo "FAIL [agent config want $want got $got]: $label"
    cat "$repo/output"
    failures=$((failures + 1))
  fi
}

cp "$original" "$config"
expect 0 'current configuration'

sed 's/permissions.agent-secrets.filesystem/permissions.unused.filesystem/g' "$original" > "$config"
expect 1 'deny rules in an inactive profile'

sed 's/^default_permissions = "agent-secrets"$/default_permissions = "unused"/' "$original" > "$config"
expect 1 'inactive protected profile'

# A matching selector in another table must not count as the root selector.
sed '/^default_permissions = /d' "$original" > "$config"
printf '\n[unused]\ndefault_permissions = "agent-secrets"\n' >> "$config"
expect 1 'profile selector outside the document root'

sed '/^\[permissions.agent-secrets.filesystem.":workspace_roots"\]$/d' "$original" > "$config"
expect 1 'workspace globs in the parent filesystem table'

sed 's/^\[permissions.agent-secrets.filesystem\]$/[permissions.agent-secrets.filesystem.":workspace_roots"]/' "$original" > "$config"
expect 1 'home path in the workspace table'

if [ "$failures" -ne 0 ]; then
  echo "$failures agent-config self-test(s) failed"
  exit 1
fi
echo 'All agent-config self-tests passed'
