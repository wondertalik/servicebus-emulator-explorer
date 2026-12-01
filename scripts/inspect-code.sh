#!/bin/bash

#
# Code inspection for .cs and .razor files.
# Runs ReSharper's inspectcode (local tool) over the solution, prints every finding of severity
# WARNING or higher and exits 1 when there is any. Catches what the compiler accepts but the IDE flags,
# such as Razor markup the IDE cannot parse.
#

set -euo pipefail

RED='\033[0;31m'
GREEN='\033[0;32m'
CYAN='\033[0;36m'
NC='\033[0m'

# ReSharper CLI is pinned as a local tool in .config/dotnet-tools.json
JB=(dotnet jb)
REPO_ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
SOLUTION="ServiceBusEmulatorExplorer.slnx"
SEVERITY="WARNING"
INCLUDE="**/*.cs;**/*.razor"
BUILD_FLAG="--no-build"
REPORT=""

show_usage() {
    echo "Usage: $0 [OPTIONS]"
    echo ""
    echo "Inspect .cs and .razor files with ReSharper Command Line Tools (local dotnet tool)."
    echo "Prints findings of severity WARNING and above; exits 0 when there are none, 1 when there are"
    echo "findings, 2 when the inspection could not run. Works from any directory."
    echo ""
    echo "The solution must be restored (dotnet restore). By default nothing is built: the inspection"
    echo "reads sources and restored references, so it can run right after restore or after the build."
    echo ""
    echo "Options:"
    echo "  -i, --include PATTERNS   Semicolon-separated wildcards to inspect (default: '$INCLUDE')"
    echo "  -e, --severity LEVEL     Lowest severity to report: HINT, SUGGESTION, WARNING, ERROR (default: $SEVERITY)"
    echo "  -o, --output FILE        Keep the text report in FILE (default: a temporary file)"
    echo "      --build              Let inspectcode build the solution first"
    echo "  -h, --help               Show this help message"
    echo ""
    echo "Examples:"
    echo "  $0                                   # inspect every .cs and .razor file"
    echo "  $0 -i '**/*.razor'                   # only Razor files"
    echo "  $0 -i 'src/**/Pages/*.razor' -o inspection.txt"
}

while [[ $# -gt 0 ]]; do
    case $1 in
        -i|--include) INCLUDE="$2"; shift 2 ;;
        -e|--severity) SEVERITY="$2"; shift 2 ;;
        -o|--output) REPORT="$2"; shift 2 ;;
        --build) BUILD_FLAG="--build"; shift ;;
        -h|--help) show_usage; exit 0 ;;
        *) echo "Unknown option: $1"; show_usage; exit 2 ;;
    esac
done

cd "$REPO_ROOT"

if ! "${JB[@]}" inspectcode --help &> /dev/null; then
    printf "${RED}ERROR: ReSharper Command Line Tools (jb) are not installed.${NC}\n"
    echo "TIP: Restore the local tools with: dotnet tool restore"
    exit 2
fi

if [[ -z "$REPORT" ]]; then
    REPORT="$(mktemp "${TMPDIR:-/tmp}/inspect-code.XXXXXX")"
    trap 'rm -f "$REPORT"' EXIT
fi

printf "${CYAN}Inspecting %s (%s, severity %s and above)${NC}\n" "$SOLUTION" "$INCLUDE" "$SEVERITY"
start=$(date +%s)
if ! "${JB[@]}" inspectcode "$SOLUTION" "$BUILD_FLAG" \
    --include="$INCLUDE" \
    --exclude="**/bin/**;**/obj/**" \
    --severity="$SEVERITY" \
    --format=Text \
    --output="$REPORT" \
    --verbosity=ERROR; then
    printf "${RED}ERROR: inspectcode failed${NC}\n"
    exit 2
fi
elapsed=$(( $(date +%s) - start ))

# A finding is a line "path.cs:line message" or "path.razor:line message"; messages may continue on more lines.
findings=$(grep -cE '^[[:space:]]+[^[:space:]]+\.(cs|razor):[0-9]+ ' "$REPORT" || true)

if [[ "$findings" -eq 0 ]]; then
    printf "${GREEN}No findings (%ss)${NC}\n" "$elapsed"
    exit 0
fi

cat "$REPORT"
echo ""
printf "${RED}%s finding(s) (%ss). Fix them at the cause; suppress only a proven false positive, with the reason.${NC}\n" \
    "$findings" "$elapsed"
exit 1
