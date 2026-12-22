#!/bin/bash
# Writes the lists of Superuser's script paths and class names after a script was added, renamed or removed:
#   Assets/Code/Core/Modules/SuperuserFiles.csx   read by the host, to notice another addon replacing one of our files
#   ../examples/superuser-names.txt               read by examples/check-addon.py, for addon authors
# With --check it writes nothing and exits 1 when they are out of date.
cd "$(dirname "$0")/.." || exit 2
files=Assets/Code/Core/Modules/SuperuserFiles.csx
names=../examples/superuser-names.txt
new=$(mktemp -d) || exit 2
trap 'rm -rf "$new"' EXIT
paths=$(cd Assets/Code && find . -name '*.csx' | sed 's|^\./||; s|\.csx$||' | tr 'A-Z' 'a-z' | LC_ALL=C sort)
{
	sed '/public const string Paths/,$d' "$files"
	printf '\tpublic const string Paths = @"%s";\n}\n' "$paths"
} > "$new/files"
{
	echo "$paths" | sed 's|^|path code/|; s|$|.csx|'
	find Assets/Code -name '*.csx' -print0 | xargs -0 grep -hoE '^(public |internal )?(static |sealed |abstract |partial )*(class|struct|enum|interface|record) [A-Za-z_][A-Za-z0-9_]*' |
		awk '{ print "class " $NF }' | LC_ALL=C sort -u
} > "$new/names"
if [ "$1" = --check ]; then
	cmp -s "$new/files" "$files" && cmp -s "$new/names" "$names" && echo "The lists of names are up to date." && exit 0
	echo "The lists of Superuser's scripts and classes are out of date: run dev/addon-names.sh."
	exit 1
fi
cat "$new/files" > "$files"
cat "$new/names" > "$names"
echo "$(grep -c '^path' "$names") paths, $(grep -c '^class' "$names") classes."
