#!/bin/sh
# sh tools/dev/fight.sh <players> <ChainLayout> ...   first fight with the layout forced; one shot each, chain log lines and errors
# KEEP=1 leaves the instance running in the last fight
# +<name> forces a layout the mod added (MorePlayers.Chains.Force); memguard.ps1 stops a run that passes 8 GB
# JOIN=<0-3> fixes how an odd fifth player is tied (MorePlayers.Chains.Join): 0, 2 first or second group, 1, 3 own ball
cd "$(dirname "$0")/../.."
cb() { powershell.exe -NoProfile -Command "& './tools/dev/cb.ps1' cmd '$1'" 2>&1 | tail -${2:-1}; }
n=$1; shift
for layout in "$@"; do
  (powershell.exe -NoProfile -ExecutionPolicy Bypass -File tools/dev/memguard.ps1 > /dev/null 2>&1 &)
  sh tools/dev/lobby.sh "$n" | tail -1
  case "$layout" in
    +*) layout=${layout#+}; cb "call MorePlayers.Chains.Force $layout" ;;
    *) cb "invoke SROptions set_ForceChainLayout $layout" ;;
  esac
  [ -n "$JOIN" ] && cb "call MorePlayers.Chains.Join $JOIN"
  p=0
  while [ $p -lt "$n" ]; do
    cb "call MoreColors.Probe.SetState $p CHARACTER_CONFIRM" >/dev/null
    cb "call MoreColors.Probe.Rpc HandleSubmitRpc $p" >/dev/null
    p=$((p + 1))
  done
  sleep 20
  cb "call MoreColors.Probe.Opt SkipToNextGameState"; sleep 14
  powershell.exe -NoProfile -Command "& './tools/dev/cb.ps1' shot fight${n}_$layout${JOIN:+_join$JOIN} -ShotWidth 0" 2>&1 | tail -1
  printf '%s chains per player:' "$layout"
  p=0
  while [ $p -lt "$n" ]; do
    printf ' %s/%s' "$(cb "dump Player#$p chains" 3 | grep -o '^\[[0-9]*\]' | tr -d '[]')" "$(cb "dump Player#$p chainBalls" 3 | grep -o '^\[[0-9]*\]' | tr -d '[]')"
    p=$((p + 1))
  done
  echo " (chains/balls), live chains $(cb "find Chain" 40 | grep -c ' on '), weights $(cb "find ChainWeight" 40 | grep -c ' on '), $(cat tools/dev/state/mem.log)"
  powershell.exe -NoProfile -Command "& './tools/dev/cb.ps1' log -Pattern 'Chains |Forced layout|More Players.*rror'" 2>&1 | tail -3
  sh tools/dev/errs.sh | grep -v "^==" | head -8
  [ -n "$KEEP" ] && [ "$layout" = "$(eval echo \${$#} | tr -d +)" ] && exit 0
  powershell.exe -NoProfile -Command "& './tools/dev/cb.ps1' stop" 2>&1 | tail -1
  sleep 3
done
