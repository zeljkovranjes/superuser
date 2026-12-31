#!/bin/bash
# The game drops a whole style sheet when it finds a variable set inside a block, and says nothing. It also scales em twice
# above 1080p. Exits 1 on either.
cd "$(dirname "$0")/.." || exit 2
bad=$(grep -rnE --include='*.scss' '^[[:space:]]+\$[A-Za-z0-9_-]+[[:space:]]*:|[^A-Za-z0-9_-][0-9.]+em\b' Assets/Code)
[ -z "$bad" ] && exit 0
echo "Set variables at the top of the file, and use px instead of em:"
echo "$bad"
exit 1
