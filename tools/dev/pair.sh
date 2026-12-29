#!/bin/sh
# sh tools/dev/pair.sh [clients]: dev instances on this machine, instance 1 hosting an online-type lobby over 127.0.0.1
# and instances 2.. joined to it (CbDev.Loopback). Commands for a client take -Id <n>. Stop all: sh tools/dev/pair.sh stop
# MP="<host> <clients>" writes the More Players config before each start: on | off | alt (on, other balance value);
# stop puts the config back as it was.
# SIZE="<width> <height>" sets the window size of every instance. FPS=<n> sets the frame cap (default 60, 0 = none). START="-Sandbox" adds switches to every cb.ps1 start.
# A further instance is not started with under 9 GB of memory free (each takes about 3.4 GB).
cd "$(dirname "$0")/../.." || exit 1
CFG="/c/Program Files (x86)/Steam/steamapps/common/Chained Beasts/BepInEx/config/chainedbeasts.moreplayers.cfg"
ps1() { powershell.exe -NoProfile -Command "& './tools/dev/cb.ps1' $*" 2>&1 | grep -v '^\s*$'; }
cmd() { ps1 "cmd '$2' -Id $1" | tail -1; }
KEPT=tools/dev/state/moreplayers.cfg.kept
mp() {
  [ -n "$1" ] || return 0
  if [ ! -e "$KEPT" ] && [ ! -e "$KEPT.none" ]; then
    if [ -e "$CFG" ]; then cp "$CFG" "$KEPT"; else : > "$KEPT.none"; fi
  fi
  case "$1" in
    on) printf '[General]\nEnabled = true\n' > "$CFG" ;;
    off) printf '[General]\nEnabled = false\n' > "$CFG" ;;
    alt) printf '[General]\nEnabled = true\n[Balance]\nEnemyBudgetSix = 3.5\n' > "$CFG" ;;
  esac
}
if [ "$1" = stop ]; then
  for f in $(ls tools/dev/state/run*.json 2>/dev/null | sort -r); do
    id=$(basename "$f" .json); id=${id#run}; ps1 "stop -Id ${id:-1}" | tail -1
  done
  if [ -e "$KEPT" ]; then mv "$KEPT" "$CFG" && echo "More Players config put back"
  elif [ -e "$KEPT.none" ]; then rm -f "$CFG" "$KEPT.none" && echo "More Players config removed"; fi
  exit 0
fi
clients=${1:-1}
set -- $SIZE; size="${2:+-Width $1 -Height $2} -Fps ${FPS:-60}"
# join <n>: waits until the instance can take the direct transport, joins, waits until it is a connected client.
join() {
  k=0; while [ $k -lt 20 ]; do
    r=$(cmd $1 "call CbDev.Loopback.Use Client$1")
    case "$r" in *NetworkManagerEx*|*failed*|*"did not answer"*|"") sleep 3;; *) break;; esac
    k=$((k + 1))
  done
  cmd $1 "invoke GameManager JoinRemoteServer LOOPBK" >/dev/null
  k=0; while [ $k -lt 10 ]; do
    sleep 3; r=$(cmd $1 "call CbDev.Loopback.State x")
    case "$r" in *client=True*) echo "$r"; return 0;; esac
    k=$((k + 1))
  done
  echo "$r"; return 1
}
set -- $MP; mphost=$1; mpclient=$2
mp "$mphost"
ps1 "start $size $START" | tail -1; sleep 12
cmd 1 "call CbDev.Loopback.Use Host"
cmd 1 "invoke GameManager HostRemoteServer" >/dev/null; sleep 8
cmd 1 "call CbDev.Loopback.State x"
mp "$mpclient"
n=2
while [ $n -le $((clients + 1)) ]; do
  free=$(powershell.exe -NoProfile -Command '[int]((Get-CimInstance Win32_OperatingSystem).FreePhysicalMemory / 1MB)' | tr -d '\r')
  [ "$free" -ge 9 ] || { echo "only $free GB free: no instance $n"; break; }
  ps1 "start -Id $n $size $START" | tail -1; sleep 8
  join $n || { echo "instance $n did not join; trying again"; join $n; }
  n=$((n + 1))
done
sleep 5
r=$(cmd 1 "call CbDev.Loopback.State x")
case "$r" in *"clients=$((clients + 1)) "*) ;; *) echo "RIG INCOMPLETE: $((clients + 1)) clients expected";; esac
echo "$r"
