#!/bin/sh
# errs.sh [lines] [instance]: exceptions of the running or last dev instance, grouped by the game frame that threw, with counts
S="$(dirname "$0")/state"
B="$S/bep${2#1}.log"
L="$USERPROFILE/AppData/LocalLow/Featherweight Games/ChainedBeasts/Player.log"
[ -n "${2#1}" ] && L="$S/player$2.log"
echo "== BepInEx log"
grep -A5 "native->managed trampoline" "$B" | grep "^  at " | grep -v "System.Action" | cut -c1-160 | sort | uniq -c | sort -rn | head -${1:-15}
grep "More Players\] \|More Colors\] " "$B" | grep -i "warn\|error\|fail" | cut -c1-200 | sort | uniq -c | head
echo "== Player.log"
awk '/Exception: |Exception$/ {want=1; next} want && /^  at / { if ($0 !~ /ThrowHelper|^  at System[.]|set_localScale/) { print substr($0,1,150); want=0 } next } /^Parameter name/ {next} {want=0}' "$L" | sort | uniq -c | sort -rn | head -${1:-15}
grep "^\[.*\] .*\(no valid\|no available\|not found\|missing\)" "$L" | cut -c1-200 | sort | uniq -c | head
