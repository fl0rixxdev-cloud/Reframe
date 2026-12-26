@echo off
setlocal EnableExtensions DisableDelayedExpansion
set "exe=%~dp0Reframe.exe"
if not exist "%exe%" set "exe=%~dp0out\Reframe.exe"
if not exist "%exe%" (
  echo Reframe.exe is missing. Extract all files or run Build.cmd first.
  pause
  exit /b 1
)
echo Exit Reframe from the tray. Leave the mouse still and keep the test in focus.
echo The test briefly moves the pointer over its own window and restores it.
pause
"%exe%" --check-mouse
set "result=%errorlevel%"
if not "%result%"=="0" echo Check did not pass. Review the message above.
if "%result%"=="0" echo Mouse checks passed.
pause
exit /b %result%
