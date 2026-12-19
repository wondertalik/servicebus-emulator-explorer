#!/usr/bin/env bash
#
# Deletes old preview images from GHCR, as the weekly `preview-prune` job does.
#   scripts/prune-preview-images.sh [--keep N] [--dry-run]
# Keeps the newest N images tagged `preview-<sha>` (default 10) and deletes the older ones, each with its
# platform and attestation manifests. A version that carries any other tag (`preview`, `latest`, a release)
# is never deleted, and neither is a manifest that a kept image still uses.
#
# Reads IMAGE (ghcr.io/<owner>/<name>, owner being a user account). Needs `gh` with a token in GH_TOKEN
# (packages: write; read is enough for --dry-run), `jq`, and `docker buildx`, logged in to ghcr.io if the
# package is private.
#
set -euo pipefail

keep=10
dry_run=false
while [ $# -gt 0 ]; do
    case "$1" in
        --keep)
            keep=${2:-}
            shift 2
            ;;
        --dry-run)
            dry_run=true
            shift
            ;;
        *)
            echo "usage: $0 [--keep N] [--dry-run]" >&2
            exit 2
            ;;
    esac
done

case "$keep" in
    '' | *[!0-9]*)
        echo "--keep needs a number, got '$keep'" >&2
        exit 2
        ;;
esac

image=${IMAGE:?IMAGE is not set (ghcr.io/<owner>/<name>)}
path=${image#ghcr.io/}
owner=${path%%/*}
name=${path#*/}
api="/users/$owner/packages/container/${name//\//%2F}/versions"
pinned='^preview-[0-9a-f]{7,40}$'

# The digests an image index points to (platforms, attestations); nothing for a single manifest.
children() { # digest
    docker buildx imagetools inspect --raw "$image@$1" | jq --raw-output '.manifests[]?.digest'
}

versions=$(gh api --paginate "$api?per_page=100" \
    --jq '.[] | {id, digest: .name, created: .created_at, tags: (.metadata.container.tags // [])}' | jq --slurp .)
echo "$(jq length <<< "$versions") versions of $image, $(jq '[.[] | select(.tags | length > 0)] | length' <<< "$versions") tagged"

# Newest first; past the first N, only those whose every tag is a pinned preview tag.
doomed=$(jq --arg pinned "$pinned" --argjson keep "$keep" '
    [.[] | select(any(.tags[]; test($pinned)))]
    | sort_by(.created) | reverse | .[$keep:]
    | map(select(all(.tags[]; test($pinned))))' <<< "$versions")

count=$(jq length <<< "$doomed")
if [ "$count" -eq 0 ]; then
    echo "Nothing to delete: no more than $keep pinned preview images"
    exit 0
fi

# Manifests of every tagged image that stays; a failure here stops the run before anything is deleted.
protected=$(mktemp)
trap 'rm -f "$protected"' EXIT
while IFS= read -r digest; do
    children "$digest" >> "$protected"
done < <(jq --raw-output --argjson doomed "$doomed" '
    ($doomed | map(.id)) as $ids
    | .[] | select((.tags | length > 0) and (.id | IN($ids[]) | not)) | .digest' <<< "$versions")

delete() { # id description
    if [ "$dry_run" = true ]; then
        echo "would delete $2"
    else
        echo "delete $2"
        gh api --method DELETE "$api/$1" > /dev/null
    fi
}

while IFS=$'\t' read -r id digest tags; do
    # Read the index before deleting it; a single manifest has no children.
    parts=$(children "$digest")
    delete "$id" "$tags ($digest)"
    for part in $parts; do
        if grep --quiet --line-regexp --fixed-strings "$part" "$protected"; then
            echo "  keep   $part (used by an image that stays)"
            continue
        fi
        part_id=$(jq --raw-output --arg digest "$part" '.[] | select(.digest == $digest) | .id' <<< "$versions")
        if [ -n "$part_id" ]; then
            delete "$part_id" "  $part"
        fi
    done
done < <(jq --raw-output '.[] | [.id, .digest, (.tags | join(","))] | @tsv' <<< "$doomed")

echo "$count preview images past the newest $keep: $([ "$dry_run" = true ] && echo "dry run, nothing deleted" || echo deleted)"
