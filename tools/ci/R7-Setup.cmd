@echo off
rem R7 build machine setup: double-click to run phase 1 (asks UAC). Extra args pass through, e.g.
rem   R7-Setup.cmd -DryRun      R7-Setup.cmd -Phase2      R7-Setup.cmd -InstallPoller -HostName <name> -Prefixes "<prefix>/**"
set "PS1=%~dp0R7-Setup.ps1"
set "SH=pwsh"
where pwsh >nul 2>&1 || set "SH=powershell"
rem -Probe: Sandbox probes Q1/Q1b/Q2 again, no UAC (needs one elevated -Phase2 run first)
if /i "%~1"=="-Probe" ( %SH% -NoProfile -ExecutionPolicy Bypass -File "%PS1%" %* & exit /b )
powershell -NoProfile -ExecutionPolicy Bypass -Command "Start-Process %SH% -Verb RunAs -ArgumentList '-NoProfile -ExecutionPolicy Bypass -File \"%PS1%\" %*'"
