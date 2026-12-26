@echo off
setlocal EnableExtensions DisableDelayedExpansion
pushd "%~dp0" || exit /b 1
echo Close Reframe before testing. The test opens windows and samples the screen.
echo Do not type or switch windows until all checks have finished.
pause
call Build.cmd
if errorlevel 1 goto :failed
pushd out || goto :failed
start "" /wait ".\Reframe.exe" --test
set "result=%errorlevel%"
type Reframe-check.txt
popd
popd
pause
exit /b %result%
:failed
pause
popd
exit /b 1
