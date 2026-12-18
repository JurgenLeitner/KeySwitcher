# Builds a single small KeySwitcher.exe into .\publish (needs the .NET 10 Desktop Runtime on the target PC).
# Use -SelfContained to bundle the runtime instead (exe grows to ~70 MB but runs anywhere).
param([switch]$SelfContained)

$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot

$sc = if ($SelfContained) { 'true' } else { 'false' }
dotnet publish KeySwitcher.csproj -c Release -r win-x64 --self-contained $sc `
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=none `
    -o publish
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

Get-Item publish\KeySwitcher.exe | Select-Object Name, @{n='SizeKB';e={[math]::Round($_.Length/1KB)}}
