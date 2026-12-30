@echo off
rem Builds and runs the offline save merge tests, x86 then x64. Argument "compile": only compile.
setlocal
for /f "usebackq delims=" %%i in (`"%ProgramFiles(x86)%\Microsoft Visual Studio\Installer\vswhere.exe" -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath`) do set "VSDIR=%%i"
if not defined VSDIR (echo Visual Studio with the C++ tools not found & exit /b 1)
cd /d "%~dp0"
call :one 32 %1 || exit /b 1
call :one 64 %1 || exit /b 1
exit /b 0
:one
setlocal
call "%VSDIR%\VC\Auxiliary\Build\vcvars%1.bat" >nul 2>&1 || exit /b 1
if not exist out%1 mkdir out%1
if "%2"=="compile" goto compile
cl /nologo /O2 /MT /W4 /WX /EHsc /DSAVEMERGE_TEST /Foout%1\ /Feout%1\savemerge-test.exe savemerge.cpp verify.cpp test.cpp kernel32.lib || exit /b 1
out%1\savemerge-test.exe
exit /b
:compile
cl /nologo /c /O2 /MT /W4 /WX /EHsc /DSAVEMERGE_TEST /Foout%1\ savemerge.cpp verify.cpp
exit /b
