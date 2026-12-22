#!/usr/bin/env bash
# VM2 side only. Pass a session path printed by 'create'; no global process matching or data directories.
set -euo pipefail
root=/home/zeljko
engine=${SBREEN_CLIENT_ENGINE:-/tmp/su-gallery.5fQYrJoN/engine}
# create [--clients 2|3|4] sets the session capacity. start DIR [yard] [--clients N]
# can launch fewer clients; client DIR N and leave DIR N join/leave one at a time.
if [[ $1 == create ]]; then
  count=2
  if (( $# > 1 )); then
    [[ $# == 3 && $2 == --clients && $3 =~ ^[234]$ ]] || exit 2
    count=$3
  fi
  test -x "$engine/sbox" && test -x "$root/.dotnet/dotnet" || exit 2
  base=$(mktemp -d "$root/su-dedicated.XXXXXXXX")
  cd "$base"
  printf '%s\n' "$base" >.sbreen-session
  echo "$base"
  mkdir -m700 steamcmd server home run runtmp
  mkdir -p home/.steam/sdk64
  cd steamcmd
  curl -fsSL --max-time 45 https://steamcdn-a.akamaihd.net/client/installer/steamcmd_linux.tar.gz | tar xz
  HOME="$base/home" ./steamcmd.sh +force_install_dir "$base/server" +login anonymous +app_update 1892930 validate +quit >../install.log 2>&1 || { tail -12 ../install.log >&2; exit 1; }
  ln -s "$base/steamcmd/linux64/steamclient.so" "$base/home/.steam/sdk64/steamclient.so"
  cd ..
  printf '%s\n' "$count" >.client-count
  for ((n=1; n<=count; n++)); do
    mkdir -p "home$n" "client$n"/{data,logs,download,screenshots,templates,editor}
    cp -al "$engine"/{sbox,bin,core,addons,thirdpartylegalnotices} "client$n/"
    cp -a "$engine/config" "client$n/"
  done
  exit 0
fi
base=${2:?session path required}
[[ $base =~ ^/home/zeljko/su-dedicated\.[a-zA-Z0-9]{8}$ && ! -L $base && -O $base && -f $base/.sbreen-session ]] || exit 2
cd "$base"
[[ $(<.sbreen-session) == "$base" && $(pwd -P) == "$base" ]] || exit 2
count=2
if [[ -f .client-count ]]; then count=$(<.client-count); fi
[[ $count =~ ^[234]$ ]] || exit 2
clients=()
for ((n=1; n<=count; n++)); do clients+=("client$n"); done
unit=su-sbreen-${base##*.}
port=49392
environment=(XDG_RUNTIME_DIR="$base/run" TMPDIR="$base/runtmp" SteamAppId=590830 SteamGameId=590830)
identity() {
  app=$1
  case $app in
    server) home=$base/home ;;
    client[1-4]) (( ${app#client} <= count )) || exit 2; home=$base/home${app#client} ;;
    *) exit 2 ;;
  esac
  settings=(HOME="$home" XDG_CONFIG_HOME="$home/.config" XDG_DATA_HOME="$home/.local/share" XDG_CACHE_HOME="$home/.cache" FACEPUNCH_ENGINE="$base/$app")
}
launch() {
  identity "$1"; shift
  systemd-run --user --collect --unit="$unit-$app" --working-directory="$base/$app" --property=TimeoutStopSec=8 \
    /usr/bin/env "${environment[@]}" "${settings[@]}" "$@"
}
client() {
  local n=$1
  [[ $n =~ ^[1-4]$ && $n -le $count ]] || exit 2
  local width=1280 height=720
  if [[ $n == 1 && -f $base/viewport ]]; then
    case $(<"$base/viewport") in
      1080) width=1920; height=1080 ;;
      1440) width=2560; height=1440 ;;
      2160) width=3840; height=2160 ;;
      *) exit 2 ;;
    esac
  fi
  launch "client$n" /usr/bin/xvfb-run -a -s "-screen 0 ${width}x${height}x24 -nolisten tcp" ./sbox -nosteam -mcp -joinlocal +net_local_port "$port" +instanceid "$n" -sw -w "$width" -h "$height" +fps_max 30
}
stop() {
  for instance in "${clients[@]}" server; do
    if systemctl --user is-active --quiet "$unit-$instance.service"; then systemctl --user stop "$unit-$instance.service"; fi
  done
}
case $1 in
  start)
    launch_count=2
    flags=("${@:3}")
    if [[ ${flags[0]:-} == yard ]]; then flags=("${flags[@]:1}"); fi
    if (( ${#flags[@]} )); then
      [[ ${#flags[@]} == 2 && ${flags[0]} == --clients && ${flags[1]} =~ ^[234]$ && ${flags[1]} -le $count ]] || exit 2
      launch_count=${flags[1]}
    fi
    if ss -ltunH | grep -E ':(49392|27592|27593)\s'; then echo 'Test ports in use' >&2; exit 2; fi
    mkdir -p server/logs
    : >server/logs/sbox-server.log
    game=("$base/server/addons/sandbox/sandbox.sbproj" facepunch.flatgrass)
    if [[ ${3:-} == yard ]]; then game=("$base/server/addons/testgame/testgame.sbproj"); fi
    launch server ./sbox-server -nosteam -mcp +net_allow_local 1 +net_local_port "$port" +port 27592 +net_query_port 27593 \
      +hostname 'Superuser sBreen QA' +game "${game[@]}"
    # SuperuserGameBoot in portable games intentionally waits for the first active connection.
    signal='Superuser: ready '
    if [[ ${3:-} == yard ]]; then signal='Server started!'; fi
    ready=$(timeout 130 grep -iEm1 -e "$signal" -e '\[Breen\].*(exception|fail)|\.csx:[0-9]+:|is declared in both|could not load game|failed to load game|Compilation failed' <(tail -n+1 -F server/logs/sbox-server.log))
    echo "$ready" >&2; [[ $ready == *"$signal"* ]]
    for ((i=1; i<=launch_count; i++)); do client "$i"; done
    timeout 160 grep -m"$launch_count" 'is connected' <(tail -n+1 -F server/logs/sbox-server.log) >&2 ;;
  call|capture|drag)
    action=$1
    identity "$3"; shift 3
    group=$(systemctl --user show "$unit-$app.service" -p ControlGroup --value)
    [[ $group == */"$unit-$app.service" ]] || exit 2
    pid=''
    while read -r candidate; do
      if [[ $(readlink "/proc/$candidate/cwd") == "$base/$app" && $(readlink "/proc/$candidate/exe") == "$base/$app/"sbox* ]]; then pid=$candidate; break; fi
    done < "/sys/fs/cgroup$group/cgroup.procs"
    [[ $pid =~ ^[1-9][0-9]*$ ]] || exit 2
    if [[ $action == capture || $action == drag ]]; then
      [[ $app == client1 ]] || exit 2
      while IFS= read -r -d '' field; do
        case $field in DISPLAY=*|XAUTHORITY=*) export "$field" ;; esac
      done < "/proc/$pid/environ"
      [[ $DISPLAY =~ ^:[0-9]+$ && $XAUTHORITY == "$base"/runtmp/* ]] || exit 2
      if [[ $action == drag ]]; then
        [[ $# == 4 ]] || exit 2
        for number in "$@"; do [[ $number =~ ^[0-9]{1,4}$ ]] || exit 2; done
        exec xdotool mousemove "$1" "$2" sleep 0.2 mousedown 1 sleep 0.2 mousemove "$3" "$4" sleep 0.2 mouseup 1
      fi
      exec import -window root png:-
    fi
    cd "$app"
    exec env "${settings[@]}" "${environment[@]}" DOTNET_ROOT="$root/.dotnet" "$root/.dotnet/dotnet" "$base/$app/bin/managed/sbox-cli.dll" --connect "$pid" --call "$@" ;;
  viewport)
    case $3 in 1080|1440|2160) ;; *) exit 2 ;; esac
    printf '%s\n' "$3" >"$base/viewport"
    if systemctl --user is-active --quiet "$unit-client1.service"; then
      systemctl --user stop "$unit-client1.service"
      client 1
    fi ;;
  client)
    systemctl --user is-active --quiet "$unit-server.service"
    client "$3" ;;
  leave)
    [[ $3 =~ ^[1-4]$ && $3 -le $count ]] || exit 2
    systemctl --user stop "$unit-client$3.service" ;;
  reset)
    stop
    # The test tree owns these data directories. Preserve the old state outside
    # the game roots for inspection rather than deleting player information.
    before=$(mktemp -d "$base/before-reset.XXXXXXXX")
    for instance in server "${clients[@]}"; do
      if [[ -d $instance/data && ! -L $instance/data ]]; then mv "$instance/data" "$before/$instance"; fi
      mkdir -m700 "$instance/data"
    done
    echo "$before" ;;
  stop) stop ;;
  destroy) stop; cd "$root"; rm -rf -- "$base" ;;
  *) exit 2 ;;
esac
