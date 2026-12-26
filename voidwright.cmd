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
if /i "%~1"=="smoke" goto viewer
if /i "%~1"=="test" goto test
dotnet build src/Cli -c Release -v quiet 1>&2 || goto finish
dotnet src\Cli\bin\Release\net10.0\Cli.dll %*
goto finish
:test
dotnet build tests/Tests -c Release -v quiet 1>&2 || goto finish
dotnet tests\Tests\bin\Release\net10.0\Tests.dll
goto finish
:viewer
dotnet build src/Viewer -v quiet 1>&2 || goto finish
if /i "%~1"=="smoke" goto smoke
"%GODOT%" --path src/Viewer
goto finish
:smoke
"%GODOT%" --headless --path src/Viewer --quit-after 4 -- --smoke
:finish
set "RESULT=%ERRORLEVEL%"
popd
exit /b %RESULT%

