<#
.SYNOPSIS
  Builds and packages Redis in the pinned MSYS2 environment.

.DESCRIPTION
  The one build entry point for the release workflow and for local builds:
  checks the MSYS2 environment against toolchain/toolchain.lock (creating it
  first if -Root doesn't exist yet), then runs scripts/build-msys2.sh in it
  with the MSYS2 environment (MSYSTEM) and PATH the lock gives.

.EXAMPLE
  .\scripts\build-msys2.ps1 -Root E:\redis_build\toolchain\msys64 -Cache E:\redis_build\_cache\toolchain `
      -Version 8.12.2 -Tarball E:\redis_build\work\build-8.12.2\redis-8.12.2-source.tar.gz `
      -SourceCommit 048c952b2e2625af56ed152431a18556804a322d -WorkDir E:\redis_build\work\build-8.12.2
#>
param(
    [Parameter(Mandatory = $true)][string]$Root,
    [Parameter(Mandatory = $true)][string]$Cache,
    [Parameter(Mandatory = $true)][string]$Version,
    # Source from scripts/redis-source.ps1, and the commit it returned.
    [Parameter(Mandatory = $true)][string]$Tarball,
    [Parameter(Mandatory = $true)][string]$SourceCommit,
    [Parameter(Mandatory = $true)][string]$WorkDir,
    [string]$PublishDir = '',
    # Start of the package names. A release has its tag in it: Redis-8.12.2-r2-Windows-x64.
    [string]$Dist = "Redis-$Version-Windows-x64"
)

$ErrorActionPreference = 'Stop'
if ($Version -notmatch '^\d+\.\d+\.\d+$') { throw "Invalid Redis version '$Version'" }
if ($Dist -notmatch '^Redis-[0-9A-Za-z.-]+-Windows-x64$') { throw "Invalid package name '$Dist'" }
if ($SourceCommit -notmatch '^[0-9a-f]{40}$') { throw "Invalid source commit '$SourceCommit'" }

$lockPath = Join-Path $PSScriptRoot '..\toolchain\toolchain.lock'
& (Join-Path $PSScriptRoot 'msys2-env.ps1') -Root $Root -Cache $Cache -Lock $lockPath

$msystem = (Get-Content -LiteralPath $lockPath | Where-Object { $_ -match '^msystem\s' } | Select-Object -First 1) -split '\s+' | Select-Object -Index 1
$env:MSYSTEM = $msystem
$env:MSYS2_PATH_TYPE = 'minimal'   # MSYS2 tools plus Windows system folders only
$env:CHERE_INVOKING = '1'
$env:REDIS_SOURCE_COMMIT = $SourceCommit
$env:REDIS_DIST = $Dist

$Root = [IO.Path]::GetFullPath($Root)
# Forward slashes: MSYS2 programs take D:/x/y paths as they are. No command
# string with quotes in it, which Windows PowerShell 5.1 and 7 pass differently.
function ConvertTo-MsysArg([string]$path) { [IO.Path]::GetFullPath($path).Replace('\', '/') }
$arguments = @((ConvertTo-MsysArg (Join-Path $PSScriptRoot 'build-msys2.sh')), $Version,
    (ConvertTo-MsysArg $Tarball), (ConvertTo-MsysArg $WorkDir))
if ($PublishDir) { $arguments += ConvertTo-MsysArg $PublishDir }

# Only the exit code decides (Windows PowerShell 5.1 would treat compiler
# warnings on stderr as errors when output is captured).
$ErrorActionPreference = 'Continue'
& (Join-Path $Root 'usr\bin\bash.exe') -l -eo pipefail @arguments 2>&1 | ForEach-Object { "$_" }
$ErrorActionPreference = 'Stop'
if ($LASTEXITCODE -ne 0) { throw "build-msys2.sh failed ($LASTEXITCODE)" }
