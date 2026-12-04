<#
.SYNOPSIS
    Android cihaz matrisi: her AVD'de birim + enstrumantasyon testlerini kosar ve
    demo ekran goruntusu alir.

.DESCRIPTION
    Sirayla emulator baslatir, animasyonlari kapatir, android/build.ps1 ile testleri
    calistirir, APK'yi kurup ekran goruntusu cikarir. Sonuc android/build/reports/
    matrix.md dosyasina yazilir.

.EXAMPLE
    powershell -ExecutionPolicy Bypass -File test\android-matrix.ps1
    powershell -ExecutionPolicy Bypass -File test\android-matrix.ps1 -Avds nest24,nest36
#>
[CmdletBinding()]
param(
    [string[]]$Avds = @('nest24', 'nest30', 'nest34', 'nest35', 'nesttab35', 'wyrm36'),
    [int]$BootTimeoutSec = 300,
    [string]$SdkDir = '',
    [switch]$SkipScreenshots
)

$ErrorActionPreference = 'Continue'
$Avds = @($Avds | ForEach-Object { $_ -split ',' } | Where-Object { $_.Trim().Length -gt 0 })
$root = Split-Path -Parent $PSScriptRoot
$android = Join-Path $root 'android'
$distApk = Join-Path $root 'dist\android\NestOfNET-Mobile-1.0.0-debug.apk'

if (-not $SdkDir) {
    if ($env:ANDROID_HOME) { $SdkDir = $env:ANDROID_HOME }
    elseif (Test-Path 'C:\Android\Sdk\platforms') { $SdkDir = 'C:\Android\Sdk' }
}
if (-not $SdkDir) { throw 'Android SDK bulunamadi' }
$adb = Join-Path $SdkDir 'platform-tools\adb.exe'
$emulator = Join-Path $SdkDir 'emulator\emulator.exe'
$env:ANDROID_HOME = $SdkDir
$env:ANDROID_SDK_ROOT = $SdkDir

if (-not (Test-Path $distApk)) { throw 'APK yok; once android\build.ps1 calistirin' }
$shots = Join-Path $root 'docs\android'
New-Item -ItemType Directory -Path $shots -Force | Out-Null
$reportDir = Join-Path $android 'build\reports'
New-Item -ItemType Directory -Path $reportDir -Force | Out-Null
$report = New-Object System.Collections.Generic.List[string]

function Stop-Emulators {
    & $adb devices 2>$null | Select-String 'emulator-' | ForEach-Object {
        $serial = ($_.Line -split '\s+')[0]
        & $adb -s $serial emu kill 2>$null | Out-Null
    }
    Start-Sleep -Seconds 2
    Get-Process emulator -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
    Start-Sleep -Seconds 2
}

function Wait-Boot {
    param([int]$TimeoutSec)
    $deadline = (Get-Date).AddSeconds($TimeoutSec)
    while ((Get-Date) -lt $deadline) {
        $state = (& $adb shell getprop sys.boot_completed 2>$null | Out-String).Trim()
        if ($state -eq '1') { return $true }
        Start-Sleep -Seconds 2
    }
    return $false
}

foreach ($avd in $Avds) {
    Write-Host ''
    Write-Host ("=== " + $avd) -ForegroundColor Cyan
    Stop-Emulators
    $log = Join-Path $env:TEMP ("emu-" + $avd + ".log")
    $err = Join-Path $env:TEMP ("emu-" + $avd + ".err")
    $process = Start-Process -FilePath $emulator -ArgumentList @(
        '-avd', $avd, '-no-window', '-no-audio', '-no-boot-anim',
        '-gpu', 'swiftshader_indirect', '-no-snapshot', '-port', '5554',
        '-wipe-data'
    ) -RedirectStandardOutput $log -RedirectStandardError $err -PassThru

    $booted = Wait-Boot -TimeoutSec $BootTimeoutSec
    if (-not $booted) {
        Write-Host ("  BASARISIZ: " + $avd + " acilmadi") -ForegroundColor Red
        $report.Add(('| ' + $avd + ' | ACILMADI | - | - |'))
        Stop-Emulators
        continue
    }

    & $adb shell input keyevent 82 2>$null | Out-Null
    & $adb shell settings put global window_animation_scale 0 | Out-Null
    & $adb shell settings put global transition_animation_scale 0 | Out-Null
    & $adb shell settings put global animator_duration_scale 0 | Out-Null
    Start-Sleep -Seconds 2

    $sdkLine = (& $adb shell getprop ro.build.version.sdk | Out-String).Trim()
    $model = (& $adb shell getprop ro.product.model | Out-String).Trim()

    Write-Host '  birim + enstrumantasyon testleri'
    Push-Location $android
    $resultDir = Join-Path $android 'app\build\outputs\androidTest-results\connected\debug'
    if (Test-Path $resultDir) { Get-ChildItem $resultDir -Filter '*.xml' -ErrorAction SilentlyContinue | Remove-Item -Force -ErrorAction SilentlyContinue }
    $testLog = Join-Path $env:TEMP ("at-" + $avd + ".log")
    $testOk = $true
    try {
        & (Join-Path $android 'gradlew.bat') ':app:testDebugUnitTest' ':app:connectedDebugAndroidTest' '--console=plain' *> $testLog
        $testOk = ($LASTEXITCODE -eq 0)
    }
    catch { $testOk = $false }
    finally { Pop-Location }

    $passed = 0
    $failed = 0
    $resultXml = Get-ChildItem (Join-Path $android 'app\build\outputs\androidTest-results\connected\debug') -Filter '*.xml' -ErrorAction SilentlyContinue | Select-Object -First 1
    if ($resultXml) {
        try {
            [xml]$doc = Get-Content $resultXml.FullName
            $passed = [int]$doc.testsuite.tests - [int]$doc.testsuite.failures - [int]$doc.testsuite.errors
            $failed = [int]$doc.testsuite.failures + [int]$doc.testsuite.errors
        } catch { }
    }

    $shotName = 'demo-' + ($avd -replace '[^a-zA-Z0-9]', '-') + '.png'
    if (-not $SkipScreenshots) {
        & $adb install -r $distApk 2>$null | Out-Null
        & $adb shell am force-stop com.nestofnet.mobile.debug | Out-Null
        & $adb shell am start -n com.nestofnet.mobile.debug/com.nestofnet.mobile.MainActivity --ez demo true --es page dashboard | Out-Null
        Start-Sleep -Seconds 4
        & $adb shell screencap -p /sdcard/nest-shot.png | Out-Null
        & $adb pull /sdcard/nest-shot.png (Join-Path $shots $shotName) | Out-Null
        & $adb shell rm /sdcard/nest-shot.png | Out-Null
    }

    $status = if ($testOk -and $failed -eq 0) { 'GECTI' } else { 'KALDI' }
    $color = if ($status -eq 'GECTI') { 'Green' } else { 'Red' }
    Write-Host ("  " + $status + " | API " + $sdkLine + " | " + $model + " | " + $passed + "/" + ($passed + $failed)) -ForegroundColor $color
    $report.Add(('| ' + $avd + ' | API ' + $sdkLine + ' | ' + $model + ' | ' + $passed + '/' + ($passed + $failed) + ' | ' + $status + ' | ' + $shotName + ' |'))

    Stop-Emulators
}

$out = @(
    '# Android cihaz matrisi',
    '',
    '| AVD | API | Model | Test | Sonuc | Ekran goruntusu |',
    '|---|---:|---|---:|---|---|'
) + $report
$out | Set-Content -LiteralPath (Join-Path $reportDir 'matrix.md') -Encoding UTF8
$docsDir = Join-Path $root 'docs\android'
if (Test-Path $docsDir) { $out | Set-Content -LiteralPath (Join-Path $docsDir 'matrix.md') -Encoding UTF8 }
Write-Host ''
Write-Host ('Rapor: ' + (Join-Path $reportDir 'matrix.md'))
