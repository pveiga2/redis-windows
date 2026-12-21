<#
.SYNOPSIS
  Windows half of the configuration guide: tests every option against a
  packaged build and renders docs/config, with the pinned tools.

.DESCRIPTION
  Used by the release workflow and for local runs, so both use the same Python
  (python-nuget line of toolchain/toolchain.lock) and the same openssl (from
  the pinned MSYS2 environment) for the test certificates.

  -Guide must already hold the Linux half (scripts/config-guide-linux.sh):
  options.json, results-linux.json, redis.conf.upstream.
  Writes results-windows.json, redis.conf.packaged and out\config\.
#>
param(
    [Parameter(Mandatory = $true)][string]$Python,
    [Parameter(Mandatory = $true)][string]$MsysRoot,
    [Parameter(Mandatory = $true)][string]$Dist,
    [Parameter(Mandatory = $true)][string]$Guide
)

$ErrorActionPreference = 'Stop'
$generator = Join-Path $PSScriptRoot '..\tools\config-guide\configguide.py'
$openssl = Join-Path $MsysRoot 'usr\bin\openssl.exe'
if (-not (Test-Path -LiteralPath $openssl)) { throw "No openssl in $MsysRoot (it is in toolchain.lock; run msys2-env.ps1)" }

# Test the servers as a Windows service or a plain console starts them: without
# the MSYS2 shell's variables (MSYSTEM changes what Redis reports as its OS).
foreach ($name in 'MSYSTEM', 'MSYS2_PATH_TYPE', 'CHERE_INVOKING') { Remove-Item -ErrorAction SilentlyContinue "env:$name" }

function Invoke-Generator([string[]]$arguments) {
    & $Python -I $generator @arguments
    if ($LASTEXITCODE -ne 0) { throw "configguide.py $($arguments[0]) failed ($LASTEXITCODE)" }
}

Copy-Item -Force -LiteralPath (Join-Path $Dist 'redis.conf') -Destination (Join-Path $Guide 'redis.conf.packaged')
Invoke-Generator @('verify', '--options', "$Guide\options.json", '--bin', $Dist, '--platform', 'windows',
    '--openssl', $openssl, '--workdir', "$Guide\work", '--out', "$Guide\results-windows.json")
Invoke-Generator @('render', '--options', "$Guide\options.json", '--windows', "$Guide\results-windows.json",
    '--linux', "$Guide\results-linux.json", '--upstream-conf', "$Guide\redis.conf.upstream",
    '--packaged-conf', "$Guide\redis.conf.packaged", '--out', "$Guide\out\config")
New-Item -ItemType Directory -Force "$Guide\out\config\data" | Out-Null
# The guide quotes redis.conf, so Redis's license texts go with it.
Copy-Item -Force -LiteralPath (Join-Path $Dist 'licenses\redis\LICENSE.txt') -Destination "$Guide\out\config\REDIS-LICENSE.txt"
Copy-Item -Force -LiteralPath (Join-Path $Dist 'licenses\redis\REDISCONTRIBUTIONS.txt') -Destination "$Guide\out\config\"
Copy-Item -Force "$Guide\results-windows.json", "$Guide\results-linux.json" "$Guide\out\config\data\"
