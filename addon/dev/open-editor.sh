#!/bin/bash
# Opens this project in the s&box editor with the published Superuser switched off in the game's addon list, and switches it back
# on when the editor closes. The game mounts enabled Workshop addons after the project, so with both the published style sheets
# replace the ones being worked on while the scripts stay new.
set -euo pipefail
self=$(realpath "$0")
project=$(realpath "$(dirname "$self")/../superuser.sbproj")
engine=$(realpath "${FACEPUNCH_ENGINE:-$HOME/.local/share/Steam/steamapps/common/sbox}")
settings=$engine/config/workshop-addons.json
marker=$settings.superuser-was-on
key=facepunch.sandbox.$(jq -r '.Metadata.WorkshopId' "$project")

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
		systemctl --user reset-failed su-editor 2>/dev/null || true
		systemd-run -q --user --collect --unit=su-editor --working-directory="$engine" \
			-E DISPLAY -E WAYLAND_DISPLAY -E XDG_RUNTIME_DIR -E XAUTHORITY -E SteamAppId=590830 -E SteamGameId=590830 -E FACEPUNCH_ENGINE="$engine" \
			-p "ExecStartPre=$self --before" -p "ExecStopPost=$self --after" "$engine/sbox-dev" -project "$project" -mcp
		;;
esac
