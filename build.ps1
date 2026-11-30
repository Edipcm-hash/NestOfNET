<#
.SYNOPSIS
    Builds NestOfNET: dist\NestOfNET.Engine.exe (NestCore) and
    dist\NestOfNET.exe (WPF GUI, with the engine embedded as a fallback).

.DESCRIPTION
    Uses the C# compiler that ships with .NET Framework 4.x, exactly like the
    earlier WarpCord/NetCord projects. No .NET SDK, no NuGet, no MSBuild.
    Cable Engine is compiled from cable-engine/src into dist\cable.exe and embedded
    in NestOfNET.Engine.exe, so a lone GUI exe can extract both binaries.

.EXAMPLE
    powershell -ExecutionPolicy Bypass -File nestofnet\build.ps1
    powershell -ExecutionPolicy Bypass -File nestofnet\build.ps1 -Smoke
    powershell -ExecutionPolicy Bypass -File nestofnet\build.ps1 -Render docs
#>
[CmdletBinding()]
param(
    [switch]$Smoke,
    [switch]$Clean,
    [switch]$Selftest,
    [string]$Render = '',
    [string]$Certificate = '',
    [string]$PfxPassword = '',
    [string]$TimestampUrl = 'http://timestamp.digicert.com'
)

$ErrorActionPreference = 'Stop'
$root   = $PSScriptRoot
$engine = Join-Path $root 'engine\src'
$cable  = Join-Path $root 'cable-engine\src'
$gui    = Join-Path $root 'gui\src'
$assets = Join-Path $root 'assets'
$dist   = Join-Path $root 'dist'
$engineExe = Join-Path $dist 'NestOfNET.Engine.exe'
$guiExe    = Join-Path $dist 'NestOfNET.exe'
$cableExe  = Join-Path $dist 'cable.exe'
$wintunDll = Join-Path $assets 'wintun.dll'

if ($Clean -and (Test-Path -LiteralPath $dist)) {
    Remove-Item -LiteralPath $dist -Recurse -Force -ErrorAction SilentlyContinue
}
New-Item -ItemType Directory -Path $dist -Force | Out-Null

$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $csc)) {
    throw "C# derleyicisi bulunamadi: $csc"
}
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'

function Get-AssemblyPath {
    param([string]$Name)
    $roots = @(
        (Join-Path $env:WINDIR 'Microsoft.NET\assembly\GAC_64'),
        (Join-Path $env:WINDIR 'Microsoft.NET\assembly\GAC_MSIL'),
        (Join-Path $env:WINDIR 'Microsoft.NET\assembly\GAC_32')
    )
    foreach ($rootDir in $roots) {
        $candidate = Join-Path $rootDir $Name
        if (-not (Test-Path -LiteralPath $candidate)) { continue }
        $dll = Get-ChildItem -LiteralPath $candidate -Recurse -Filter "$Name.dll" -ErrorAction SilentlyContinue |
            Select-Object -First 1
        if ($dll) { return $dll.FullName }
    }
    $local = Join-Path $framework "$Name.dll"
    if (Test-Path -LiteralPath $local) { return $local }
    throw "Assembly bulunamadi: $Name"
}

$baseRefs = @(
    (Join-Path $framework 'System.dll'),
    (Join-Path $framework 'System.Core.dll'),
    (Join-Path $framework 'System.Drawing.dll'),
    (Join-Path $framework 'System.Windows.Forms.dll'),
    (Join-Path $framework 'System.Net.Http.dll'),
    (Join-Path $framework 'System.IO.Compression.dll'),
    (Join-Path $framework 'System.IO.Compression.FileSystem.dll'),
    (Join-Path $framework 'System.Numerics.dll'),
    (Join-Path $framework 'System.ServiceProcess.dll')
) | ForEach-Object { "/r:$_" }

# ----------------------------------------------------------- cable engine ---
$cableSources = Get-ChildItem -LiteralPath $cable -Recurse -Filter '*.cs' | Sort-Object FullName | ForEach-Object { $_.FullName }
if ($cableSources.Count -eq 0) { throw "Cable Engine kaynagi yok: $cable" }
Write-Host "Cable Engine derleniyor: $($cableSources.Count) dosya"
& $csc /nologo /noconfig /target:exe /platform:anycpu /optimize+ /warn:4 /codepage:65001 `
    "/out:$cableExe" @baseRefs @cableSources
if ($LASTEXITCODE -ne 0) { throw "Cable Engine derlemesi basarisiz (csc $LASTEXITCODE)" }
Write-Host ("Hazir: {0} ({1} KB)" -f $cableExe, [math]::Round((Get-Item -LiteralPath $cableExe).Length / 1KB))

# ---------------------------------------------------------------- engine ----
$engineSources = Get-ChildItem -LiteralPath $engine -Filter '*.cs' | Sort-Object Name | ForEach-Object { $_.FullName }
if ($engineSources.Count -eq 0) { throw "Motor kaynagi yok: $engine" }

$engineResources = @(
    "/resource:$cableExe,NestOfNET.CablePayload.exe",
    "/resource:$wintunDll,NestOfNET.WintunPayload.dll"
)

Write-Host "NestCore derleniyor: $($engineSources.Count) dosya"
& $csc /nologo /noconfig /target:exe /platform:anycpu /optimize+ /warn:2 /codepage:65001 `
    "/out:$engineExe" `
    "/win32icon:$(Join-Path $assets 'nest.ico')" `
    "/win32manifest:$(Join-Path $root 'app.manifest')" `
    @baseRefs @engineResources @engineSources
if ($LASTEXITCODE -ne 0) { throw "Motor derlemesi basarisiz (csc $LASTEXITCODE)" }
Write-Host ("Hazir: {0} ({1} KB)" -f $engineExe, [math]::Round((Get-Item -LiteralPath $engineExe).Length / 1KB))

if ($Selftest) {
    Write-Host 'Cable Engine selftest:'
    & $cableExe --selftest
    if ($LASTEXITCODE -ne 0) { throw "Cable Engine selftest basarisiz" }
    & $engineExe --selftest
    if ($LASTEXITCODE -ne 0) { throw "Motor selftest basarisiz" }
}

# ------------------------------------------------------------------- GUI ----
$wpfRefs = @(
    (Get-AssemblyPath 'PresentationFramework'),
    (Get-AssemblyPath 'PresentationCore'),
    (Get-AssemblyPath 'WindowsBase'),
    (Get-AssemblyPath 'System.Xaml'),
    (Get-AssemblyPath 'System.Web.Extensions')
) | ForEach-Object { "/r:$_" }

$resources = @(
    "/resource:$(Join-Path $assets 'nest-256.png'),NestOfNET.Assets.nest-256.png",
    "/resource:$(Join-Path $assets 'nest-64.png'),NestOfNET.Assets.nest-64.png",
    "/resource:$(Join-Path $assets 'nest-32.png'),NestOfNET.Assets.nest-32.png",
    "/resource:$(Join-Path $assets 'nest.ico'),NestOfNET.Assets.nest.ico",
    "/resource:$(Join-Path $gui 'Theme.xaml'),NestOfNET.Theme.xaml",
    "/resource:$(Join-Path $gui 'MainWindow.xaml'),NestOfNET.MainWindow.xaml",
    "/resource:$engineExe,NestOfNET.EnginePayload.exe"
)

$guiSources = @()
$guiSources += Get-ChildItem -LiteralPath $gui -Filter '*.cs' | Sort-Object Name | ForEach-Object { $_.FullName }
$guiSources += (Join-Path $engine 'Json.cs')   # shared ordered-JSON model
if ($guiSources.Count -eq 0) { throw "Arayuz kaynagi yok: $gui" }

Write-Host "Arayuz derleniyor: $($guiSources.Count) dosya"
& $csc /nologo /noconfig /target:winexe /platform:anycpu /optimize+ /warn:2 /codepage:65001 `
    "/out:$guiExe" `
    "/win32icon:$(Join-Path $assets 'nest.ico')" `
    "/win32manifest:$(Join-Path $root 'app.manifest')" `
    @baseRefs @wpfRefs @resources @guiSources
if ($LASTEXITCODE -ne 0) { throw "Arayuz derlemesi basarisiz (csc $LASTEXITCODE)" }
Write-Host ("Hazir: {0} ({1} KB)" -f $guiExe, [math]::Round((Get-Item -LiteralPath $guiExe).Length / 1KB))

Copy-Item -LiteralPath (Join-Path $assets 'nest.ico') -Destination (Join-Path $dist 'NestOfNET.ico') -Force
Copy-Item -LiteralPath (Join-Path $assets 'nest-256.png') -Destination (Join-Path $dist 'NestOfNET.png') -Force
Copy-Item -LiteralPath $wintunDll -Destination (Join-Path $dist 'wintun.dll') -Force

# --------------------------------------------------------------- signing ----
function Invoke-Sign {
    param([string]$Path)
    if (-not $Certificate) { return }
    $signTool = Get-Command 'signtool.exe' -ErrorAction SilentlyContinue | Select-Object -First 1
    if (-not $signTool) {
        $kits = Join-Path ${env:ProgramFiles(x86)} 'Windows Kits\10\bin'
        if (Test-Path -LiteralPath $kits) {
            $signTool = Get-ChildItem -LiteralPath $kits -Recurse -Filter 'signtool.exe' -ErrorAction SilentlyContinue |
                Where-Object { $_.FullName -match '\\x64\\' } | Sort-Object FullName -Descending | Select-Object -First 1
        }
    }
    if (-not $signTool) { throw "signtool.exe bulunamadi" }
    $arguments = @('sign', '/fd', 'SHA256', '/td', 'SHA256', '/tr', $TimestampUrl)
    if ($Certificate -like '*.pfx') {
        $arguments += @('/f', $Certificate)
        if ($PfxPassword) { $arguments += @('/p', $PfxPassword) }
    } else {
        $arguments += @('/sha1', $Certificate)
    }
    $arguments += $Path
    & $signTool.FullName @arguments
    if ($LASTEXITCODE -ne 0) { throw "Imzalama basarisiz: $Path" }
}
Invoke-Sign -Path $engineExe
Invoke-Sign -Path $guiExe

# ---------------------------------------------------------------- checks ----
if ($Smoke) {
    Write-Host ''
    Write-Host 'Cable Engine selftest:'
    & $cableExe --selftest
    if ($LASTEXITCODE -ne 0) { throw "Cable Engine selftest basarisiz" }
    Write-Host 'motor selftest:'
    & $engineExe --selftest
    if ($LASTEXITCODE -ne 0) { throw "Motor selftest basarisiz" }
    Write-Host 'arayuz duman testi:'
    $run = Start-Process -FilePath $guiExe -ArgumentList '--smoke' -NoNewWindow -Wait -PassThru
    Write-Host "duman cikis kodu: $($run.ExitCode)"
    if ($run.ExitCode -ne 0) { throw "Arayuz duman testi basarisiz" }
}

if ($Render) {
    $target = if ([System.IO.Path]::IsPathRooted($Render)) { $Render } else { Join-Path $root $Render }
    New-Item -ItemType Directory -Path $target -Force | Out-Null
    foreach ($page in @('dashboard', 'scope', 'network', 'logs', 'settings', 'about')) {
        $png = Join-Path $target ("ui-$page.png")
        $run = Start-Process -FilePath $guiExe -ArgumentList @('--render', $png, '--page', $page, '--state', 'healthy', '--demo', '--size', '1280x820') -NoNewWindow -Wait -PassThru
        if ($run.ExitCode -ne 0) { throw "Render basarisiz: $page ($($run.ExitCode))" }
        Write-Host "render: $png"
    }
}

