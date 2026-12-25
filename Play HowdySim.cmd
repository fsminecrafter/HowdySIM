@echo off
cd /d "%~dp0"
dotnet build src\HowdySim.Game -c Release -v q --nologo || (pause & exit /b 1)
start "" "src\HowdySim.Game\bin\Release\net10.0\HowdySim.exe"
