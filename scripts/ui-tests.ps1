<#
.SYNOPSIS
  Runs RedisManager.UiTests: tests that open the real RedisManager.exe, click
  through it and check the result, without anyone at the keyboard.

.DESCRIPTION
  ONLY FOR A TEST MACHINE. The tests take over mouse and keyboard, and install,
  stop, break and remove Windows services named UiTest-* (ports 17001-17004,
  files in %ProgramData%\Redis\UiTest-*). They remove all of that at the end and
  leave other services alone.

  A program can only click where someone is signed in. Started from a signed-in
  session, the tests run right there. Started from elsewhere (a remote session
  without a desktop), they run on the desktop of the user signed in at the
  machine, through a temporary scheduled task. scripts\ui-tests-machine.ps1 sets
  up a user that signs in by itself.

  Needs an elevated PowerShell and the .NET SDK from global.json (or -Program).
  Results in -Out: results.txt, report.html and a screenshot of every failure.

.EXAMPLE
  .\scripts\ui-tests.ps1 -TestMachine -Package D:\Redis-8.12.2-Windows-x64-msys2-with-Service -Out D:\ui-results
#>
[CmdletBinding()]
param(
    # The with-Service folder of a build or release (holds RedisManager.exe).
    [Parameter(Mandatory)][string]$Package,
    [Parameter(Mandatory)][string]$Out,
    # Says that services may be installed and broken on this machine.
    [switch]$TestMachine,
    # Folder with an already built RedisManager.UiTests.exe; else it is built.
    [string]$Program,
    # Only the tests whose name contains this text.
    [string]$Only,
    # Also list every element of the main window (elements.txt), to look into a failing test.
    [switch]$Dump,
    [int]$MaxMinutes = 60
)
$ErrorActionPreference = 'Stop'
if (-not $TestMachine) { throw 'These tests take over mouse and keyboard and install and break Windows services. Run them on a test machine only, with -TestMachine.' }
$principal = [Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()
if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) { throw 'Run this from an elevated PowerShell.' }

$repoRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$Package = (Resolve-Path -LiteralPath $Package).ProviderPath
if (-not (Test-Path -LiteralPath (Join-Path $Package 'RedisManager.exe'))) { throw "No RedisManager.exe in $Package" }
New-Item -ItemType Directory -Force -Path $Out | Out-Null
$Out = (Resolve-Path -LiteralPath $Out).ProviderPath
$results = Join-Path $Out 'results.txt'
Remove-Item -Force -ErrorAction SilentlyContinue -Path $results, (Join-Path $Out 'report.html'), (Join-Path $Out 'elements.txt'), (Join-Path $Out '*.png')

if (-not $Program) {
    $Program = Join-Path $Out 'program'
    Push-Location $repoRoot
    try {
        dotnet build RedisManager.UiTests\RedisManager.UiTests.csproj -c Release -o $Program
        if ($LASTEXITCODE -ne 0) { throw "dotnet build failed ($LASTEXITCODE)" }
    } finally { Pop-Location }
}
$exe = Join-Path (Resolve-Path -LiteralPath $Program).ProviderPath 'RedisManager.UiTests.exe'
$arguments = "--package `"$Package`" --out `"$Out`" --this-is-a-test-machine"
if ($Only) { $arguments += " --only `"$Only`"" }
if ($Dump) { $arguments += ' --dump' }

if ((Get-Process -Id $PID).SessionId -ne 0) {
    $process = Start-Process -FilePath $exe -ArgumentList $arguments -PassThru
    $null = $process.Handle   # keeps the exit code readable
    if (-not $process.WaitForExit($MaxMinutes * 60000)) { $process.Kill(); throw "Stopped after $MaxMinutes minutes; see $results" }
    $code = $process.ExitCode
} else {
    $user = (Get-CimInstance Win32_ComputerSystem).UserName
    if (-not $user) { throw 'Nobody is signed in at this machine, so there is no desktop to click on. See scripts\ui-tests-machine.ps1.' }
    Write-Host "Running on the desktop of $user"
    $task = 'RedisManager UI tests'
    Register-ScheduledTask -Force -TaskName $task `
        -Action (New-ScheduledTaskAction -Execute $exe -Argument $arguments) `
        -Principal (New-ScheduledTaskPrincipal -UserId $user -LogonType Interactive -RunLevel Highest) `
        -Settings (New-ScheduledTaskSettingsSet -Priority 4 -ExecutionTimeLimit (New-TimeSpan -Minutes $MaxMinutes)) | Out-Null
    try {
        Start-ScheduledTask -TaskName $task
        do { Start-Sleep -Seconds 2 } while ((Get-ScheduledTask -TaskName $task).State -in 'Running', 'Queued')
        $code = (Get-ScheduledTaskInfo -TaskName $task).LastTaskResult
    } finally { Unregister-ScheduledTask -TaskName $task -Confirm:$false }
}
if (Test-Path -LiteralPath $results) { Get-Content -LiteralPath $results -Encoding UTF8 } else { Write-Warning "The tests wrote no results (exit code $code)." }
Write-Host "Report: $(Join-Path $Out 'report.html')"
exit $code
