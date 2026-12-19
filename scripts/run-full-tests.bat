@echo off
rem Rebuilds Redis from this checkout, runs our own quick tests and then
rem Redis's full test suite (build-local.ps1 -FullTests). Installs nothing;
rem test servers listen on 127.0.0.1 only. The Windows service tests are not
rem included, because they install temporary services.
rem To run only some units on the last build, without rebuilding:
rem   run-full-tests.bat -Unit unit/expire,unit/type/list
setlocal
title Redis full tests
cd /d "%~dp0"
if /i "%~1"=="-Unit" goto units
echo Rebuilding Redis and running all tests. This takes about 12 minutes. Leave this
echo window open; Ctrl+C stops it.
echo.
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0build-local.ps1" -FullTests %*
goto done
:units
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0test-suite.ps1" %*
:done
set result=%errorlevel%
echo.
if "%result%"=="0" (
    title Redis full tests - OK
    echo === TESTS OK. Nothing failed except the known MSYS2 issues listed above.
) else (
    title Redis full tests - FAILED
    echo === TESTS FAILED, or the build did. See the messages above.
)
echo.
pause
exit /b %result%
