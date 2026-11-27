@echo off
rem Developer helper: sets up the MSVC environment (VS Build Tools 2022) and runs build.cmd
set "PATH=%PATH%;C:\Program Files (x86)\Microsoft Visual Studio\Installer"
call "C:\Program Files (x86)\Microsoft Visual Studio\2022\BuildTools\Common7\Tools\VsDevCmd.bat" -arch=x64 -no_logo
if errorlevel 1 exit /b 1
cd /d "%~dp0"
call "%~dp0build.cmd"
