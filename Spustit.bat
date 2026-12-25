@echo off
cd /d "%~dp0"
if not exist Kami-Scanner.exe call sestavit.bat
if not exist Kami-Scanner.exe (
  pause
  exit /b 1
)
start "" Kami-Scanner.exe
