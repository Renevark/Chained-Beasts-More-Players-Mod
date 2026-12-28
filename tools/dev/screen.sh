#!/bin/sh
# sh tools/dev/screen.sh <players> <STATE> [<STATE> ...]   STATE: SHOP SURGEON DOCTOR TRAINER MISSIONS EVIL_OWNER
# KEEP=1 leaves the instance running on the first state.
# GIVE=<slot>:<InjuryType>:<levels>,... gives injuries in the first hub (More Players deployed).
# One instance per state: local co-op run, first fight skipped, the night opens on that screen. Shots: scr<players>_<STATE>_a/_b.png
n=$1; shift
cb() { powershell.exe -NoProfile -Command "& './tools/dev/cb.ps1' cmd '$1'" 2>&1 | tail -2 | tr -d '\n' | cut -c1-200; echo; }
for state in "$@"; do
  sh tools/dev/lobby.sh "$n" ready | tail -1
  sleep 18
  [ -n "$GIVE" ] && cb "call MorePlayers.AfflictAid.Give $GIVE" | cut -c1-200
  cb "invoke SROptions set_ForcePreBattleState $state" >/dev/null
  for i in 1 2 3; do cb "call MoreColors.Probe.Opt SkipToNextGameState" >/dev/null; sleep 13; done
  sleep 6
  powershell.exe -NoProfile -Command "& './tools/dev/cb.ps1' shot scr${n}_${state}_a -ShotWidth 0" 2>&1 | tail -1
  sleep 14
  powershell.exe -NoProfile -Command "& './tools/dev/cb.ps1' shot scr${n}_${state}_b -ShotWidth 0" 2>&1 | tail -1
  echo "== $state  potions: $(cb "dump RunDataManager potions" | cut -c1-40)"; sh tools/dev/errs.sh 8 | grep -v "Chain layout\|no available chain\|^=="
  [ -n "$KEEP" ] && exit 0
  powershell.exe -NoProfile -Command "& './tools/dev/cb.ps1' stop" 2>&1 | tail -1
  sleep 3
done
