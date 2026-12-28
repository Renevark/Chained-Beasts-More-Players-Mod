#!/bin/sh
# sh tools/dev/runend.sh <players> win|loss   Final boss day, the game's run-end debug option, then every result step for
# every player; shots runend<players>_<what>_<n>.png and the errors. Leaves the instance running.
cd "$(dirname "$0")/../.."
cb() { powershell.exe -NoProfile -Command "& './tools/dev/cb.ps1' cmd '$1'" 2>&1 | tail -${3:-1} | cut -c1-${2:-900}; }
shot() { powershell.exe -NoProfile -Command "& './tools/dev/cb.ps1' shot $1 -ShotWidth ${2:-960}" 2>&1 | tail -1 | sed 's/.*shots.//'; }
step() { cb "dump GameLevel |0" 4000 120 | grep "resultStep =" | sed 's/.*= //' | tr -d '\r '; }
done_step() { p=0; while [ $p -lt "$1" ]; do cb "call MoreColors.Probe.Menu GameLevel ResultStepCompleteRpc $p $2" >/dev/null; p=$((p+1)); done; }
GOD=1 WAIT=4 sh tools/dev/boss.sh "$1" 10 | tail -2 | cut -c1-300
[ "$2" = loss ] && cb "call MoreColors.Probe.Opt RunEndLoss" || cb "call MoreColors.Probe.Opt RunEndWin"
n=0; last=
while [ $n -lt 14 ]; do
  sleep 5; n=$((n+1)); s=$(step); echo "$n: $s $(shot runend$1_$2_$n)"
  case "$s" in
    CROWD_RESULT) [ "$last" = CROWD_RESULT ] && done_step "$1" 3;;
    UNLOCKS) [ "$last" = UNLOCKS ] && done_step "$1" 8;;
    GAME_OVER_STATS) [ "$last" = GAME_OVER_STATS ] && break;;
  esac
  last=$s
done
shot runend$1_$2_stats 0
sh tools/dev/errs.sh | grep -v "^==" | head -8 | cut -c1-220
