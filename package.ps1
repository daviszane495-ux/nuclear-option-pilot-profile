# Builds Release and zips it in the layout players extract into the game folder.
param([string]$GameDir = "")
$ErrorActionPreference = "Stop"
Set-Location $PSScriptRoot
$args = @("build", "-c", "Release", "-nologo")
if ($GameDir) { $args += "-p:GameDir=$GameDir" }
dotnet @args
if ($LASTEXITCODE -ne 0) { throw "build failed" }
$ver = ([xml](Get-Content PilotProfile.csproj)).Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1
$stage = Join-Path "dist" "stage"
Remove-Item $stage -Recurse -Force -ErrorAction SilentlyContinue
$dest = New-Item -ItemType Directory -Force (Join-Path $stage "BepInEx/plugins/PilotProfile")
Copy-Item "bin/Release/netstandard2.1/PilotProfile.dll", "README.md", "LICENSE", "CHANGELOG.md" $dest
$zip = Join-Path "dist" "PilotProfile-$ver.zip"
Remove-Item $zip -ErrorAction SilentlyContinue
# tar.exe (built into Windows 10+) writes forward-slash paths; Compress-Archive on PS 5 does not.
tar.exe -a -cf $zip -C $stage BepInEx
if ($LASTEXITCODE -ne 0) { throw "zip failed" }
Remove-Item $stage -Recurse -Force
Write-Host "Packaged $zip"

# Flat zip for NOMM (Nuclear Option Mod Manager): it unpacks each mod into BepInEx/plugins/<id>/ itself,
# so the files sit at the top of the archive. Same name every release (NOMNOM releaseAssetName).
$flat = Join-Path "dist" "flat"
Remove-Item $flat -Recurse -Force -ErrorAction SilentlyContinue
New-Item -ItemType Directory -Force $flat | Out-Null
Copy-Item "bin/Release/netstandard2.1/PilotProfile.dll", "README.md", "LICENSE", "CHANGELOG.md" $flat
$nomm = Join-Path "dist" "PilotProfile.zip"
Remove-Item $nomm -ErrorAction SilentlyContinue
tar.exe -a -cf $nomm -C $flat PilotProfile.dll README.md LICENSE CHANGELOG.md
if ($LASTEXITCODE -ne 0) { throw "NOMM zip failed" }
Remove-Item $flat -Recurse -Force
Write-Host "Packaged $nomm (for NOMM)"
