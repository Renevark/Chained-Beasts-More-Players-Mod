#!/bin/sh
# sh tools/dev/trainer.sh <players>   Healer with every player drinking a different potion, then the trainer. Leaves the instance running.
n=$1
cb() { powershell.exe -NoProfile -Command "& './tools/dev/cb.ps1' cmd '$1'" 2>&1 | tail -1 | cut -c1-160; }
KEEP=1 sh tools/dev/screen.sh "$n" DOCTOR | tail -1
i=0; while [ $i -lt "$n" ]; do cb "call MoreColors.Probe.Menu UIGameLobbyDoctorRpc HandleSelectionFocusedRpc $i $((i+1))" >/dev/null; i=$((i+1)); done
i=0; while [ $i -lt "$n" ]; do cb "call MoreColors.Probe.Menu UIGameLobbyDoctorRpc HandleSubmitRpc $i" >/dev/null; i=$((i+1)); done
sleep $((10 + n * 5))
powershell.exe -NoProfile -Command "& './tools/dev/cb.ps1' shot trainer${n} -ShotWidth 0" 2>&1 | tail -1
sh tools/dev/errs.sh 8 | grep -v "Chain layout\|no available chain\|^=="
