@echo off
rem Publishes the pages in docs\wiki to the GitHub wiki with publish-wiki.ps1:
rem shows what changes and asks before it commits and pushes. Uses your own git
rem and SSH key (you type its passphrase if it has one).
rem Options are passed on to publish-wiki.ps1, for example:
rem   publish-wiki.bat -DryRun      show the changes only
rem   publish-wiki.bat -Prune       also delete pages that are only on the wiki
setlocal
title Publish wiki
cd /d "%~dp0"
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0publish-wiki.ps1" %*
set result=%errorlevel%
echo.
if "%result%"=="0" (
    title Publish wiki - done
    echo === Done. See the messages above.
) else (
    title Publish wiki - not published
    echo === Not published: cancelled or failed. See the messages above.
)
echo.
pause
exit /b %result%
