@echo off
rem Runs the AC EVO drive recorder from the repository root; recordings go to recordings\.
rem Uses tools\AcEvoRecorder\markers.txt if you made one, otherwise the example list.
cd /d "%~dp0..\.."
set MARKERS=tools\AcEvoRecorder\markers.example.txt
if exist tools\AcEvoRecorder\markers.txt set MARKERS=tools\AcEvoRecorder\markers.txt
dotnet run --project tools\AcEvoRecorder -- --markers "%MARKERS%"
pause
