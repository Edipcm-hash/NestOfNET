@echo off
setlocal
cd /d "%~dp0"
"dist\NestOfNET.Engine.exe" --detect %*
pause
