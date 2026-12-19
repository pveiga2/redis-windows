@echo off
rem Rebuilds Redis from this checkout as it is now (it does not pull from
rem GitHub), with build-local.ps1. Installs nothing; everything stays in the
rem workspace, the folder that holds this checkout.
rem Options are passed on to build-local.ps1, for example:  rebuild.bat -Test
setlocal
title Redis rebuild
cd /d "%~dp0"
echo Rebuilding Redis. This takes about one to two minutes.
echo.
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0build-local.ps1" %*
set result=%errorlevel%
echo.
if "%result%"=="0" (
    title Redis rebuild - OK
    echo === BUILD OK. The folder with the exes is shown above ^("Executables"^).
) else (
    title Redis rebuild - FAILED
    echo === BUILD FAILED. See the messages above.
)
echo.
pause
exit /b %result%
