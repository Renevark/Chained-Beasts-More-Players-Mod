#!/bin/sh
# lobby.sh <players> [ready]: start the dev instance, enter the local co-op lobby with that many virtual players,
# and with "ready" confirm every player so the run starts. START="-Sandbox" adds switches to cb.ps1 start.
cd "$(dirname "$0")/../.."
cb() { powershell.exe -NoProfile -Command "& './tools/dev/cb.ps1' cmd '$1'" 2>&1 | tail -${2:-1}; }
powershell.exe -NoProfile -Command "& './tools/dev/cb.ps1' start $START" 2>&1 | tail -1
sleep 14
cb "invoke UIMainMenu NavigateTo False 0 0 True"; sleep 2
cb "invoke UIMainMenu NavigateTo True 0 1 True"; sleep 7
cb "invoke SROptions AddTestRunEndLocalPlayers $1"; sleep 4
if [ "$2" = ready ]; then
  p=0
  while [ $p -lt "$1" ]; do
    cb "call MoreColors.Probe.SetState $p CHARACTER_CONFIRM" >/dev/null
    cb "call MoreColors.Probe.Rpc HandleSubmitRpc $p" >/dev/null
    p=$((p + 1))
  done
  sleep 2
fi
cb "call MoreColors.Probe.State" $(($1 + 2))
