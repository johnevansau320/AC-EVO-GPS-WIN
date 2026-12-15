# Builds AcEvoGps.exe as one self-contained file in publish\ (no .NET install needed on the player's PC).
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
dotnet publish src/AcEvoGps.App -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -o publish
if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed" }
$exe = Get-Item publish\AcEvoGps.exe
Write-Host ("{0}  {1:N1} MB" -f $exe.FullName, ($exe.Length / 1MB))
