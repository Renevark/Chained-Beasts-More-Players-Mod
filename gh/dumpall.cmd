@echo off
rem usage: dumpall.cmd   (decompiles every game method in decomp\dumplist.txt to decomp\src and writes decomp\FUNC_INDEX.txt)
set JAVA_HOME=C:\Program Files\Eclipse Adoptium\jdk-25.0.4.101-hotspot
set GHIDRA_MAXMEM=24G
set SP=%~dp0
if "%SP:~-1%"=="\" set SP=%SP:~0,-1%
call "C:\Tools\Unreal Engine Modding\Ghidra\support\analyzeHeadless.bat" "%SP%\proj" ga -process -noanalysis -readOnly -scriptPath "%SP%\scripts" -postScript DumpAll.java "%SP%\..\decomp\dumplist.txt" "%SP%\..\decomp\src" "%SP%\..\decomp\FUNC_INDEX.txt" > "%SP%\dumpall_log.txt" 2>&1
