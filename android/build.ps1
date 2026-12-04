<#
.SYNOPSIS
    NestOfNET Mobile (Android) derleme betiği.

.DESCRIPTION
    Gradle wrapper ile APK üretir ve dist\android altına kopyalar. Windows tarafındaki
    build.ps1'den bağımsızdır; Android SDK ve JDK 17+ gerekir.

.EXAMPLE
    powershell -ExecutionPolicy Bypass -File android\build.ps1
    powershell -ExecutionPolicy Bypass -File android\build.ps1 -Release
    powershell -ExecutionPolicy Bypass -File android\build.ps1 -Test
    powershell -ExecutionPolicy Bypass -File android\build.ps1 -Install
#>
[CmdletBinding()]
param(
    [switch]$Release,
    [switch]$Install,
    [switch]$Test,
    [string]$Device = '',
    [string]$SdkDir = ''
)

$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$repo = Split-Path -Parent $root
$dist = Join-Path $repo 'dist\android'

function Find-Java {
    if ($env:JAVA_HOME -and (Test-Path (Join-Path $env:JAVA_HOME 'bin\java.exe'))) { return $env:JAVA_HOME }
    $candidates = @(
        'C:\Program Files\Microsoft\jdk-21.0.13.102-hotspot',
        'C:\Program Files\Microsoft\jdk-17.0.13.7-hotspot',
        'C:\Program Files\Java\jdk-17',
        'C:\Program Files\Android\Android Studio\jbr'
    )
    foreach ($path in $candidates) {
        if (Test-Path (Join-Path $path 'bin\java.exe')) { return $path }
    }
    throw 'JDK 17+ bulunamadi. JAVA_HOME ayarlayin.'
}

if (-not $SdkDir) {
    if ($env:ANDROID_HOME) { $SdkDir = $env:ANDROID_HOME }
    elseif ($env:ANDROID_SDK_ROOT) { $SdkDir = $env:ANDROID_SDK_ROOT }
    elseif (Test-Path 'C:\Android\Sdk\platforms') { $SdkDir = 'C:\Android\Sdk' }
}
if (-not $SdkDir -or -not (Test-Path (Join-Path $SdkDir 'platforms'))) {
    throw 'Android SDK bulunamadi. -SdkDir veya ANDROID_HOME verin.'
}

$env:JAVA_HOME = Find-Java
$env:ANDROID_HOME = $SdkDir
$env:ANDROID_SDK_ROOT = $SdkDir

$localProps = Join-Path $root 'local.properties'
$escaped = $SdkDir.Replace('\', '\\').Replace(':', '\:')
Set-Content -LiteralPath $localProps -Value ('sdk.dir=' + $escaped) -Encoding ASCII

if (-not (Test-Path $dist)) { New-Item -ItemType Directory -Path $dist -Force | Out-Null }

function Invoke-Gradle {
    param([string[]]$Arguments)
    Push-Location $root
    try {
        & (Join-Path $root 'gradlew.bat') @Arguments '--console=plain'
        if ($LASTEXITCODE -ne 0) { throw ('gradle basarisiz: ' + ($Arguments -join ' ')) }
    }
    finally {
        Pop-Location
    }
}

Write-Host 'NestOfNET Mobile derleniyor'
Invoke-Gradle @(':app:assembleDebug')
Copy-Item -LiteralPath (Join-Path $root 'app\build\outputs\apk\debug\app-debug.apk') `
    -Destination (Join-Path $dist 'NestOfNET-Mobile-1.0.0-debug.apk') -Force
Write-Host ('Hazir: ' + (Join-Path $dist 'NestOfNET-Mobile-1.0.0-debug.apk'))

if ($Release) {
    Invoke-Gradle @(':app:assembleRelease')
    Copy-Item -LiteralPath (Join-Path $root 'app\build\outputs\apk\release\app-release.apk') `
        -Destination (Join-Path $dist 'NestOfNET-Mobile-1.0.0.apk') -Force
    Write-Host ('Hazir: ' + (Join-Path $dist 'NestOfNET-Mobile-1.0.0.apk'))
}

if ($Test) {
    Write-Host 'Birim testleri'
    Invoke-Gradle @(':app:testDebugUnitTest')
    Write-Host 'Enstrumantasyon testleri (bagli cihaz/emulator)'
    Invoke-Gradle @(':app:connectedDebugAndroidTest')
}

if ($Install) {
    $apk = Join-Path $dist $(if ($Release) { 'NestOfNET-Mobile-1.0.0.apk' } else { 'NestOfNET-Mobile-1.0.0-debug.apk' })
    $adb = Join-Path $SdkDir 'platform-tools\adb.exe'
    if ($Device) { & $adb -s $Device install -r $apk } else { & $adb install -r $apk }
    if ($LASTEXITCODE -ne 0) { throw 'APK kurulamadi' }
    Write-Host 'APK kuruldu'
}
