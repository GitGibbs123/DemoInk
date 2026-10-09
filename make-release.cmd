@echo off
rem Builds the release package that gets attached to a GitHub release: DemoInk.zip.
rem It contains the app, the Stream Deck profile and the Stream Deck icons. The how-to is the README on GitHub.
rem No settings or logs are included, so a new user starts fresh with the quick tour.
rem Run build.cmd first. People who only want to use DemoInk do not need this; they download the zip from the Releases page.
setlocal
cd /d "%~dp0"
if not exist DemoInk.exe (
  echo DemoInk.exe is not here yet. Run build.cmd first.
  pause
  exit /b 1
)
if exist release rmdir /s /q release
mkdir release\DemoInk\StreamDeck-icons
copy /y DemoInk.exe release\DemoInk\ >nul
copy /y StreamDeck-icons\*.png release\DemoInk\StreamDeck-icons\ >nul
if exist DemoInk.streamDeckProfile copy /y DemoInk.streamDeckProfile release\DemoInk\ >nul
if exist DemoInk.zip del DemoInk.zip
powershell -NoProfile -Command "Compress-Archive -Path 'release\DemoInk' -DestinationPath 'DemoInk.zip' -Force" 2>nul
echo.
if exist DemoInk.zip (
  echo Done. Attach DemoInk.zip to the GitHub release.
) else (
  echo Done. The zip step was blocked on this PC. Zip the folder release\DemoInk by hand and attach that.
)
explorer release
timeout /t 4 >nul
