@echo off
cd /d "%~dp0"
call "src\build-if-needed.cmd" HowdySim.Game HowdySim || (pause & exit /b 1)
start "" "src\HowdySim.Game\bin\Release\net10.0\HowdySim.exe"
