<#
.SYNOPSIS
  Runs Redis's own test suite on this PC against the exes of the last local build.

.DESCRIPTION
  Uses the build tree scripts/build-local.ps1 leaves in
  <workspace>\work\build-<version>\redis-<version>, the pinned MSYS2 environment
  it built with, and the pinned test tools from toolchain/test-tools.lock (Tcl and
  procps, unpacked into <workspace>\toolchain\test-tools-<id>, not installed).
  build-local.ps1 -FullTests builds first and then runs this.

  Some tests can't work on MSYS2. scripts/test-suite-known.txt lists them; only
  failures that aren't on that list count. Details: scripts/test-suite.sh.

  Test servers listen on 127.0.0.1 only. The run is stopped if one of them
  listens on another address.

  Results: <workspace>\work\test-suite-<version>\results.txt and logs\.

.EXAMPLE
  powershell -ExecutionPolicy Bypass -File .\scripts\test-suite.ps1
.EXAMPLE
  powershell -ExecutionPolicy Bypass -File .\scripts\test-suite.ps1 -Unit unit/type/list,unit/expire
#>
param(
    [string]$Version = '',
    [string]$Workspace = '',
    # Only these units (names as in `runtest --list-tests`).
    [string[]]$Unit = @(),
    # Units at the same time. More is faster, but makes tests that depend on
    # timing fail more often.
    [ValidateRange(1, 8)][int]$Workers = 8,
    # Set by build-local.ps1, which already holds the lock.
    [switch]$NoLock
)

$ErrorActionPreference = 'Stop'
$repoRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
if (-not $Version) { $Version = (Get-Content (Join-Path $repoRoot '.github\redis_latest_version.txt') -Raw).Trim() }
if ($Version -notmatch '^\d+\.\d+\.\d+$') { throw "Invalid Redis version '$Version'" }
if (-not $Workspace) { $Workspace = Split-Path -Parent $repoRoot }
$Workspace = [IO.Path]::GetFullPath($Workspace)
# powershell -File passes "a,b" as one string.
$Unit = @($Unit | ForEach-Object { $_ -split ',' } | Where-Object { $_ })
foreach ($name in $Unit) { if ($name -notmatch '^[\w/-]+$') { throw "Invalid unit name '$name'" } }

function Get-LockId([string]$name) { (Get-FileHash -LiteralPath (Join-Path $repoRoot "toolchain\$name") -Algorithm SHA256).Hash.Substring(0, 12).ToLower() }
$msysRoot = Join-Path $Workspace "toolchain\msys64-$(Get-LockId 'toolchain.lock')"
$tools = Join-Path $Workspace "toolchain\test-tools-$(Get-LockId 'test-tools.lock')"
$tree = Join-Path $Workspace "work\build-$Version\redis-$Version"
if (-not (Test-Path -LiteralPath (Join-Path $tree 'src\redis-server.exe')) -or -not (Test-Path -LiteralPath (Join-Path $msysRoot 'usr\bin\bash.exe'))) {
    throw "No local build of Redis $Version in $tree made with the current toolchain.lock. Run scripts\build-local.ps1 first."
}
$work = Join-Path $Workspace "work\test-suite-$Version"
New-Item -ItemType Directory -Force -Path $work | Out-Null
$running = $null
if (-not $NoLock) {
    try { $running = [IO.File]::Open((Join-Path $work 'running.lock'), 'OpenOrCreate', 'ReadWrite', 'None') }
    catch { throw "Another build or test run of Redis $Version is still going. Nothing was changed; try again when it has finished." }
}
# After the lock: two runs at once would unpack the test tools into the same folder.
& (Join-Path $PSScriptRoot 'test-tools-env.ps1') -Dir $tools -Cache (Join-Path $Workspace '_cache\toolchain') -MsysRoot $msysRoot

# Only processes of this test run: the Redis programs in $work, Tcl from the test
# tools folder, and the bash processes running test-suite.sh for $work.
function Get-TestProcess {
    Get-Process -Name 'redis-*', 'tclsh*' -ErrorAction SilentlyContinue | Where-Object {
        $path = "$($_.Path)"   # read once: it turns empty when the process ends
        $path.StartsWith("$work\", 'OrdinalIgnoreCase') -or $path.StartsWith("$tools\", 'OrdinalIgnoreCase')
    }
}
function Stop-TestRun {
    for ($try = 0; $try -lt 10; $try++) {
        # bash first, so that it doesn't start the next unit.
        $left = @(Get-CimInstance Win32_Process -Filter "Name='bash.exe'" | Where-Object {
            "$($_.ExecutablePath)".StartsWith("$msysRoot\", 'OrdinalIgnoreCase') -and "$($_.CommandLine)".Contains('test-suite.sh') -and
            "$($_.CommandLine)".Contains($work.Replace('\', '/'))
        } | ForEach-Object { $_.ProcessId }) + @(Get-TestProcess | ForEach-Object { $_.Id })
        if (-not $left) { return }
        Stop-Process -Id $left -Force -ErrorAction SilentlyContinue
        Start-Sleep -Milliseconds 500
    }
}
Stop-TestRun   # left over if an earlier run's window was closed

$savedEnv = @{}
foreach ($name in 'MSYSTEM', 'MSYS2_PATH_TYPE', 'CHERE_INVOKING') { $savedEnv[$name] = [Environment]::GetEnvironmentVariable($name) }
$env:MSYSTEM = 'MSYS'
$env:MSYS2_PATH_TYPE = 'minimal'
$env:CHERE_INVOKING = '1'
$bash = $null
$exposed = $null
try {
    $arguments = @('-l', (Join-Path $PSScriptRoot 'test-suite.sh'), $tree, $tools, $work,
        (Join-Path $PSScriptRoot 'test-suite-known.txt'), $Workers) + $Unit
    $arguments = $arguments | ForEach-Object { '"' + "$_".Replace('\', '/') + '"' }
    $bash = Start-Process -PassThru -NoNewWindow -FilePath (Join-Path $msysRoot 'usr\bin\bash.exe') -ArgumentList $arguments
    $null = $bash.Handle   # or ExitCode stays empty after the process ends
    while (-not $bash.WaitForExit(2000)) {
        $ids = @(Get-TestProcess | ForEach-Object { $_.Id })
        if (-not $ids) { continue }
        $exposed = Get-NetTCPConnection -State Listen -ErrorAction SilentlyContinue | Where-Object {
            $ids -contains $_.OwningProcess -and $_.LocalAddress -notlike '127.*' -and $_.LocalAddress -ne '::1'
        } | Select-Object -First 1
        if ($exposed) { break }
    }
} finally {
    # Also after Ctrl+C: leave no test process behind.
    Stop-TestRun
    foreach ($name in $savedEnv.Keys) { [Environment]::SetEnvironmentVariable($name, $savedEnv[$name]) }
    if ($running) { $running.Dispose() }
}
if ($exposed) { throw "Stopped: a test server listened on $($exposed.LocalAddress):$($exposed.LocalPort), not only on 127.0.0.1. Add its unit to scripts\test-suite-known.txt (skip)." }

$results = Join-Path $work 'results.txt'
if (-not (Test-Path -LiteralPath $results)) { throw "The test suite did not finish (exit code $($bash.ExitCode))" }
Write-Host ''
Get-Content -LiteralPath $results | ForEach-Object { Write-Host $_ }
Write-Host ''
Write-Host "Results: $results"
Write-Host "Full logs: $(Join-Path $work 'logs')"
if ($bash.ExitCode -ne 0) { throw 'Redis test suite: new failures, see above' }
