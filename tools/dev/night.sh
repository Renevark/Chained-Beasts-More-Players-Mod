#!/bin/sh
# sh tools/dev/night.sh <players>   One whole night: healer, trainer (train until the level-up, then give up), level-up, mission offer.
# Shots night<players>_<step>.png. Leaves the instance running.
n=$1
cb() { powershell.exe -NoProfile -Command "& './tools/dev/cb.ps1' cmd '$1'" 2>&1 | tail -1 | cut -c1-160; }
shot() { powershell.exe -NoProfile -Command "& './tools/dev/cb.ps1' shot night${n}_$1 -ShotWidth 0" 2>&1 | tail -1; }
each() { i=0; while [ $i -lt "$n" ]; do cb "call MoreColors.Probe.Menu $1 $i $2" >/dev/null; i=$((i+1)); done; }
sh tools/dev/trainer.sh "$n" | tail -1
shot trainer
for r in 1 2 3 4; do each "UIGameLobbyTrainerRpc HandleTrainingNavigationSelectedRpc" True; sleep 11; done
shot trained
each "UIGameLobbyTrainerRpc HandleTrainingNavigationSelectedRpc" False; sleep 9
shot levelup
each "UIGameLobbyTrainerRpc HandleUpgradeButtonSelectedRpc" 1; sleep $((12 + n * 3))
shot mission
sh tools/dev/errs.sh 8 | grep -v "Chain layout\|no available chain\|^=="
