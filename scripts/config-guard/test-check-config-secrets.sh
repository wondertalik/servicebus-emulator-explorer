#!/bin/sh
# Self-test for check-config-secrets.sh using the fixtures directory.
set -eu

here=$(cd "$(dirname "$0")" && pwd)
check="$here/check-config-secrets.sh"
fixtures="$here/fixtures"
export CONFIG_GUARD_ALLOWLIST="$fixtures/allowed-values.txt"

failures=0

expect() {
  want=$1; shift
  set +e
  "$@" >/dev/null 2>&1
  got=$?
  set -e
  if [ "$got" -eq "$want" ]; then
    echo "PASS (exit $want): $*"
  else
    echo "FAIL (want $want, got $got): $*"
    failures=$((failures + 1))
  fi
}

for f in "$fixtures"/good/*.json; do expect 0 "$check" "$f"; done
for f in "$fixtures"/bad/*.json;  do expect 1 "$check" "$f"; done
for f in "$fixtures"/error/*.json; do expect 2 "$check" "$f"; done

# Missing allowlist is an error.
expect 2 env CONFIG_GUARD_ALLOWLIST="$fixtures/does-not-exist.txt" "$check" "$fixtures/good/empty-and-placeholders.json"

# jq absent from PATH is an error, not a pass. The validator checks for jq before it calls
# any external command, so an empty PATH reaches that check.
expect 2 env PATH=/nonexistent /bin/sh "$check" "$fixtures/good/empty-and-placeholders.json"

# A finding names the file and key path.
out=$("$check" "$fixtures/bad/unknown-client-secret.json" 2>&1 || true)
case "$out" in
  *"unknown-client-secret.json:Auth:ClientSecret:"*) echo "PASS (finding format)";;
  *) echo "FAIL (finding format): $out"; failures=$((failures + 1));;
esac

# Default and --staged modes against a throwaway repository: one good tracked file, one bad
# staged file, so default mode must report the bad file and --staged must too.
repo=$(mktemp -d)
trap 'rm -rf "$repo"' EXIT
git -C "$repo" init -q
git -C "$repo" config user.email test@example.com
git -C "$repo" config user.name test
# Keep the throwaway repository hermetic: a global signing setup must not prompt or block here.
git -C "$repo" config commit.gpgsign false
mkdir -p "$repo/src/Good" "$repo/tests/Bad"
cp "$fixtures/good/emulator-connection-strings.json" "$repo/src/Good/appsettings.json"
git -C "$repo" add src/Good/appsettings.json
git -C "$repo" commit -q -m "good config"
expect 0 env CONFIG_GUARD_ROOT="$repo" "$check"
expect 0 env CONFIG_GUARD_ROOT="$repo" "$check" --staged
# A config file at the repository root is checked too.
cp "$fixtures/bad/sql-password-unknown.json" "$repo/appsettings.json"
git -C "$repo" add appsettings.json
expect 1 env CONFIG_GUARD_ROOT="$repo" "$check" --staged
git -C "$repo" rm -q --cached appsettings.json
rm "$repo/appsettings.json"
cp "$fixtures/bad/unknown-client-secret.json" "$repo/tests/Bad/local.settings.json"
git -C "$repo" add tests/Bad/local.settings.json
expect 1 env CONFIG_GUARD_ROOT="$repo" "$check" --staged
expect 1 env CONFIG_GUARD_ROOT="$repo" "$check"

if [ "$failures" -eq 0 ]; then
  echo "All config-guard self-tests passed"
else
  echo "$failures config-guard self-test(s) failed"
  exit 1
fi
