#!/bin/sh
# greys.sh "<Name:HEX, ...>" <shot> <c0> <c1> <c2> <c3> [<shot> <c0> ...] [hub]: lobby shots of four beasts in the given colours.
# The list replaces the extra colours for the test (first entry is colour index 4). Shots go to tools/dev/state/shots/grey_*.png.
# Changes the game's More Colors config and plugin for the test and puts both back on exit.
cd "$(dirname "$0")/../.."
G="/c/Program Files (x86)/Steam/steamapps/common/Chained Beasts/BepInEx"
CFG="$G/config/chainedbeasts.morecolors.cfg"
EXTRA=$1; shift
if tasklist //FI "IMAGENAME eq ChainedBeasts.exe" | grep -q ChainedBeasts; then echo "game is running; not starting"; exit 1; fi
cb() { powershell.exe -NoProfile -Command "& './tools/dev/cb.ps1' cmd '$1'" 2>&1 | tail -${2:-1}; }
cleanup() {
  powershell.exe -NoProfile -Command "& './tools/dev/cb.ps1' stop" 2>&1 | tail -1
  sleep 2
  cp -p tools/dev/state/morecolors.cfg.bak "$CFG" && echo "colour config restored"
  cp -p tools/dev/state/release-dll/MoreColors.dll "$G/plugins/MoreColors.dll" && echo "release plugin restored: $(sha256sum "$G/plugins/MoreColors.dll" | cut -c1-12)"
}
cp -p "$CFG" tools/dev/state/morecolors.cfg.bak || exit 1
trap cleanup EXIT
sed -i "s|^Extra = .*|Extra = $EXTRA|" "$CFG"
dotnet build src/MoreColors -c Release -p:Deploy=true -p:Probe=true 2>&1 | grep -E "rror\(s\)"
shot() {   # shot <name> <colour for player 0> <1> <2> <3>
  name=$1; shift
  p=0
  for c in "$@"; do
    cb "call MoreColors.Probe.SetState $p COLOUR_SELECT" >/dev/null
    cb "call MoreColors.Probe.Pick $p $c" >/dev/null
    cb "call MoreColors.Probe.SetState $p CHARACTER_CONFIRM" >/dev/null
    p=$((p + 1))
  done
  sleep 3
  cb "call MoreColors.Probe.State" 6
  powershell.exe -NoProfile -Command "& './tools/dev/cb.ps1' shot grey_${name}_ui -ShotWidth 0" 2>&1 | tail -1
  cb "set UIGameServerLobby transform.localScale 0,0,0" >/dev/null; sleep 1
  powershell.exe -NoProfile -Command "& './tools/dev/cb.ps1' shot grey_${name} -ShotWidth 0" 2>&1 | tail -1
  cb "set UIGameServerLobby transform.localScale 1,1,1" >/dev/null
}
sh tools/dev/lobby.sh 4 | tail -1
while [ $# -ge 5 ]; do last=$1; shot "$1" "$2" "$3" "$4" "$5"; shift 5; done
if [ "$1" = hub ]; then   # trailing "hub": ready everyone and shoot the same colours in the run's first room
  for p in 0 1 2 3; do cb "call MoreColors.Probe.Rpc HandleSubmitRpc $p" >/dev/null; done
  sleep 22
  powershell.exe -NoProfile -Command "& './tools/dev/cb.ps1' shot grey_${last}_hub -ShotWidth 0" 2>&1 | tail -1
fi
