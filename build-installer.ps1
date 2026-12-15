<#
.SYNOPSIS
  Builds the Windows installer: installer\Output\AcEvoGpsSetup-<version>.exe, with the map data package bundled.
.PARAMETER SkipBuild
  Use the AcEvoGps.exe already in publish\ instead of running build.ps1.
.PARAMETER MapData
  The map data package to bundle; default: the newest out\acevo-mapdata-*.zip.
#>
param([switch]$SkipBuild, [string]$MapData = "")
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot

$ver = ([xml](Get-Content src\AcEvoGps.App\AcEvoGps.App.csproj -Raw)).Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1
if (-not $ver) { throw "No <Version> in src\AcEvoGps.App\AcEvoGps.App.csproj" }

if (-not $MapData) {
    $pkg = Get-ChildItem out\acevo-mapdata-*.zip -ErrorAction SilentlyContinue | Sort-Object LastWriteTime -Descending | Select-Object -First 1
    if (-not $pkg) { throw "No map data package in out\ - build one with the map tool first" }
    $MapData = $pkg.FullName
}
$MapData = (Resolve-Path $MapData).Path

if (-not $SkipBuild) { & .\build.ps1 }
if (-not (Test-Path publish\AcEvoGps.exe)) { throw "publish\AcEvoGps.exe is missing - run build.ps1" }

$iscc = @("$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe", "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe", "$env:ProgramFiles\Inno Setup 6\ISCC.exe") |
    Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $iscc) { throw "Inno Setup 6 (ISCC.exe) is not installed" }

& $iscc /Q "/DAppVer=$ver" "/DMapData=$MapData" installer\AcEvoGps.iss
if ($LASTEXITCODE -ne 0) { throw "ISCC failed" }
$out = Get-Item "installer\Output\AcEvoGpsSetup-$ver.exe"
Write-Host ("{0}  {1:N1} MB" -f $out.FullName, ($out.Length / 1MB))
