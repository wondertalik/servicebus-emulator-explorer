#!/bin/sh
# Validates that tracked appsettings*.json and local.settings.json files, anywhere in the
# repository, hold no real credential.
# Usage: check-config-secrets.sh            all tracked config files
#        check-config-secrets.sh --staged   staged config files (index content)
#        check-config-secrets.sh FILE...    explicit files
# Env:   CONFIG_GUARD_ALLOWLIST  alternative allowlist file (used by the self-test)
#        CONFIG_GUARD_ROOT       alternative repository root (used by the self-test)
# Exit 0 clean, 1 findings, 2 missing jq / allowlist or invalid JSON.
set -eu

if ! command -v jq >/dev/null 2>&1; then
  echo "config-secret-guard: jq is required (brew install jq / apt install jq)" >&2
  exit 2
fi

here=$(cd "$(dirname "$0")" && pwd)
root=${CONFIG_GUARD_ROOT:-$(cd "$here/../.." && pwd)}
allowlist=${CONFIG_GUARD_ALLOWLIST:-$here/allowed-values.txt}

if [ ! -f "$allowlist" ]; then
  echo "config-secret-guard: allowlist not found: $allowlist" >&2
  exit 2
fi

tmp=$(mktemp -d)
trap 'rm -rf "$tmp"' EXIT

# Bare allowed values: strip "  # reason" suffixes, comment lines and blank lines.
sed -e 's/[[:space:]]*#.*$//' -e '/^[[:space:]]*$/d' "$allowlist" > "$tmp/allowed"

# Returns 0 when a sensitive value is acceptable, 1 otherwise.
is_allowed() {
  value=$1
  [ -z "$value" ] && return 0
  printf '%s\n' "$value" | grep -Eq '^(<[A-Z0-9 _:-]+>|\[[a-z-]+\]|\$\{[A-Z0-9_]+\})$' && return 0
  grep -Fxq -- "$value" "$tmp/allowed" && return 0
  # Connection strings: every credential segment must itself be allowed.
  found=0
  printf '%s\n' "$value" | tr ';' '\n' | sed 's/^[[:space:]]*//' \
    | grep -Ei '^(SharedAccessKey|SharedAccessSignature|AccountKey|AccessKey|Password|Pwd|client_secret|sig)=' > "$tmp/segments" || true
  while IFS= read -r seg; do
    found=1
    grep -Fxq -- "${seg#*=}" "$tmp/allowed" || return 1
  done < "$tmp/segments"
  [ "$found" -eq 1 ]
}

# check_file LABEL PATH: prints findings for one JSON file. Returns 0 clean, 1 findings, 2 invalid JSON.
check_file() {
  label=$1
  path=$2
  if ! jq -r -f "$here/sensitive-leaves.jq" "$path" > "$tmp/leaves" 2> "$tmp/jqerr"; then
    echo "$label: invalid JSON: $(head -n 1 "$tmp/jqerr")" >&2
    return 2
  fi
  rc=0
  while IFS="$(printf '\t')" read -r keypath value; do
    if ! is_allowed "$value"; then
      echo "$label:$keypath: value is not empty, a placeholder, or allowlisted"
      rc=1
    fi
  done < "$tmp/leaves"
  return $rc
}

config_files() {
  git -C "$root" ls-files -- \
    'appsettings*.json' '**/appsettings*.json' 'local.settings.json' '**/local.settings.json'
}

staged_files() {
  git -C "$root" diff --cached --name-only --diff-filter=ACMR -- \
    'appsettings*.json' '**/appsettings*.json' 'local.settings.json' '**/local.settings.json'
}

if [ "$#" -eq 0 ]; then
  config_files | while IFS= read -r f; do
    check_file "$f" "$root/$f" || echo "$?" >> "$tmp/status"
  done
elif [ "$1" = "--staged" ]; then
  staged_files | while IFS= read -r f; do
    git -C "$root" show ":$f" > "$tmp/staged.json"
    check_file "$f" "$tmp/staged.json" || echo "$?" >> "$tmp/status"
  done
else
  for f in "$@"; do
    check_file "$f" "$f" || echo "$?" >> "$tmp/status"
  done
fi

status=0
if [ -f "$tmp/status" ]; then
  status=$(sort -n "$tmp/status" | tail -n 1)
fi
exit "$status"
