@echo off
setlocal
cd /d "%~dp0"

set "CSC=C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
set "WPF=C:\Windows\Microsoft.NET\Framework64\v4.0.30319\WPF"
set "OUT=%~dp0dist\MacBootCampBattery"

if not exist "%CSC%" (
  echo [ERROR] Built-in .NET Framework 4.8 csc.exe not found.
  exit /b 1
)

if exist "%OUT%" rmdir /s /q "%OUT%"
mkdir "%OUT%"

echo [1/2] Compiling MacBootCampBattery.exe ...
"%CSC%" /nologo /target:winexe /platform:x64 /optimize+ /codepage:65001 /utf8output ^
  /win32manifest:src\app.manifest ^
  /out:"%OUT%\MacBootCampBattery.exe" ^
  /r:"%WPF%\PresentationFramework.dll" ^
  /r:"%WPF%\PresentationCore.dll" ^
  /r:"%WPF%\WindowsBase.dll" ^
  /r:"System.Xaml.dll" ^
  /r:"System.Windows.Forms.dll" ^
  /r:"System.Drawing.dll" ^
  /r:"System.Management.dll" ^
  /r:"System.Web.Extensions.dll" ^
  src\Theme.cs ^
  src\SmcClient.cs ^
  src\BatteryService.cs ^
  src\TrayIconRenderer.cs ^
  src\MainWindow.cs ^
  src\Program.cs

if errorlevel 1 (
  echo [ERROR] Compilation failed!
  exit /b 1
)

echo [2/2] Copying drivers, docs, assets, and source ...
copy /y drivers\inpoutx64.dll "%OUT%\" >nul
copy /y drivers\inpout-license.txt "%OUT%\" >nul
copy /y README.md "%OUT%\" >nul
if exist README_EN.md copy /y README_EN.md "%OUT%\" >nul
if exist MANUAL.md copy /y MANUAL.md "%OUT%\" >nul
copy /y LICENSE "%OUT%\" >nul
copy /y build.bat "%OUT%\" >nul
xcopy /e /i /q src "%OUT%\src" >nul
xcopy /e /i /q drivers "%OUT%\drivers" >nul
if exist assets xcopy /e /i /q assets "%OUT%\assets" >nul

echo [DONE] Built %OUT%\MacBootCampBattery.exe
exit /b 0