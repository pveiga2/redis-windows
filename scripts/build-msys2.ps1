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
      -Version 8.12.2 -Tarball E:\redis_build\_downloads\redis-8.12.2.tar.gz -WorkDir E:\redis_build\work\build-8.12.2
#>
param(
    [Parameter(Mandatory = $true)][string]$Root,
    [Parameter(Mandatory = $true)][string]$Cache,
    [Parameter(Mandatory = $true)][string]$Version,
    [Parameter(Mandatory = $true)][string]$Tarball,
    [Parameter(Mandatory = $true)][string]$WorkDir,
    [string]$PublishDir = ''
)

$ErrorActionPreference = 'Stop'
if ($Version -notmatch '^\d+\.\d+\.\d+$') { throw "Invalid Redis version '$Version'" }

$lockPath = Join-Path $PSScriptRoot '..\toolchain\toolchain.lock'
& (Join-Path $PSScriptRoot 'msys2-env.ps1') -Root $Root -Cache $Cache -Lock $lockPath

$msystem = (Get-Content -LiteralPath $lockPath | Where-Object { $_ -match '^msystem\s' } | Select-Object -First 1) -split '\s+' | Select-Object -Index 1
$env:MSYSTEM = $msystem
$env:MSYS2_PATH_TYPE = 'minimal'   # MSYS2 tools plus Windows system folders only
$env:CHERE_INVOKING = '1'

$Root = [IO.Path]::GetFullPath($Root)
$script = Join-Path $PSScriptRoot 'build-msys2.sh'
$arguments = @($script, $Version, [IO.Path]::GetFullPath($Tarball), [IO.Path]::GetFullPath($WorkDir))
if ($PublishDir) { $arguments += [IO.Path]::GetFullPath($PublishDir) }

# Only the exit code decides (Windows PowerShell 5.1 would treat compiler
# warnings on stderr as errors when output is captured).
$ErrorActionPreference = 'Continue'
& (Join-Path $Root 'usr\bin\bash.exe') -lc 'exec bash -euo pipefail "$(cygpath -u "$0")" "$@"' @arguments 2>&1 | ForEach-Object { "$_" }
$ErrorActionPreference = 'Stop'
if ($LASTEXITCODE -ne 0) { throw "build-msys2.sh failed ($LASTEXITCODE)" }
