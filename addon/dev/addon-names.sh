#!/bin/bash
# Writes the lists of Superuser's script paths and class names after a script was added, renamed or removed:
#   Assets/Code/Core/Modules/SuperuserFiles.csx   read by the host, to notice another addon replacing one of our files
#   ../examples/superuser-names.txt               read by examples/check-addon.py, for addon authors
cd "$(dirname "$0")/.." || exit 2
files=Assets/Code/Core/Modules/SuperuserFiles.csx
paths=$(cd Assets/Code && find . -name '*.csx' | sed 's|^\./||; s|\.csx$||' | tr 'A-Z' 'a-z' | LC_ALL=C sort)
{
	sed '/public const string Paths/,$d' "$files"
	printf '\tpublic const string Paths = @"%s";\n}\n' "$paths"
} > "$files.new" && mv "$files.new" "$files"
{
	echo "$paths" | sed 's|^|path code/|; s|$|.csx|'
	find Assets/Code -name '*.csx' -print0 | xargs -0 grep -hoE '^(public |internal )?(static |sealed |abstract |partial )*(class|struct|enum|interface|record) [A-Za-z_][A-Za-z0-9_]*' |
		awk '{ print "class " $NF }' | LC_ALL=C sort -u
} > ../examples/superuser-names.txt
echo "$(grep -c '^path' ../examples/superuser-names.txt) paths, $(grep -c '^class' ../examples/superuser-names.txt) classes."
