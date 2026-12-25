@echo off
rem build-if-needed PROJECT PROGRAM: builds only when a source file has changed since the last build that worked.
setlocal
cd /d "%~dp0.."
set "HS_EXE=src\%~1\bin\Release\net10.0\%~2.exe"
set "HS_MARK=src\%~1\bin\Release\built.txt"
powershell -NoProfile -Command "$e=$env:HS_EXE; $m=$env:HS_MARK; if (-not (Test-Path $e) -or -not (Test-Path $m)) { exit 1 }; $t=(Get-Item $m).LastWriteTimeUtc; if ((Get-Item Directory.Build.props).LastWriteTimeUtc -gt $t) { exit 1 }; foreach ($p in Get-ChildItem src -Directory) { foreach ($f in @($p) + @(Get-ChildItem $p.FullName -Exclude bin,obj) + @(Get-ChildItem $p.FullName -Directory -Exclude bin,obj | Get-ChildItem -Recurse)) { if ($f.LastWriteTimeUtc -gt $t) { exit 1 } } }; exit 0"
if not errorlevel 1 exit /b 0
echo Something has changed, so the game is built first. This takes a moment.
rem the time is noted before the build, so that what is changed during it counts next time
echo built> "%TEMP%\howdysim-%~1.txt"
dotnet build "src\%~1" -c Release -v q --nologo
if errorlevel 1 exit /b 1
move /y "%TEMP%\howdysim-%~1.txt" "%HS_MARK%" >nul
exit /b 0
