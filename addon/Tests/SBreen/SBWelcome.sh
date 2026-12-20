#!/usr/bin/env bash
# Inject the actual module files as data: the Breen test sandbox cannot open them.
set -euo pipefail
addon=$(cd "$(dirname "$0")/../.." && pwd)
root=$(mktemp -d)
trap 'rm -rf "$root"' EXIT
mkdir -p "$root/Assets/Code" "$root/Tests"
ln -s "$addon/superuser.sbproj" "$root/"
ln -s "$addon/Assets/Code/Core" "$root/Assets/Code/"
ln -s "$addon/Tests/SBreen/SBWelcomeScenario.csx" "$root/Tests/"
{
    echo 'public static class SBWelcomeTests {'
    echo 'public static List<string> Run() {'
    echo 'var files = new Dictionary<string,string>();'
    for path in "$addon"/../modules/welcome/*.sbreen; do
        printf 'files["%s"] = %s;\n' "${path##*/}" "$(jq -Rs . < "$path")"
    done
    echo 'return new SBWelcomeScenario().Check(files); } }'
} > "$root/Tests/SBWelcomeTests.csx"
cd "$root"
runner="$addon/Tools/SuperuserTests/bin/Debug/net11.0/SuperuserTests.dll"
dotnet=${DOTNET:-dotnet}
if [[ ! -f "$runner" ]]; then "$dotnet" build "$addon/Tools/SuperuserTests" --nologo; fi
"$dotnet" "$runner"
