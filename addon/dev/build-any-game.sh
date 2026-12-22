#!/usr/bin/env bash
# Usage: bash dev/build-any-game.sh [output-directory]  (outside the checkout)
set -euo pipefail
export LC_ALL=C
out=$(realpath -m -- "${1:-$(dirname "$0")/../../../superuser-any-game}")
cd "$(dirname "$0")/.."
repo=$(realpath ..)
project=superuser_any_game.sbproj
if [[ $out == "$repo" || $out == "$repo/"* || -L $out/Assets ]]; then
    echo 'Choose a generated project directory outside the checkout.' >&2
    exit 2
fi
mkdir -p -- "$out"
if [[ ! -f $out/.superuser-any-game && -n $(find "$out" -mindepth 1 -print -quit) ]]; then
    echo "Refusing to replace a non-generated project in $out" >&2
    exit 2
fi
stage=$(mktemp -d "$out/.build.XXXXXXXX")
trap 'rm -rf -- "$stage"' EXIT
bash dev/check-sandbox-types.sh --manifest "$stage/files"
# Only the temporary tree may share inodes with the sources; the editor gets independent files.
rsync -pt --link-dest="$PWD/Assets" --from0 --files-from="$stage/files" Assets/ "$stage/Assets/"
jq '.Ident = "superuser_any_game" | .Title = "Superuser (Other Games)" |
    .Metadata.Summary = "Server administration for games not based on Sandbox, with ranks, moderation, reports, logs and sBreen modules." |
    del(.Metadata.ParentPackage, .Metadata.WorkshopId)' superuser.sbproj >"$stage/$project"
# Replace stale assets, never a different project or anything in the source tree.
touch "$out/.superuser-any-game"
rsync -a --checksum --delete "$stage/Assets/" "$out/Assets/"
cp --remove-destination -- "$stage/$project" superuser-workshop.png "$out/"
echo "$out/$project"
