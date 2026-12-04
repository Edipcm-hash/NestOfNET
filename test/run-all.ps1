<#
.SYNOPSIS
    NestOfNET contract tests. Runs on Windows PowerShell 5.1 or PowerShell 7.

.DESCRIPTION
    No live tunnel changes: the only engine actions used here are --selftest,
    --detect, --status, --diagnose and --connect --dry-run. cable.exe --selftest is
    purely offline (crypto, TCP state machine, wire format). Dry-run writes
    throw-away configs and runs the compatibility check, nothing else.

.EXAMPLE
    powershell -NoProfile -ExecutionPolicy Bypass -File nestofnet\test\run-all.ps1
#>
[CmdletBinding()]
param(
    [switch]$SkipBuild
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$dist = Join-Path $root 'dist'
$engine = Join-Path $dist 'NestOfNET.Engine.exe'
$gui = Join-Path $dist 'NestOfNET.exe'

$passed = 0
$failed = 0
$failures = @()

function Check {
    param([string]$Name, [bool]$Ok, [string]$Detail = '')
    if ($Ok) {
        $script:passed++
        Write-Host ("[ OK ] " + $Name) -ForegroundColor Green
    } else {
        $script:failed++
        $script:failures += ($Name + $(if ($Detail) { " ($Detail)" } else { '' }))
        Write-Host ("[FAIL] " + $Name + $(if ($Detail) { " -> $Detail" } else { '' })) -ForegroundColor Red
    }
}

function Run-Engine {
    param([string[]]$Arguments)
    $output = & $engine @Arguments 2>&1 | Out-String
    return @{ Code = $LASTEXITCODE; Output = $output }
}

if (-not $SkipBuild) {
    & powershell.exe -NoProfile -ExecutionPolicy Bypass -File (Join-Path $root 'build.ps1') | Out-Null
    if ($LASTEXITCODE -ne 0) { throw 'build.ps1 basarisiz' }
}

Check 'motor ikilisi var' (Test-Path -LiteralPath $engine)
Check 'arayuz ikilisi var' (Test-Path -LiteralPath $gui)
Check 'cable motoru var' (Test-Path -LiteralPath (Join-Path $dist 'cable.exe'))
Check 'wintun var' (Test-Path -LiteralPath (Join-Path $dist 'wintun.dll'))

$version = Run-Engine @('--version')
Check 'surum 2.0.0' ($version.Code -eq 0 -and $version.Output -match '2\.0\.0') $version.Output.Trim()

$service = Run-Engine @('--service-status', '--json')
$serviceJson = $null
try { $serviceJson = $service.Output | ConvertFrom-Json } catch { }
Check 'servis durumu JSON' ($service.Code -eq 0 -and $null -ne $serviceJson -and $null -ne $serviceJson.PSObject.Properties['installed']) $service.Output.Trim()

$leak = Run-Engine @('--leak-status', '--json')
$leakJson = $null
try { $leakJson = $leak.Output | ConvertFrom-Json } catch { }
Check 'kill switch durumu JSON' ($leak.Code -eq 0 -and $null -ne $leakJson -and $null -ne $leakJson.PSObject.Properties['armed']) $leak.Output.Trim()

$result = Run-Engine @('--selftest')
Check 'motor selftest 72/72' ($result.Code -eq 0 -and $result.Output -match '72/72') $result.Output.Trim()

$cableExe = Join-Path $dist 'cable.exe'
$cableResult = & $cableExe --selftest 2>&1 | Out-String
Check 'Cable Engine selftest 51/51' ($LASTEXITCODE -eq 0 -and $cableResult -match '51/51') $cableResult.Trim()

$outFile = Join-Path $env:TEMP ("nest-selftest-" + [guid]::NewGuid().ToString('N') + ".txt")
$errFile = $outFile + ".err"
$selftest = Start-Process -FilePath $gui -ArgumentList '--selftest' -NoNewWindow -Wait -PassThru `
    -RedirectStandardOutput $outFile -RedirectStandardError $errFile
$result = ''
if (Test-Path -LiteralPath $outFile) { $result = Get-Content -LiteralPath $outFile -Raw }
Check 'arayuz selftest 41/41' ($selftest.ExitCode -eq 0 -and $result -match '41/41') $result.Trim()

$run = Start-Process -FilePath $gui -ArgumentList '--smoke' -NoNewWindow -Wait -PassThru
Check 'arayuz duman testi' ($run.ExitCode -eq 0) ("cikis " + $run.ExitCode)

$result = Run-Engine @('--detect', '--json')
$detect = $null
try { $detect = $result.Output | ConvertFrom-Json } catch { }
Check 'tarayici JSON' ($result.Code -eq 0 -and $null -ne $detect -and $detect.ok -eq $true) $result.Output.Trim()
Check 'tarayici exe' ($null -ne $detect -and -not [string]::IsNullOrEmpty($detect.exe)) ''

$result = Run-Engine @('--status', '--json')
$status = $null
try { $status = $result.Output | ConvertFrom-Json } catch { }
Check 'durum JSON' ($null -ne $status -and $status.app -eq 'NestOfNET') $result.Output.Trim()
Check 'durum alanlari' ($null -ne $status -and $null -ne $status.PSObject.Properties['installed'] -and $null -ne $status.PSObject.Properties['running'] -and $null -ne $status.PSObject.Properties['scope']) ''

$result = Run-Engine @('--connect', '--mode', 'dpi', '--dry-run', '--json')
$dpi = $null
try { $dpi = $result.Output | ConvertFrom-Json } catch { }
Check 'DPI dry-run' ($result.Code -eq 0 -and $null -ne $dpi -and $dpi.ok -eq $true) $result.Output.Trim()
Check 'DPI config dosyasi' ($null -ne $dpi -and (Test-Path -LiteralPath $dpi.config)) ''
if ($null -ne $dpi -and (Test-Path -LiteralPath $dpi.config)) {
    $config = Get-Content -LiteralPath $dpi.config -Raw
    Check 'DPI TUN adi' ($config -match '"interface_name":\s*"NestOfNET"') ''
    Check 'DPI frag outbound' ($config -match '"tag":\s*"frag"') ''
    Check 'DPI hijack dns' ($config -match 'hijack-dns') ''
    Check 'DPI process scope' ($config -match '"process_name"') ''
    Check 'DPI diag inbound' ($config -match '"tag":\s*"diag-in"') ''
    Check 'DPI engine kapsam disi' (-not ($config -match 'NestOfNET\.Engine\.exe')) ''
}

$result = Run-Engine @('--connect', '--mode', 'warp', '--dry-run', '--json')
$warp = $null
try { $warp = $result.Output | ConvertFrom-Json } catch { }
Check 'WARP dry-run' ($result.Code -eq 0 -and $null -ne $warp -and $warp.ok -eq $true) $result.Output.Trim()
if ($null -ne $warp -and (Test-Path -LiteralPath $warp.config)) {
    $config = Get-Content -LiteralPath $warp.config -Raw
    Check 'WARP wireguard' ($config -match '"type":\s*"wireguard"') ''
    Check 'WARP engine kapsam ici' ($config -match 'NestOfNET\.Engine\.exe') ''
    Check 'WARP reserved sayisal' (-not ($config -match '"reserved":\s*\[\s*"')) ''
}

$files = Get-ChildItem -LiteralPath (Join-Path $root 'engine\src') -Filter '*.cs'
Check 'motor C# kaynaklari' ($files.Count -ge 15) ("" + $files.Count)
Check 'PowerShell motoru yok' ((Get-ChildItem -LiteralPath (Join-Path $root 'engine') -Filter '*.ps1' -Recurse -ErrorAction SilentlyContinue).Count -eq 0) ''

$docs = Join-Path $root 'docs'
foreach ($name in @('ui-dashboard.png', 'ui-scope.png', 'ui-network.png', 'ui-logs.png', 'ui-settings.png', 'ui-profiles.png')) {
    $path = Join-Path $docs $name
    Check ("ekran goruntusu " + $name) ((Test-Path -LiteralPath $path) -and ((Get-Item -LiteralPath $path).Length -gt 10000)) ''
}

Write-Host ''
Write-Host ("NestOfNET testleri: " + $passed + "/" + ($passed + $failed) + " gecti")
if ($failed -gt 0) {
    foreach ($failure in $failures) { Write-Host ("  [FAIL] " + $failure) -ForegroundColor Red }
    exit 1
}
exit 0
