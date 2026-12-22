#!/bin/bash
# Run with this project's editor open. A working play session can still have an incomplete Workshop manifest.
set -euo pipefail
cd "$(dirname "$0")/.."
export LC_ALL=C
engine=${FACEPUNCH_ENGINE:-}
if [[ ! -f "$engine/bin/managed/sbox-cli.dll" && ! -x "$engine/bin/managed/sbox-cli" ]]; then
	engine="$HOME/.local/share/Steam/steamapps/common/sbox"
fi
cli=("$engine/bin/managed/sbox-cli")
if [[ ! -x ${cli[0]} ]]; then
	cli=("$(command -v dotnet || echo "$HOME/.dotnet/dotnet")" "${cli[0]}.dll")
fi
preview=$("${cli[@]}" --call publishing_preview)
report=$(jq -er '.ReportPath' <<<"$preview")
jq -e 'if (.Errors | length) > 0 then error(.Errors | join("\n")) else .IncludedCount > 0 end' "$report" >/dev/null

# Match the actual upload, not FileSystem.Mounted: loose editor assets can mask a missing file.
# Scenes ship compiled; their editor metadata and intermediate scene_d files do not.
jq -e --arg project "$(realpath superuser.sbproj)" '
  .Project == $project and .WarningCount == 0 and .EstimateIssueCount == 0 and
  all(.Included[]; .Bytes > 0) and
  ([.Included[].Path | ascii_downcase] | length == (unique | length))
' "$report" >/dev/null || { echo "Check the open project, package warnings and duplicate or empty assets in $report." >&2; exit 1; }

expected=$(find Assets -type f ! -name '*.meta' ! -name '*.scene_d' ! -name '*.scene_c' -printf '%P\t%s\n' |
  awk -F '\t' 'BEGIN {OFS="\t"} {path=tolower($1); if(path ~ /\.scene$/) print path "_c","compiled"; else print path,$2}' | sort)
included=$(jq -r '.Included[] | (.Path | ascii_downcase) as $p |
  [$p, (if ($p | endswith(".scene_c")) then "compiled" else .Bytes end)] | @tsv' "$report" | sort)
if ! diff -u --label 'project assets' --label 'publish preview' <(printf '%s\n' "$expected") <(printf '%s\n' "$included"); then
	echo 'Do not publish. Check the resource rules and refresh the editor asset list, then run this check again.' >&2
	exit 1
fi
# A script moved to another folder exists twice wherever an older Workshop version is still installed, and s&box refuses
# a class it finds at two paths.
released="$engine/../../workshop/content/590830/$(jq -r '.Metadata.WorkshopId' superuser.sbproj)"
if [[ -d $released/code ]]; then
	moved=$(join -t $'\t' <(cd "$released" && find code -name '*.csx' -printf '%f\t%p\n' | sort) \
		<(cd Assets && find Code -name '*.csx' -printf '%f\t%p\n' | tr '[:upper:]' '[:lower:]' | sort) | awk -F '\t' '$2 != $3 {print $2 " -> " $3}')
	if [[ -n $moved ]]; then
		printf 'Do not publish. These scripts moved since the installed Workshop version:\n%s\n' "$moved" >&2
		exit 1
	fi
fi
echo "Publish preview matches all $(wc -l <<<"$expected") files ($(jq -r '.IncludedBytes' "$report") bytes)."
