#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/../.."
if grep -rEn --include='*.csx' 'SBPublic(Provider|Fixture|Benchmark|Tests)' Assets ||
	find Assets -name 'SBPublicProvider*' -o -name 'SBPublicFixture*' -o -name 'SBPublicBenchmark*' -o -name 'SBPublicTests*' | grep .; then
	echo 'Test-only public stat provider or hook in shipped assets' >&2
	exit 1
fi
printf 'Release, %s, %s, .NET %s\n' "$(uname -sm)" "$(awk -F ': ' '/model name/ {print $2; exit}' /proc/cpuinfo)" "$(dotnet --version)"
dotnet run -c Release --project Tools/SuperuserTests -- --benchmark SBPublicBenchmark
