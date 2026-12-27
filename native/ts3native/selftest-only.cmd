@echo off
rem Compiles and runs only selftest.exe (no asi, no helper tools): the check command of tools/harness/run-mutants.ts for native files.
rem Usage: selftest-only.cmd [out folder without spaces, default out-mut]
setlocal
for /f "usebackq delims=" %%i in (`"%ProgramFiles(x86)%\Microsoft Visual Studio\Installer\vswhere.exe" -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath`) do set "VSDIR=%%i"
if not defined VSDIR (echo Visual Studio with the C++ tools not found & exit /b 1)
call "%VSDIR%\VC\Auxiliary\Build\vcvars32.bat" >nul || exit /b 1
cd /d "%~dp0"
set "OUT=%~1"
if not defined OUT set "OUT=out-mut"
if not exist %OUT% mkdir %OUT%
cl /nologo /O2 /MT /W4 /WX /wd4505 /Fo%OUT%\ /Fe%OUT%\selftest.exe selftest.cpp kernel32.lib /link /BASE:0x20000000 || exit /b 1
%OUT%\selftest.exe || exit /b 1
