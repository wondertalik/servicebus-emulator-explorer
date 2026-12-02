#!/bin/sh
# Self-test for deny-secrets.sh: feeds hook JSON through each adapter and checks the decision.
set -eu

here=$(cd "$(dirname "$0")" && pwd)
hook="$here/deny-secrets.sh"
failures=0

# claude ADAPTER WANT_EXIT JSON
run() {
  adapter=$1; want=$2; json=$3
  set +e
  out=$(printf '%s' "$json" | "$hook" "$adapter" 2>&1)
  got=$?
  set -e
  if [ "$got" -eq "$want" ]; then
    echo "PASS [$adapter exit $want]: $json"
  else
    echo "FAIL [$adapter want $want got $got]: $json"
    echo "      output: $out"
    failures=$((failures + 1))
  fi
}

bash_json() { printf '{"tool_name":"Bash","tool_input":{"command":"%s"}}' "$1"; }
read_json() { printf '{"tool_name":"Read","tool_input":{"file_path":"%s"}}' "$1"; }

# Claude adapter: exit 2 = deny, exit 0 = allow.
run claude 2 "$(bash_json 'cat .env.dev')"
run claude 2 "$(bash_json 'cat .env')"
run claude 2 "$(bash_json "sed -n '1,5p' src/ServiceBusEmulatorExplorer/appsettings.Production.json")"
run claude 2 "$(bash_json 'grep Password src/ServiceBusEmulatorExplorer/appsettings.Production.json')"
run claude 2 "$(bash_json 'head -c 100 certs/sample.key')"
run claude 2 "$(bash_json 'cd src && cat ../.env.local')"
run claude 2 "$(bash_json 'base64 < certs/sample.pem')"
run claude 2 "$(bash_json 'cat ~/.microsoft/usersecrets/abc/secrets.json')"
run claude 2 "$(bash_json 'cat /Users/someone/.microsoft/usersecrets/abc/secrets.json')"
run claude 2 "$(bash_json 'dotnet user-secrets list --project src/ServiceBusEmulatorExplorer/ServiceBusEmulatorExplorer.csproj')"
run claude 2 "$(bash_json 'cd src/ServiceBusEmulatorExplorer && dotnet user-secrets list')"
run claude 2 "$(bash_json 'dotnet  user-secrets   list')"
run claude 2 "$(bash_json 'cd x;\tdotnet user-secrets list')"
run claude 2 "$(read_json '/Users/someone/.microsoft/usersecrets/abc/secrets.json')"
run claude 2 "$(read_json '/repo/src/ServiceBusEmulatorExplorer/appsettings.Production.json')"
run claude 2 "$(bash_json 'docker compose -f docker-compose.yaml --env-file .env.local --env-file .env.dev -p servicebus-emulator-explorer up')"
run claude 2 "$(bash_json 'docker compose --env-file=.env.dev config')"
run claude 2 "$(bash_json 'docker buildx build --secret id=sample-key,src=./certs/sample.key -f Dockerfile .')"
run claude 2 "$(bash_json 'cp .env.dev /tmp/x')"

# Recursive searches reach protected files without naming them: refused unless limited to safe file types.
run claude 2 "$(bash_json 'grep -r Password src/')"
run claude 2 "$(bash_json 'grep -rn ConnectionString src')"
run claude 2 "$(bash_json 'grep -R Password .')"
run claude 2 "$(bash_json 'egrep -ri Password .')"
run claude 2 "$(bash_json 'grep -n -r Password src')"
run claude 2 "$(bash_json 'grep --recursive Password src')"
run claude 2 "$(bash_json "grep -rn ConnectionString src --include='*.json'")"
run claude 2 "$(bash_json "grep -rn Foo src --include='*.cs' --include='*.json'")"
run claude 2 "$(bash_json 'git grep -n Password')"
run claude 2 "$(bash_json 'rg Password src')"
run claude 2 "$(bash_json "find src -name '*.json' -exec grep Password {} +")"
run claude 2 "$(bash_json "grep -r --include='*.json' Foo src/")"
run claude 2 "$(bash_json "grep -r --include='*.js' --include='*.json' Foo src/")"
run claude 2 "$(bash_json "grep -r --include='*.jsonl' Foo src/")"
run claude 0 "$(bash_json "grep -rn Foo src --include='*.cs'")"
run claude 0 "$(bash_json "grep -r --include='*.razor' Foo src/")"
run claude 0 "$(bash_json "rg -g '*.css' Foo")"
run claude 0 "$(bash_json "grep -rn --include='*.js' Foo src/")"
run claude 0 "$(bash_json "rg -g '*.cs' Foo src")"
run claude 0 "$(bash_json "git grep -n Foo -- '*.cs'")"
run claude 0 "$(bash_json 'grep -n Foo src/ServiceBusEmulatorExplorer/Program.cs')"
run claude 0 "$(bash_json 'git log --oneline | grep -i feat')"
run claude 0 "$(bash_json 'grep --max-count=3 Foo src/ServiceBusEmulatorExplorer/Program.cs')"
run claude 0 "$(bash_json 'dotnet user-secrets set Key Value --project src/ServiceBusEmulatorExplorer/ServiceBusEmulatorExplorer.csproj')"
run claude 0 "$(bash_json 'cat src/ServiceBusEmulatorExplorer/appsettings.json')"
run claude 0 "$(bash_json 'cat tests/ServiceBusEmulatorExplorer.IntegrationTests/appsettings.json')"
run claude 0 "$(bash_json 'dotnet build ServiceBusEmulatorExplorer.slnx')"
run claude 0 "$(bash_json 'docker compose -f docker-compose.yaml -p servicebus-emulator-explorer config --quiet')"
run claude 0 "$(bash_json 'cat docker-compose.yaml')"
run claude 0 "$(bash_json 'ls -la src/ServiceBusEmulatorExplorer')"
run claude 0 "$(bash_json 'jq . appsettings.json local.settings.json')"
run claude 0 "$(bash_json "rg -l appsettings docs -g '*.md'")"
run claude 0 "$(bash_json 'ls certs')"
run claude 0 "$(bash_json 'git status')"
run claude 0 "$(read_json '/repo/src/ServiceBusEmulatorExplorer/appsettings.json')"
run claude 0 '{"tool_name":"Grep","tool_input":{"pattern":"Password","path":"/repo/src"}}'

# Copilot adapter: toolArgs is a JSON *string*; deny = JSON on stdout (exit 0), allow = empty output.
copilot_bash() { printf '{"toolName":"bash","toolArgs":"{\\"command\\":\\"%s\\"}"}' "$1"; }
copilot_read() { printf '{"toolName":"read_file","toolArgs":"{\\"path\\":\\"%s\\"}"}' "$1"; }
expect_copilot() {
  want=$1; json=$2
  out=$(printf '%s' "$json" | "$hook" copilot 2>&1) || { echo "FAIL [copilot exit]: $json"; failures=$((failures + 1)); return; }
  case "$want:$out" in
    deny:*'"permissionDecision":"deny"'*) echo "PASS [copilot deny]: $json";;
    allow:) echo "PASS [copilot allow]: $json";;
    *) echo "FAIL [copilot want $want]: $json"; echo "      output: $out"; failures=$((failures + 1));;
  esac
}
expect_copilot deny  "$(copilot_bash 'cat .env.dev')"
expect_copilot deny  "$(copilot_bash 'dotnet user-secrets list')"
expect_copilot deny  "$(copilot_read '/repo/src/ServiceBusEmulatorExplorer/appsettings.Production.json')"
expect_copilot allow "$(copilot_bash 'dotnet build ServiceBusEmulatorExplorer.slnx')"
expect_copilot deny  "$(copilot_bash 'grep -r Password src/')"
expect_copilot allow "$(copilot_bash "grep -rn Foo src --include='*.cs'")"
expect_copilot deny  "$(copilot_bash 'docker compose --env-file .env.dev config')"
expect_copilot allow "$(copilot_read '/repo/src/ServiceBusEmulatorExplorer/appsettings.json')"

# Unknown adapter is an error.
run bogus 1 "$(bash_json 'ls')"

if [ "$failures" -eq 0 ]; then
  echo "All agent-hook self-tests passed"
else
  echo "$failures agent-hook self-test(s) failed"
  exit 1
fi
