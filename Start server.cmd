@echo off
rem Opens a world for friends without a window. Add the name of a save to choose one, or --help for the rest.
cd /d "%~dp0"
call "src\build-if-needed.cmd" HowdySim.Server "HowdySim Server" || (pause & exit /b 1)
"src\HowdySim.Server\bin\Release\net10.0\HowdySim Server.exe" %*
pause
