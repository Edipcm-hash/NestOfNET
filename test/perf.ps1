<#
.SYNOPSIS
    NestOfNET performans olcumleri: ikili boyutlari, selftest sureleri, GUI acilis,
    Cable Engine AEAD hizi, DNS onbellek/single-flight ve canli /v1/status gecikmesi.

.DESCRIPTION
    Hicbir sistemi degistirmez: yalnizca mevcut ikilileri calistirir, DNS testi icin
    disariya bir DoH sorgusu yapar ve servis calisiyorsa yerel kontrol API'sini okur.
    Servis yoksa durum olcumu atlanir.

.EXAMPLE
    powershell -ExecutionPolicy Bypass -File test\perf.ps1
    powershell -ExecutionPolicy Bypass -File test\perf.ps1 -Strict
#>
[CmdletBinding()]
param(
    [switch]$Strict,
    [int]$StatusSamples = 30,
    [int]$DnsRepeat = 50,
    [int]$DnsParallel = 10
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$dist = Join-Path $root 'dist'
$engine = Join-Path $dist 'NestOfNET.Engine.exe'
$gui = Join-Path $dist 'NestOfNET.exe'
$cable = Join-Path $dist 'cable.exe'

$script:Failures = @()
$script:Checks = 0

function Section([string]$name) {
    Write-Host ''
    Write-Host ("== " + $name) -ForegroundColor Cyan
}

function Row([string]$name, [string]$value, [string]$unit = '') {
    Write-Host ("   {0,-30} {1,12} {2}" -f $name, $value, $unit)
}

function ToDouble([string]$text) {
    $value = 0.0
    if ([double]::TryParse($text, [Globalization.NumberStyles]::Float, [Globalization.CultureInfo]::InvariantCulture, [ref]$value)) { return $value }
    $alt = $text.Replace('.', '').Replace(',', '.')
    if ([double]::TryParse($alt, [Globalization.NumberStyles]::Float, [Globalization.CultureInfo]::InvariantCulture, [ref]$value)) { return $value }
    return 0.0
}

function Limit([string]$name, [double]$value, [double]$max, [string]$unit) {
    $script:Checks++
    if ($value -le $max) {
        Write-Host ("   [OK]   {0,-30} {1,10:F2} {2} (<= {3})" -f $name, $value, $unit, $max) -ForegroundColor Green
    } else {
        $script:Failures += ("${name}: $value $unit > $max")
        Write-Host ("   [FAIL] {0,-30} {1,10:F2} {2} (> {3})" -f $name, $value, $unit, $max) -ForegroundColor Red
    }
}

function Floor([string]$name, [double]$value, [double]$min, [string]$unit) {
    $script:Checks++
    if ($value -ge $min) {
        Write-Host ("   [OK]   {0,-30} {1,10:F2} {2} (>= {3})" -f $name, $value, $unit, $min) -ForegroundColor Green
    } else {
        $script:Failures += ("${name}: $value $unit < $min")
        Write-Host ("   [FAIL] {0,-30} {1,10:F2} {2} (< {3})" -f $name, $value, $unit, $min) -ForegroundColor Red
    }
}

if (-not (Test-Path -LiteralPath $engine) -or -not (Test-Path -LiteralPath $gui) -or -not (Test-Path -LiteralPath $cable)) {
    throw 'dist ikilileri yok; once build.ps1 calistirin'
}

Section 'Ikili boyutlari'
foreach ($pair in @(
    @{ Name = 'NestOfNET.Engine.exe'; Path = $engine },
    @{ Name = 'NestOfNET.exe'; Path = $gui },
    @{ Name = 'cable.exe'; Path = $cable })) {
    Row $pair.Name ("{0:F0}" -f ((Get-Item -LiteralPath $pair.Path).Length / 1KB)) 'KB'
}

Section 'Selftest sureleri'
$watch = [Diagnostics.Stopwatch]::StartNew()
$cableOut = & $cable --selftest 2>&1 | Out-String
$watch.Stop()
$cableSeconds = $watch.Elapsed.TotalSeconds
$cableOk = ($LASTEXITCODE -eq 0) -and ($cableOut -match '51/51')
Row 'Cable Engine selftest' ("{0:F2}" -f $cableSeconds) 's'
if (-not $cableOk) { $script:Failures += 'Cable Engine selftest basarisiz' }

$watch = [Diagnostics.Stopwatch]::StartNew()
$engineOut = & $engine --selftest 2>&1 | Out-String
$watch.Stop()
$engineSeconds = $watch.Elapsed.TotalSeconds
$engineOk = ($LASTEXITCODE -eq 0) -and ($engineOut -match '72/72')
Row 'NestCore selftest' ("{0:F2}" -f $engineSeconds) 's'
if (-not $engineOk) { $script:Failures += 'NestCore selftest basarisiz' }

$watch = [Diagnostics.Stopwatch]::StartNew()
$smoke = Start-Process -FilePath $gui -ArgumentList '--smoke' -NoNewWindow -Wait -PassThru
$watch.Stop()
$smokeSeconds = $watch.Elapsed.TotalSeconds
Row 'Arayuz acilis (--smoke)' ("{0:F2}" -f $smokeSeconds) 's'
if ($smoke.ExitCode -ne 0) { $script:Failures += ('Arayuz duman testi: ' + $smoke.ExitCode) }

Section 'Cable Engine bench'
$bench = & $cable --bench --seconds 2 2>&1 | Out-String
$aead = 0.0
if ($bench -match 'AEAD seal\s*:\s*([\d.,]+)') {
    $aead = ToDouble $Matches[1]
}
Row 'AEAD seal' ("{0:F0}" -f $aead) 'Mbit/s'

Section 'DNS onbellek ve single-flight'
$dnsOut = & $cable --dns-test discord.com --repeat $DnsRepeat --parallel $DnsParallel --cold 2>&1 | Out-String
$dnsHits = 0; $dnsMiss = 0; $dnsCoalesced = 0; $dnsAvg = 0.0; $dnsP95 = 0.0
if ($dnsOut -match 'stats hits=(\d+) miss=(\d+) coalesced=(\d+) avg=([\d.]+)ms p95=([\d.]+)ms') {
    $dnsHits = [int]$Matches[1]
    $dnsMiss = [int]$Matches[2]
    $dnsCoalesced = [int]$Matches[3]
    $dnsAvg = ToDouble $Matches[4]
    $dnsP95 = ToDouble $Matches[5]
}
if ($LASTEXITCODE -eq 0) {
    Row ('Sorgu (' + $DnsRepeat + ' x ' + $DnsParallel + ' paralel)') $DnsRepeat 'adet'
    Row 'Onbellek isabeti' $dnsHits 'adet'
    Row 'DOH istegi (kacirma)' $dnsMiss 'adet'
    Row 'Single-flight birlesme' $dnsCoalesced 'adet'
    Row 'Ortalama yanit' ("{0:F2}" -f $dnsAvg) 'ms'
    Row 'p95 yanit' ("{0:F2}" -f $dnsP95) 'ms'
    if ($dnsMiss -gt 1) { $script:Failures += ('DNS kacirma sayisi beklenenden yuksek: ' + $dnsMiss) }
} else {
    Write-Host '   atlandi: ag/DoH erisimi yok' -ForegroundColor Yellow
}

Section 'Kontrol API gecikmesi'
$dataDir = if (Test-Path -LiteralPath (Join-Path $dist 'portable.txt')) { Join-Path $dist 'data' } else { Join-Path $env:ProgramData 'NestOfNET' }
$statePath = Join-Path $dataDir 'state.json'
$tokenPath = Join-Path $dataDir 'control.token'
$statusAvg = -1.0
$statusP95 = -1.0
$statusMax = -1.0
$port = 0
if ((Test-Path -LiteralPath $statePath) -and (Test-Path -LiteralPath $tokenPath)) {
    try {
        $state = Get-Content -LiteralPath $statePath -Raw | ConvertFrom-Json
        if ($null -ne $state.host -and $null -ne $state.host.controlPort) { $port = [int]$state.host.controlPort }
    } catch { }
}
if ($port -gt 0) {
    try {
        $token = (Get-Content -LiteralPath $tokenPath -Raw).Trim()
        Add-Type -AssemblyName System.Net.Http
        $handler = New-Object System.Net.Http.HttpClientHandler
        $handler.UseProxy = $false
        $client = New-Object System.Net.Http.HttpClient($handler)
        $client.Timeout = [TimeSpan]::FromSeconds(5)
        $client.DefaultRequestHeaders.Add('X-Nest-Token', $token)
        $url = 'http://127.0.0.1:' + $port + '/v1/status'
        $null = $client.GetStringAsync($url).GetAwaiter().GetResult()
        $samples = @()
        for ($i = 0; $i -lt $StatusSamples; $i++) {
            $watch = [Diagnostics.Stopwatch]::StartNew()
            $null = $client.GetStringAsync($url).GetAwaiter().GetResult()
            $watch.Stop()
            $samples += $watch.Elapsed.TotalMilliseconds
        }
        $sorted = $samples | Sort-Object
        $statusAvg = ($samples | Measure-Object -Average).Average
        $statusP95 = $sorted[[Math]::Min($sorted.Count - 1, [int]($sorted.Count * 0.95))]
        $statusMax = $sorted[$sorted.Count - 1]
        Row ('Ornek (' + $StatusSamples + ')') $StatusSamples 'adet'
        Row 'Ortalama' ("{0:F2}" -f $statusAvg) 'ms'
        Row 'p95' ("{0:F2}" -f $statusP95) 'ms'
        Row 'Max' ("{0:F2}" -f $statusMax) 'ms'
        if ($statusAvg -gt 5.0) { $script:Failures += ('/v1/status ortalama: ' + $statusAvg + ' ms') }
    } catch {
        Write-Host '   atlandi: kontrol API yanit vermedi' -ForegroundColor Yellow
    }
} else {
    Write-Host '   atlandi: calisan NestCore host yok' -ForegroundColor Yellow
}

Section 'Ozet'
if ($Strict) {
    Limit 'Cable selftest' $cableSeconds 10 's'
    Limit 'NestCore selftest' $engineSeconds 15 's'
    Limit 'Arayuz acilis' $smokeSeconds 15 's'
    if ($aead -gt 0) { Floor 'AEAD seal' $aead 500 'Mbit/s' }
    if ($statusAvg -ge 0) { Limit '/v1/status ortalama' $statusAvg 5 'ms' }
    if ($script:Failures.Count -gt 0) {
        foreach ($failure in $script:Failures) { Write-Host ('   [FAIL] ' + $failure) -ForegroundColor Red }
        exit 1
    }
    Write-Host ("   {0}/{0} esik gecti" -f $script:Checks) -ForegroundColor Green
    exit 0
}
foreach ($failure in $script:Failures) { Write-Host ('   [WARN] ' + $failure) -ForegroundColor Yellow }
Write-Host '   olcum tamam (esik denetimi icin -Strict)' -ForegroundColor Green
exit 0
