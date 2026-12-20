#!/usr/bin/env bash
set -euo pipefail
addon=$(cd "$(dirname "$0")/../.." && pwd)
root=$(mktemp -d)
trap 'rm -rf "$root"' EXIT
mkdir -p "$root/Assets/Code" "$root/Tests"
ln -s "$addon/superuser.sbproj" "$root/"
ln -s "$addon/Assets/Code/Core" "$root/Assets/Code/"
ln -s "$addon/Tests/SBreen/SBWeaponProfileScenario.csx" "$root/Tests/"
# The sandbox cannot open project files. Inject only this script and its setting.
{
    echo 'public static class SBWeaponProfileTests {'
    echo 'public static List<string> Run() {'
    printf 'return new SBWeaponProfileScenario().Check(%s); } }\n' "$(jq -Rs . < "$addon/../modules/basicanticheat/weaponprofile.sbreen")"
} > "$root/Tests/SBWeaponProfileTests.csx"
cd "$root"
runner="$addon/Tools/SuperuserTests/bin/Debug/net11.0/SuperuserTests.dll"
dotnet=${DOTNET:-dotnet}
if [[ ! -f "$runner" ]]; then "$dotnet" build "$addon/Tools/SuperuserTests" --nologo; fi
"$dotnet" "$runner"
