@echo off
rem Sestavi Kami-Scanner.exe prekladacem, ktery je soucasti Windows.
setlocal
cd /d "%~dp0"
set "NET=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319"
set "MD=%WINDIR%\System32\WinMetadata"
"%NET%\csc.exe" /nologo /codepage:65001 /target:winexe /platform:x64 /optimize+ /out:Kami-Scanner.exe ^
 /win32icon:src\ikona.ico /win32manifest:src\app.manifest /resource:data\oui.txt,oui.txt /resource:src\window.xaml,window.xaml ^
 /r:"%NET%\WPF\PresentationFramework.dll" /r:"%NET%\WPF\PresentationCore.dll" /r:"%NET%\WPF\WindowsBase.dll" /r:System.Xaml.dll ^
 /r:System.Management.dll /r:"%NET%\System.Runtime.dll" /r:"%NET%\System.Runtime.InteropServices.WindowsRuntime.dll" ^
 /r:"%NET%\System.Runtime.WindowsRuntime.dll" /r:"%MD%\Windows.Foundation.winmd" /r:"%MD%\Windows.Devices.winmd" /r:"%MD%\Windows.Storage.winmd" ^
 src\*.cs
if errorlevel 1 (
  echo Sestaveni se nezdarilo.
  exit /b 1
)
echo Hotovo: Kami-Scanner.exe
