@echo off
rem one-time: import GameAssembly.dll without analysis and name every method from decomp\syms.txt
set JAVA_HOME=C:\Program Files\Eclipse Adoptium\jdk-25.0.4.101-hotspot
set GHIDRA_MAXMEM=12G
set SP=%~dp0
if "%SP:~-1%"=="\" set SP=%SP:~0,-1%
call "C:\Tools\Unreal Engine Modding\Ghidra\support\analyzeHeadless.bat" "%SP%\proj" ga -import "%SP%\GameAssembly.dll" -overwrite -noanalysis -scriptPath "%SP%\scripts" -postScript Setup.java "%SP%\..\decomp\syms.txt" > "%SP%\setup_log.txt" 2>&1
