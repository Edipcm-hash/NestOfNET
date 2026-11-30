#Requires -RunAsAdministrator
<#
    NestOfNET v2 installer.
    Copies nothing by hand: the engine installs itself into C:\ProgramData\NestOfNET,
    registers the Windows service (SCM recovery) and extracts Cable Engine/wintun.

    Usage:  powershell -ExecutionPolicy Bypass -File install.ps1 [-NoStart]
#>
[CmdletBinding()]
param(
    [switch]$NoStart
)

$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$engine = Join-Path $root 'dist\NestOfNET.Engine.exe'
$gui = Join-Path $root 'dist\NestOfNET.exe'
foreach ($file in @($engine, $gui, (Join-Path $root 'dist\cable.exe'), (Join-Path $root 'dist\wintun.dll'))) {
    if (-not (Test-Path -LiteralPath $file)) { throw "Eksik dosya: $file (önce build.ps1 çalıştırın)" }
}

Write-Host 'NestOfNET servisi kuruluyor...' -ForegroundColor Cyan
& $engine --install-service
if ($LASTEXITCODE -ne 0) { throw "Servis kurulumu başarısız (çıkış $LASTEXITCODE)" }

$startMenu = Join-Path $env:ProgramData 'Microsoft\Windows\Start Menu\Programs\NestOfNET'
New-Item -ItemType Directory -Path $startMenu -Force | Out-Null
$shell = New-Object -ComObject WScript.Shell
$shortcut = $shell.CreateShortcut((Join-Path $startMenu 'NestOfNET.lnk'))
$shortcut.TargetPath = $gui
$shortcut.WorkingDirectory = (Join-Path $root 'dist')
$shortcut.IconLocation = (Join-Path $root 'dist\NestOfNET.ico')
$shortcut.Description = 'NestOfNET — split tunnel'
$shortcut.Save()
Write-Host 'Başlat menüsü kısayolu eklendi.' -ForegroundColor Green

if (-not $NoStart) {
    Start-Process -FilePath $gui -WorkingDirectory (Join-Path $root 'dist')
}
Write-Host 'Hazır. Arayüzden Bağlan düğmesine basın.' -ForegroundColor Green
