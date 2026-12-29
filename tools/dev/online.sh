# . tools/dev/online.sh   helpers for a run on the loopback rig (pair.sh); instance 1 is the host.
# on <id> <command>   harness command on one instance      shot <id> <name> [width]
# scn <id>            loaded scenes                         ids       running instances
# each <command>      the command on every instance, %p replaced by that instance's player index
# ready               every player confirms in the pre-game lobby from its own instance
# errsall [lines]     errs.sh for every instance, only those with something to show
# state <id>          <scene>/<night state>, e.g. GameLevelLobby/TRAINER or Level_0/
# skip [seconds]      one SkipToNextGameState on the host, then wait until host and last client agree on a new state
on() { powershell.exe -NoProfile -Command "& './tools/dev/cb.ps1' cmd '$2' -Id $1" 2>&1 | grep -v '^\s*$' | tail -${3:-1} | cut -c1-${4:-230}; }
shot() { powershell.exe -NoProfile -Command "& './tools/dev/cb.ps1' shot $2 -Id $1 -ShotWidth ${3:-960}" 2>&1 | tail -1 | sed 's/.*shots.//'; }
scn() { powershell.exe -NoProfile -Command "& './tools/dev/cb.ps1' cmd 'scenes' -Id $1" 2>&1 | grep '^scene' | sed 's/scene //' | tr '\n' ' '; echo; }
ids() { ls tools/dev/state/run*.json 2>/dev/null | sed 's/.*run\([0-9]*\)\.json/\1/; s/^$/1/' | sort -n | tr '\n' ' '; }
each() { for i in $(ids); do on $i "$(echo "$1" | sed "s/%p/$((i - 1))/g")" >/dev/null; done; }
ready() { each "call MoreColors.Probe.Rpc HandleSubmitRpc %p"; }
errsall() { for i in $(ids); do o=$(sh tools/dev/errs.sh ${1:-6} $i | grep -v '^==' | cut -c1-220); [ -n "$o" ] && { echo "instance $i:"; echo "$o"; }; done; echo "errors listed for: $(ids)"; }
state() { echo "$(scn $1 | sed 's/MainScene (active) ServerScene //; s/ *$//')/$(on $1 'dump GameLobby PreBattleState.Value' 1 40 | grep -o '^[A-Z_]*$')"; }
skip() {
  last=$(ids | tr ' ' '\n' | grep . | tail -1); before=$(state 1)
  on 1 'call MoreColors.Probe.Opt SkipToNextGameState' >/dev/null
  t=0; while [ $t -lt ${1:-90} ]; do
    sleep 5; t=$((t + 5)); now=$(state 1)
    [ "$now" != "$before" ] && [ "$now" != "/" ] && [ "$(state $last)" = "$now" ] && { sleep 6; state 1; return 0; }
  done
  echo "still $(state 1) (client $last: $(state $last)) after ${1:-90} s"; return 1
}
