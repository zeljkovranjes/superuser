#!/bin/bash
# Opens this project in the s&box editor with the published Superuser switched off in the game's addon list, and switches it back
# on when the editor closes. The game mounts enabled Workshop addons after the project, so with both the published style sheets
# replace the ones being worked on while the scripts stay new.
set -euo pipefail
self=$(realpath "$0")
engine=$(realpath "${FACEPUNCH_ENGINE:-/}")
[[ -x $engine/sbox-dev ]] || engine=$(realpath "$HOME/.local/share/Steam/steamapps/common/sbox") # a source checkout has no editor to start
settings=$engine/config/workshop-addons.json
marker=$settings.superuser-was-on
key=${2:-}

write() { jq --arg key "$key" --arg on "$1" '.[$key].Value = $on' "$settings" > "$settings.new" && mv "$settings.new" "$settings"; }

case ${1:-} in
	--before)
		[[ -f $settings && $(jq -r --arg key "$key" '.[$key].Value // "true"' "$settings") == true ]] || exit 0
		jq --arg key "$key" '.[$key] //= {Value: "true", Timeout: -1, DeleteAt: 0}' "$settings" > "$settings.new" && mv "$settings.new" "$settings"
		touch "$marker"
		write false
		;;
	--after)
		[[ -f $marker ]] || exit 0
		write true
		rm -f "$marker"
		;;
	*)
		project=$(realpath "$(dirname "$self")/../superuser.sbproj")
		key=facepunch.sandbox.$(jq -r '.Metadata.WorkshopId' "$project")
		# The restore step must outlive this checkout: a worktree can be gone when its editor closes.
		install -D -m 755 "$self" "$HOME/.local/state/superuser/open-editor.sh"
		hook="$HOME/.local/state/superuser/open-editor.sh"
		systemctl --user reset-failed su-editor 2>/dev/null || true
		systemd-run -q --user --collect --unit=su-editor --working-directory="$engine" \
			-E DISPLAY -E WAYLAND_DISPLAY -E XDG_RUNTIME_DIR -E XAUTHORITY -E SteamAppId=590830 -E SteamGameId=590830 -E FACEPUNCH_ENGINE="$engine" \
			-p "ExecStartPre=$hook --before $key" -p "ExecStopPost=$hook --after $key" "$engine/sbox-dev" -project "$project" -mcp
		;;
esac
