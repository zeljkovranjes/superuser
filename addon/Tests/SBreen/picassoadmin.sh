#!/usr/bin/env bash
# Exercise the actual module files with Superuser's Breen resolver, without loading other suites.
set -euo pipefail
addon=$(cd "$(dirname "$0")/../.." && pwd)
root=$(mktemp -d)
trap 'rm -rf "$root"' EXIT
mkdir -p "$root/Assets/Code" "$root/Tests"
ln -s "$addon/superuser.sbproj" "$root/"
ln -s "$addon/Assets/Code/Core" "$root/Assets/Code/"
ln -s "$addon/Tests/SBreen/SBPicassoScenario.csx" "$root/Tests/"
# The sandboxed test cannot read files. Inject module source as escaped string data.
{
    echo 'public static class SBPicassoAdminTests {'
    echo 'public static List<string> Run() {'
    echo 'var files = new Dictionary<string,string>();'
    for path in "$addon"/../modules/picassoadmin/*.sbreen; do
        printf 'files["%s"] = %s;\n' "${path##*/}" "$(jq -Rs . < "$path")"
    done
    echo 'return new SBPicassoScenario().Check(files); } }'
} > "$root/Tests/SBPicassoAdminTests.csx"
cd "$root"
runner="$addon/Tools/SuperuserTests/bin/Debug/net11.0/SuperuserTests.dll"
dotnet=${DOTNET:-dotnet}
if [[ ! -f "$runner" ]]; then "$dotnet" build "$addon/Tools/SuperuserTests" --nologo; fi
"$dotnet" "$runner"
