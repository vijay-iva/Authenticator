@echo off
rem ---------------------------------------------------------------------------
rem  Build, test and publish Authenticator.
rem
rem  Usage:  tools\build.bat [options]
rem    --no-tests        skip the unit tests
rem    --self-contained  bundle the .NET runtime (runs on PCs without .NET 9;
rem                      output goes to publish-standalone\)
rem    --run             start the app after a successful build
rem ---------------------------------------------------------------------------
setlocal EnableExtensions

rem Repository root = parent of this script's folder
pushd "%~dp0.." || exit /b 1
set "ROOT=%CD%"

set "RUN_TESTS=1"
set "SELF_CONTAINED=0"
set "RUN_APP=0"

:parse
if "%~1"=="" goto :args_done
if /i "%~1"=="--no-tests"       (set "RUN_TESTS=0"      & shift & goto :parse)
if /i "%~1"=="--self-contained" (set "SELF_CONTAINED=1" & shift & goto :parse)
if /i "%~1"=="--run"            (set "RUN_APP=1"        & shift & goto :parse)
if /i "%~1"=="-h"     goto :usage
if /i "%~1"=="--help" goto :usage
echo Unknown option: %~1
goto :usage_error
:args_done

where dotnet >nul 2>&1 || (
    echo [ERROR] The .NET SDK was not found. Install the .NET 9 SDK from https://dot.net
    goto :fail
)

if "%SELF_CONTAINED%"=="1" (
    set "OUT=%ROOT%\publish-standalone"
    set "PUBLISH_ARGS=-r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=none"
) else (
    set "OUT=%ROOT%\publish"
    set "PUBLISH_ARGS=--self-contained false"
)

echo.
echo === Authenticator build ===
echo Root:    %ROOT%
echo Output:  %OUT%
echo.

rem The running app (it lives in the tray) locks its exe, so stop it first.
rem Accounts are saved on every change, so nothing is lost.
tasklist /fi "imagename eq Authenticator.exe" 2>nul | find /i "Authenticator.exe" >nul
if not errorlevel 1 (
    echo Stopping the running Authenticator...
    taskkill /f /im Authenticator.exe >nul 2>&1
    rem ~1 s pause (timeout.exe fails when there is no interactive console)
    ping -n 2 127.0.0.1 >nul
)

if "%RUN_TESTS%"=="1" (
    echo [1/2] Running tests...
    dotnet test "%ROOT%\Authenticator.sln" -c Release --nologo -v q
    if errorlevel 1 (
        echo [ERROR] Tests failed.
        goto :fail
    )
) else (
    echo [1/2] Tests skipped.
)

echo [2/2] Publishing...
dotnet publish "%ROOT%\src\Authenticator.App\Authenticator.App.csproj" -c Release -o "%OUT%" --nologo -v q %PUBLISH_ARGS%
if errorlevel 1 (
    echo [ERROR] Publish failed.
    goto :fail
)

echo.
echo Build succeeded: "%OUT%\Authenticator.exe"

if "%RUN_APP%"=="1" start "" "%OUT%\Authenticator.exe"

popd
endlocal
exit /b 0

:usage
echo Usage: %~nx0 [--no-tests] [--self-contained] [--run]
popd
endlocal
exit /b 0

:usage_error
echo Usage: %~nx0 [--no-tests] [--self-contained] [--run]
:fail
popd
endlocal
exit /b 1
