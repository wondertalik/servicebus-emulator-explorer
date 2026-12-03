#!/bin/sh
#
# Assembles the project page into a folder, the way the Pages workflow does:
#   site/*  +  docs/images/ as images/  +  the app's favicon.svg
#   scripts/assemble-site.sh <target-folder>
#
set -eu

target=${1:?usage: scripts/assemble-site.sh <target-folder>}
root=$(cd "$(dirname "$0")/.." && pwd)

mkdir -p "$target/images"
cp "$root"/site/* "$target/"
cp "$root"/docs/images/*.png "$target/images/"
cp "$root/src/ServiceBusEmulatorExplorer/wwwroot/favicon.svg" "$target/favicon.svg"
echo "assembled $target"
