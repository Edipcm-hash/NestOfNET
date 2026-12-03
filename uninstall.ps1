#Requires -RunAsAdministrator
<#
    NestOfNET v2 uninstaller. Stops the service and removes all NestOfNET data.
    WarpCord and NetCord are retired; only NestOfNET remains.
#>
[CmdletBinding()]
param(
    [switch]$KeepData
)

$ErrorActionPreference = 'Stop'
$engine = Join-Path $PSScriptRoot 'dist\NestOfNET.Engine.exe'
if (-not (Test-Path -LiteralPath $engine)) {
    $engine = 'C:\ProgramData\NestOfNET\NestOfNET.Engine.exe'
}
if (-not (Test-Path -LiteralPath $engine)) { throw 'NestOfNET.Engine.exe bulunamadı.' }

Write-Host 'NestOfNET kaldırılıyor...' -ForegroundColor Cyan
& $engine --leak-disarm | Out-Null
if ($KeepData) {
    & $engine --uninstall-service
    Write-Host 'Servis kaldırıldı; veri klasörü korundu.' -ForegroundColor Yellow
} else {
    & $engine --uninstall --yes
}
if ($LASTEXITCODE -ne 0 -and $LASTEXITCODE -ne 3) { throw "Kaldırma başarısız (çıkış $LASTEXITCODE)" }

$startMenu = Join-Path $env:ProgramData 'Microsoft\Windows\Start Menu\Programs\NestOfNET'
if (Test-Path -LiteralPath $startMenu) { Remove-Item -LiteralPath $startMenu -Recurse -Force }
Write-Host 'NestOfNET kaldırıldı. Tek uygulama NestOfNET.' -ForegroundColor Green
