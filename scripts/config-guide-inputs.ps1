<#
.SYNOPSIS
  Lists what the configuration guide (docs/config) depends on, or says what
  changed since the guide in docs/config was made.

.DESCRIPTION
  Making the guide builds Redis on Linux as well and tests every option on both
  systems, so the release workflow does it only when the result can differ:
  another Redis version, a change to how Redis is built, or a change to the
  guide's own checks, notes or layout. RedisService.exe and RedisManager.exe
  aren't in the list, because the guide doesn't depend on them.

  With -OutFile: writes the list. The workflow puts it in the guide it makes, as
  docs/config/data/inputs.txt.
  Without: compares the list with docs/config/data/inputs.txt and returns the
  names that differ. Nothing returned means the guide still holds. A guide
  without that file counts as changed.

.EXAMPLE
  .\scripts\config-guide-inputs.ps1 -Version 8.12.2
#>
param(
    [Parameter(Mandatory = $true)][string]$Version,
    [string]$OutFile = ''
)

$ErrorActionPreference = 'Stop'
if ($Version -notmatch '^\d+\.\d+\.\d+$') { throw "Invalid Redis version '$Version'" }
$repoRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))

# Every file that can change what the guide says. If the build starts to read
# another file that changes how Redis behaves (a patch, for example), add it.
$files = @(
    # How Redis is built, and its redis.conf.
    'app.manifest'
    'scripts/build-msys2.ps1'
    'scripts/build-msys2.sh'
    'toolchain/toolchain.lock'
    # How the guide is made.
    'scripts/config-guide-linux.sh'
    'scripts/config-guide-windows.ps1'
    'tools/config-guide/configguide.py'
    'tools/config-guide/windows-notes.md'
)

# Only this version's commit, not all of source.lock: adding another version or
# updating MinGit there doesn't change this one.
$commit = @(Get-Content -LiteralPath (Join-Path $repoRoot 'toolchain/source.lock') |
    Where-Object { $_ -match "^redis\s+$([regex]::Escape($Version))\s" } |
    ForEach-Object { ($_ -split '\s+')[2] })
if ($commit.Count -ne 1) { throw "toolchain/source.lock has $($commit.Count) lines for Redis $Version, expected 1" }

$sha256 = [Security.Cryptography.SHA256]::Create()
$inputs = [ordered]@{ "Redis $Version" = $commit[0] }
foreach ($file in $files) {
    # Line endings don't count: a Windows checkout may have CRLF.
    $text = [IO.File]::ReadAllText((Join-Path $repoRoot $file)).Replace("`r`n", "`n")
    $hash = $sha256.ComputeHash([Text.Encoding]::UTF8.GetBytes($text))
    $inputs[$file] = [BitConverter]::ToString($hash).Replace('-', '').ToLower()
}

if ($OutFile) {
    $path = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutFile)
    $lines = @('# What this guide was made from (scripts/config-guide-inputs.ps1). Releases reuse the guide while this stays the same.')
    $lines += foreach ($name in $inputs.Keys) { "$($inputs[$name])  $name" }
    [IO.File]::WriteAllText($path, ($lines -join "`n") + "`n")
    return
}

$recordedFile = Join-Path $repoRoot 'docs/config/data/inputs.txt'
if (-not (Test-Path -LiteralPath $recordedFile)) { return 'docs/config/data/inputs.txt (missing)' }
$recorded = @{}
foreach ($line in Get-Content -LiteralPath $recordedFile) {
    if ($line -match '^([0-9a-f]+)  (.+)$') { $recorded[$Matches[2]] = $Matches[1] }
}
foreach ($name in $inputs.Keys) { if ($recorded[$name] -ne $inputs[$name]) { $name } }
foreach ($name in $recorded.Keys) { if (-not $inputs.Contains($name)) { "$name (no longer used)" } }
