@echo off
cd /d "%~dp0"
if not exist IP-Scanner.exe call sestavit.bat
if not exist IP-Scanner.exe (
  pause
  exit /b 1
)
start "" IP-Scanner.exe
