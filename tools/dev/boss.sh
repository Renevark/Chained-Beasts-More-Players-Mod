#!/bin/sh
# sh tools/dev/boss.sh <players> <day>   Run that starts on <day> (1-based; 3, 6, 9 and 10 are the boss days), skipped ahead to that day's fight. GOD=1 turns on god mode, BOSS=<EnemyType> forces the boss, JOIN=<0-3> fixes the odd fifth player's tie.
# Prints the player-count multipliers and the live enemies (MorePlayers.AfflictAid.Fight). Leaves the instance running.
cd "$(dirname "$0")/../.."
cb() { powershell.exe -NoProfile -Command "& './tools/dev/cb.ps1' cmd '$1'" 2>&1 | tail -${3:-1} | cut -c1-${2:-900}; }
scenes() { powershell.exe -NoProfile -Command "& './tools/dev/cb.ps1' cmd 'scenes'" 2>&1 | grep "^scene"; }
(powershell.exe -NoProfile -ExecutionPolicy Bypass -File tools/dev/memguard.ps1 -Minutes 15 > /dev/null 2>&1 &)
sh tools/dev/lobby.sh "$1" | tail -1
cb "invoke SROptions set_ForceStartingDay $2" >/dev/null
[ -n "$BOSS" ] && cb "invoke SROptions set_ForceBossType $BOSS" >/dev/null
[ -n "$JOIN" ] && cb "call MorePlayers.Chains.Join $JOIN" >/dev/null
p=0; while [ $p -lt "$1" ]; do cb "call MoreColors.Probe.SetState $p CHARACTER_CONFIRM" >/dev/null; cb "call MoreColors.Probe.Rpc HandleSubmitRpc $p" >/dev/null; p=$((p+1)); done
i=0; while [ $i -lt 12 ]; do sleep 6; scenes | grep -q "^scene GameLevel" && break; i=$((i+1)); done; sleep 6
# A skip while a fight scene is still loading skips the fight, so only skip from the night scene.
i=0; while [ $i -lt 40 ]; do
  case "$(cb "call MorePlayers.AfflictAid.Fight x")" in *"| wave"*) break;; esac
  scenes | grep -q "^scene GameLevelLobby" && { cb "call MoreColors.Probe.Opt SkipToNextGameState" >/dev/null; sleep 8; }
  sleep 4; i=$((i+1))
done
[ -n "$GOD" ] && cb "invoke SROptions set_GodMode True" >/dev/null
sleep ${WAIT:-12}
powershell.exe -NoProfile -Command "& './tools/dev/cb.ps1' shot boss$1_day$2 -ShotWidth 0" 2>&1 | tail -1
cb "call MorePlayers.AfflictAid.Fight x"
sh tools/dev/errs.sh | grep -v "^==" | head -8
