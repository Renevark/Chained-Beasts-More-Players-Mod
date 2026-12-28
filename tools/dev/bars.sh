#!/bin/sh
# sh tools/dev/bars.sh <name>:<slots> ...   six-player first room, one shot per PlayerBarSlots value
G="/c/Program Files (x86)/Steam/steamapps/common/Chained Beasts/BepInEx"
for spec in "$@"; do
  name=${spec%%:*}; slots=${spec#*:}
  printf '[General]\nEnabled = true\n\n[Layout]\nPlayerBarSlots = %s\n' "$slots" > "$G/config/chainedbeasts.moreplayers.cfg"
  sh tools/dev/lobby.sh 6 ready | tail -1
  sleep 18
  powershell.exe -NoProfile -Command "& './tools/dev/cb.ps1' shot bar_$name -ShotWidth 0" 2>&1 | tail -1
  sh tools/dev/errs.sh 6 | grep -v "Chain layout\|no available chain\|^=="
  powershell.exe -NoProfile -Command "& './tools/dev/cb.ps1' stop" 2>&1 | tail -1
  sleep 3
done
