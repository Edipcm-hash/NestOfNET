@echo off
setlocal
cd /d "%~dp0"
if exist "dist\NestOfNET.exe" (
    start "" "dist\NestOfNET.exe"
    exit /b 0
)
echo NestOfNET.exe bulunamadi. Once: powershell -ExecutionPolicy Bypass -File build.ps1
pause
