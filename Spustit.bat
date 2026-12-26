@echo off
cd /d "%~dp0"
if not exist KamiScanner.exe call sestavit.bat
if not exist KamiScanner.exe (
  pause
  exit /b 1
)
start "" KamiScanner.exe
