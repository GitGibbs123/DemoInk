@echo off
rem Builds DemoInk.exe with the C# compiler that ships with Windows. No installs, no admin.
setlocal
cd /d "%~dp0"
set CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
if not exist "%CSC%" set CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe
if not exist "%CSC%" (
  echo Could not find csc.exe. .NET Framework 4.x is missing.
  pause
  exit /b 1
)
set ICON=
if exist DemoInk.ico set ICON=/win32icon:DemoInk.ico
taskkill /im DemoInk.exe /f >nul 2>&1
"%CSC%" /nologo /target:winexe /optimize+ %ICON% /out:DemoInk.exe /r:System.Windows.Forms.dll /r:System.Drawing.dll DemoInk.cs > build-log.txt 2>&1
if errorlevel 1 (
  type build-log.txt
  echo.
  echo BUILD FAILED. Details are in build-log.txt.
  pause
  exit /b 1
)
echo Built DemoInk.exe. Starting it now. Look for the blue squiggle icon in the system tray.
start "" DemoInk.exe
timeout /t 3 >nul
