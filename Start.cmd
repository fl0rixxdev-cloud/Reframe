@echo off
setlocal EnableExtensions DisableDelayedExpansion
pushd "%~dp0" || exit /b 1
if not exist "out\Reframe.exe" goto :build
if not exist "out\verified.rc6" goto :build
goto :launch
:build
call Build.cmd
if errorlevel 1 goto :failed
:launch
start "" /D "%CD%\out" "%CD%\out\Reframe.exe"
popd
exit /b 0
:failed
pause
popd
exit /b 1
