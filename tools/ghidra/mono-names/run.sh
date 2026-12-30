#!/bin/bash
# Windows-only: starts Ghidra through cmd.exe and analyzeHeadless.bat
# run.sh <log> <script> [args]: read-only headless script on lane C's project
L=$1; shift; cd "$(dirname "$0")"
export GHIDRA_INSTALL_DIR="$HOME/tools/ghidra_12.2/ghidra_12.2_PUBLIC" JAVA_HOME="$HOME/tools/jdk-25-temurin/jdk-25.0.5.1+2" GHIDRA_HEADLESS_MAXMEM=6G
W=$(cygpath -w "$PWD")
timeout 1500 nice -n 10 cmd.exe //d //c "$(cygpath -w $GHIDRA_INSTALL_DIR)\\support\\analyzeHeadless.bat" "$W" fix8g -process TS3W.exe -noanalysis -readOnly -scriptPath "$W" -postScript "$@" > $L 2>&1; echo exit $?; grep -E "ERROR|Exception" $L | head -5
