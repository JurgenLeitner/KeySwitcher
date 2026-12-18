# Builds a single small KeySwitcher.exe into .\publish (needs the .NET 10 Desktop Runtime on the target PC).
# Use -SelfContained to bundle the runtime instead (exe grows to ~70 MB but runs anywhere).
# Signs the exe if a code-signing certificate exists (run tools\new-signing-cert.ps1 once). -NoSign skips it.
param([switch]$SelfContained, [switch]$NoSign)

$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot

$sc = if ($SelfContained) { 'true' } else { 'false' }
dotnet publish KeySwitcher.csproj -c Release -r win-x64 --self-contained $sc `
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=none `
    -o publish
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

$hasCert = Get-ChildItem Cert:\CurrentUser\My -CodeSigningCert |
    Where-Object { $_.Subject -eq 'CN=Jurgen Leitner' -and $_.NotAfter -gt (Get-Date) -and $_.HasPrivateKey }
if ($NoSign) { Write-Host 'Skipping signing (-NoSign).' }
elseif ($hasCert) { & "$PSScriptRoot\tools\sign.ps1" -File "$PSScriptRoot\publish\KeySwitcher.exe" }
else { Write-Warning 'No signing certificate found: building unsigned. Run tools\new-signing-cert.ps1 to create one.' }

Get-Item publish\KeySwitcher.exe | Select-Object Name, @{n='SizeKB';e={[math]::Round($_.Length/1KB)}}
