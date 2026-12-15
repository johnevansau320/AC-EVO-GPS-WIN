@echo off
rem Runs the AC EVO probe from the repository root, so its log lands in recordings\.
cd /d "%~dp0..\.."
dotnet run --project tools\AcEvoProbe
pause
