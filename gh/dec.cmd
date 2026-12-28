@echo off
rem usage: dec.cmd out.c rva1 rva2 ...   (hex RVAs relative to GameAssembly.dll base, without 0x)
set JAVA_HOME=C:\Program Files\Eclipse Adoptium\jdk-25.0.4.101-hotspot
set GHIDRA_MAXMEM=12G
set SP=%~dp0
if "%SP:~-1%"=="\" set SP=%SP:~0,-1%
call "C:\Tools\Unreal Engine Modding\Ghidra\support\analyzeHeadless.bat" "%SP%\proj" ga -process -noanalysis -readOnly -scriptPath "%SP%\scripts" -postScript DumpRva.java %* > "%SP%\dec_log.txt" 2>&1
