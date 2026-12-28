#!/bin/sh
# sh tools/dev/pair.sh: two dev instances on this machine, instance 1 hosting an online-type lobby over 127.0.0.1 and
# instance 2 joined to it (CbDev.Loopback). Commands for the client take -Id 2. Stop both with: sh tools/dev/pair.sh stop
cd "$(dirname "$0")/../.." || exit 1
ps1() { powershell.exe -NoProfile -Command "& './tools/dev/cb.ps1' $*" 2>&1 | grep -v '^\s*$'; }
cmd() { ps1 "cmd '$2' -Id $1" | tail -1; }
if [ "$1" = stop ]; then ps1 "stop -Id 2" | tail -1; ps1 stop | tail -1; exit 0; fi
ps1 start | tail -1; sleep 12
cmd 1 "call CbDev.Loopback.Use Host"
cmd 1 "invoke GameManager HostRemoteServer" >/dev/null; sleep 8
cmd 1 "call CbDev.Loopback.State x"
ps1 "start -Id 2" | tail -1; sleep 10
cmd 2 "call CbDev.Loopback.Use Client"
cmd 2 "invoke GameManager JoinRemoteServer LOOPBK" >/dev/null; sleep 10
cmd 2 "call CbDev.Loopback.State x"
cmd 1 "call CbDev.Loopback.State x"
