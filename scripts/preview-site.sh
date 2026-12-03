#!/bin/sh
#
# Assembles the project page into a scratch folder and serves it on http://localhost:${SITE_PORT:-8400}.
#   scripts/preview-site.sh
#
set -eu

root=$(cd "$(dirname "$0")/.." && pwd)
target=$(mktemp -d)
trap 'rm -rf "$target"' EXIT

"$root/scripts/assemble-site.sh" "$target"
port=${SITE_PORT:-8400}
echo "serving http://localhost:$port (Ctrl+C to stop)"
cd "$target" && python3 -m http.server "$port" --bind 127.0.0.1
