@echo off
setlocal
pushd "%~dp0"
for %%I in ("..\..\Tools") do set "WORK=%%~fI"
if not exist "%WORK%\dotnet-10.0.405\dotnet.exe" for %%I in ("..\..\..\Tools") do set "WORK=%%~fI"
set "GODOT=godot"
if not exist "%WORK%\dotnet-10.0.405\dotnet.exe" goto dispatch
set "DOTNET_ROOT=%WORK%\dotnet-10.0.405"
set "PATH=%DOTNET_ROOT%;%PATH%"
set "DOTNET_CLI_HOME=%WORK%\Voidwright-cache"
set "NUGET_PACKAGES=%WORK%\Voidwright-cache\packages"
set "APPDATA=%WORK%\Voidwright-cache\profile"
set "LOCALAPPDATA=%APPDATA%"
set "DOTNET_NOLOGO=1"
set "DOTNET_CLI_TELEMETRY_OPTOUT=1"
for /d %%D in ("%WORK%\Godot_v4.8-stable_mono_win64*") do for %%F in ("%%D\Godot*console.exe") do set "GODOT=%%~fF"
:dispatch
if /i "%~1"=="viewer" goto viewer
if /i "%~1"=="capture" goto capture
if /i "%~1"=="smoke" goto viewer
if /i "%~1"=="test" goto test
dotnet build src/Cli -c Release -v quiet 1>&2 || goto finish
dotnet src\Cli\bin\Release\net10.0\Cli.dll %*
goto finish
:test
dotnet build tests/Tests -c Release -v quiet 1>&2 || goto finish
dotnet tests\Tests\bin\Release\net10.0\Tests.dll
goto finish
:capture
shift
pushd src\Viewer || goto finish
dotnet build -v quiet 1>&2
set "BUILD_RESULT=%ERRORLEVEL%"
popd
if not "%BUILD_RESULT%"=="0" goto finish
if "%~1"=="" goto finish
set "CAPTURE_OUT=%~1"
shift
set "CAPTURE_MODE=%~1"
if "%CAPTURE_MODE%"=="" set "CAPTURE_MODE=campaign"
"%GODOT%" --path src\Viewer --resolution 1280x720 -- --capture "%CAPTURE_OUT%" --capture-mode %CAPTURE_MODE%
goto finish
:viewer
pushd src\Viewer || goto finish
dotnet build -v quiet 1>&2
set "BUILD_RESULT=%ERRORLEVEL%"
popd
if not "%BUILD_RESULT%"=="0" goto finish
if /i "%~1"=="smoke" goto smoke
"%GODOT%" --path src/Viewer
goto finish
:smoke
set "SMOKE_LOG=%TEMP%\voidwright-smoke-%RANDOM%-%RANDOM%.log"
"%GODOT%" --headless --path src/Viewer --quit-after 4 -- --smoke > "%SMOKE_LOG%" 2>&1
set "GODOT_RESULT=%ERRORLEVEL%"
if not "%GODOT_RESULT%"=="0" goto smoke_fail
findstr /C:"Atlas OK" "%SMOKE_LOG%" >nul || goto smoke_fail
findstr /C:"ERROR:" "%SMOKE_LOG%" >nul && goto smoke_fail
findstr /C:"SCRIPT ERROR:" "%SMOKE_LOG%" >nul && goto smoke_fail
findstr /C:"Atlas OK" "%SMOKE_LOG%"
del "%SMOKE_LOG%" >nul 2>&1
exit /b 0
:smoke_fail
type "%SMOKE_LOG%"
del "%SMOKE_LOG%" >nul 2>&1
exit /b 1
:finish
set "RESULT=%ERRORLEVEL%"
popd
exit /b %RESULT%

