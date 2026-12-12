#!/bin/sh
#
# Checks the explorer's MCP endpoint over HTTP with curl, as the CI container job does.
#   scripts/check-mcp-endpoint.sh off   the endpoint is off: /mcp answers 404
#   scripts/check-mcp-endpoint.sh on    the endpoint is on with a token: tools, a call, 401, 403, 405
# Reads EXPLORER_HTTP_PORT (default 8390) and, for "on", EXPLORER_MCP_TOKEN. The token is never printed.
#
set -eu

mode=${1:-}
base="http://localhost:${EXPLORER_HTTP_PORT:-8390}/mcp"
failures=0
# The last response body; post runs in a subshell, so it writes here instead of setting a variable.
response=$(mktemp)
trap 'rm -f "$response"' EXIT

check() { # description expected actual
    if [ "$3" = "$2" ]; then
        echo "ok    $1 ($3)"
    else
        echo "FAIL  $1: expected $2, got $3"
        failures=$((failures + 1))
    fi
}

post() { # body [extra curl arguments...]; prints the HTTP status, keeps the body in $response
    body=$1
    shift
    curl --silent --show-error --output "$response" --write-out '%{http_code}' --request POST "$base" \
        --header "Content-Type: application/json" \
        --header "Accept: application/json, text/event-stream" \
        --data "$body" "$@"
}

initialize='{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2025-06-18","capabilities":{},"clientInfo":{"name":"ci","version":"1"}}}'
list='{"jsonrpc":"2.0","id":2,"method":"tools/list"}'
call='{"jsonrpc":"2.0","id":3,"method":"tools/call","params":{"name":"list_entities","arguments":{"includeCounts":false}}}'

case "$mode" in
    off)
        check "endpoint off: POST /mcp" 404 "$(post "$initialize")"
        check "endpoint off: GET /mcp" 404 "$(curl --silent --output /dev/null --write-out '%{http_code}' "$base")"
        ;;
    on)
        : "${EXPLORER_MCP_TOKEN:?EXPLORER_MCP_TOKEN must be set}"
        auth="Authorization: Bearer ${EXPLORER_MCP_TOKEN}"

        check "initialize with the token" 200 "$(post "$initialize" --header "$auth")"
        check "server identifies itself" yes \
            "$(grep -q '"name":"servicebus-emulator-explorer"' "$response" && echo yes || echo no)"

        check "tools/list with the token" 200 "$(post "$list" --header "$auth")"
        tools=0
        for tool in list_entities peek_messages send_message resend_dead_letter dead_letter_message purge; do
            grep -q "\"name\":\"$tool\"" "$response" && tools=$((tools + 1))
        done
        check "tools/list lists the six tools" 6 "$tools"

        # Without counts every entity's counts field is null; the output schema requires it to be present.
        check "list_entities call with the token" 200 "$(post "$call" --header "$auth")"
        check "result writes null fields" yes "$(grep -q '"counts":null' "$response" && echo yes || echo no)"

        check "without the token" 401 "$(post "$list")"
        check "with a wrong token" 401 "$(post "$list" --header "Authorization: Bearer wrong-token")"
        check "foreign Host" 403 "$(post "$list" --header "$auth" --header "Host: evil.example")"
        check "foreign Origin" 403 "$(post "$list" --header "$auth" --header "Origin: http://evil.example")"
        check "GET /mcp" 405 "$(curl --silent --output /dev/null --write-out '%{http_code}' --header "$auth" "$base")"
        ;;
    *)
        echo "Usage: $0 off|on" >&2
        exit 2
        ;;
esac

if [ "$failures" -gt 0 ]; then
    echo "$failures check(s) failed"
    exit 1
fi
echo "all MCP endpoint checks passed"
