@echo off
setlocal EnableExtensions DisableDelayedExpansion
pushd "%~dp0" || exit /b 1
set "fx=%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319"
set "sdk=%ProgramFiles%\dotnet"
if defined ProgramW6432 set "sdk=%ProgramW6432%\dotnet"
if not exist "%sdk%\dotnet.exe" if defined DOTNET_ROOT set "sdk=%DOTNET_ROOT%"
if not exist "%fx%\WPF\PresentationFramework.dll" goto :framework
if not exist "%sdk%\dotnet.exe" goto :sdk
set "compiler="
pushd "%sdk%" || goto :sdk
for /f "tokens=1" %%V in ('.\dotnet.exe --list-sdks') do if exist "sdk\%%V\Roslyn\bincore\csc.dll" set "compiler=%sdk%\sdk\%%V\Roslyn\bincore\csc.dll"
popd
if not defined compiler goto :sdk
if not exist out mkdir out
if not exist out goto :failed
if exist "out\verified.rc6" del /q "out\verified.rc6"
if exist "out\verified.rc6" goto :failed
echo Building Reframe for Windows x64 ...
"%sdk%\dotnet.exe" "%compiler%" /noconfig /reference:"%fx%\mscorlib.dll" /reference:"%fx%\System.dll" /reference:"%fx%\System.Core.dll" /reference:"%fx%\System.Drawing.dll" /reference:"%fx%\System.Windows.Forms.dll" /reference:"%fx%\System.Xml.dll" /reference:"%fx%\System.Xaml.dll" /reference:"%fx%\System.Configuration.dll" /reference:"%fx%\WPF\WindowsBase.dll" /reference:"%fx%\WPF\UIAutomationProvider.dll" /reference:"%fx%\WPF\UIAutomationTypes.dll" /reference:"%fx%\WPF\UIAutomationClient.dll" /reference:"%fx%\WPF\PresentationCore.dll" /reference:"%fx%\WPF\PresentationFramework.dll" @Reframe.rsp
if errorlevel 1 goto :failed
pushd out || goto :failed
start "" /wait ".\Reframe.exe" --selfcheck
if errorlevel 1 goto :checks
echo Windows self-check passed>verified.rc6
popd
echo Built out\Reframe.exe
popd
exit /b 0
:checks
type Reframe-selfcheck.txt
popd
goto :failed
:sdk
echo Install the .NET SDK 8 or later for Windows x64, then run Start.cmd again.
echo https://dotnet.microsoft.com/download
goto :failed
:framework
echo The .NET Framework 4.8 desktop runtime is required.
:failed
echo Build or self-check failed. Close any running copy of Reframe before rebuilding.
popd
exit /b 1
