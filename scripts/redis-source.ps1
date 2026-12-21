<#
.SYNOPSIS
  Fetches the Redis source from https://github.com/redis/redis with git, at the
  commit pinned in toolchain/source.lock, and exports it as a .tar.gz.

.DESCRIPTION
  The one source step for the release workflow and for local builds:
    1. Sets up the portable Git (MinGit) named in toolchain/source.lock, checked
       by SHA-256, in -GitDir (reused if it is already there).
    2. Asks GitHub which commit the tag <Version> points to and stops unless it
       is the commit in toolchain/source.lock (a moved or deleted tag).
    3. Fetches only that commit (git checks every object it receives against
       the commit's hash) and checks that it is the pinned one.
    4. Exports it with `git archive` to -OutFile, as redis-<Version>/... with
       the commit's date on every file, like a release tarball. Git runs
       without any user or system settings, so nothing on the PC (line-ending
       conversion, for one) can change the exported files.
  Prints progress and returns the commit.

.EXAMPLE
  .\scripts\redis-source.ps1 -Version 8.12.2 -OutFile E:\redis_build\work\build-8.12.2\redis-8.12.2-source.tar.gz `
      -GitDir E:\redis_build\toolchain\mingit-v2.56.1.windows.2 -Cache E:\redis_build\_cache\toolchain
#>
param(
    [Parameter(Mandatory = $true)][string]$Version,
    [Parameter(Mandatory = $true)][string]$OutFile,
    # Folder for the pinned MinGit (one folder per MinGit version).
    [Parameter(Mandatory = $true)][string]$GitDir,
    # Folder for the downloaded MinGit zip.
    [Parameter(Mandatory = $true)][string]$Cache,
    [string]$Lock = '',
    # Only for testing this script where MinGit can't run (Linux): use this git
    # instead. Builds never pass it.
    [string]$GitExe = ''
)

$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
[Net.ServicePointManager]::SecurityProtocol = [Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12
# Not in param(): Windows PowerShell 5.1 leaves $PSScriptRoot empty there.
if (-not $Lock) { $Lock = Join-Path $PSScriptRoot '..\toolchain\source.lock' }
if ($Version -notmatch '^\d+\.\d+\.\d+$') { throw "Invalid Redis version '$Version'" }

$repoUrl = 'https://github.com/redis/redis'
$entries = @(foreach ($text in Get-Content -LiteralPath $Lock) {
    if ($text -match '\S' -and $text -notmatch '^\s*#') { [pscustomobject]@{ Fields = [string[]]($text.Trim() -split '\s+') } }
})

$redisLine = @($entries | Where-Object { $_.Fields[0] -eq 'redis' -and $_.Fields[1] -eq $Version })
if ($redisLine.Count -ne 1) {
    throw "Redis $Version has no line in toolchain/source.lock (or more than one). Add 'redis $Version <commit>' with the commit the tag points to: git ls-remote $repoUrl refs/tags/$Version `"refs/tags/$Version^{}`""
}
$commit = "$($redisLine[0].Fields[2])".ToLower()
if ($commit -notmatch '^[0-9a-f]{40}$') { throw "toolchain/source.lock: '$commit' for Redis $Version is not a full commit hash" }

function Get-Sha256([string]$path) { (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToLower() }

# 1. The pinned MinGit.
if (-not $GitExe) {
    $mingit = @($entries | Where-Object { $_.Fields[0] -eq 'mingit' })
    if ($mingit.Count -ne 1 -or $mingit[0].Fields.Count -ne 4) { throw 'toolchain/source.lock needs exactly one line: mingit <release tag> <file> <sha256>' }
    $tag, $file, $sha = $mingit[0].Fields[1], $mingit[0].Fields[2], $mingit[0].Fields[3].ToLower()
    $GitExe = Join-Path $GitDir 'cmd\git.exe'
    $marker = Join-Path $GitDir 'mingit.lock'   # the lock line this folder was made from
    $line = "mingit $tag $file $sha"
    $ready = (Test-Path -LiteralPath $GitExe) -and (Test-Path -LiteralPath $marker) -and
        ((Get-Content -LiteralPath $marker -Raw).Trim() -eq $line)
    if (-not $ready) {
        New-Item -ItemType Directory -Force -Path $Cache | Out-Null
        $zip = Join-Path $Cache $file
        if (-not (Test-Path -LiteralPath $zip) -or (Get-Sha256 $zip) -ne $sha) {
            Write-Host "Downloading $file"
            Invoke-WebRequest -UseBasicParsing -Uri "https://github.com/git-for-windows/git/releases/download/$tag/$file" -OutFile $zip
        }
        $actual = Get-Sha256 $zip
        if ($actual -ne $sha) { throw "SHA-256 mismatch for ${file}: expected $sha, got $actual" }
        if (Test-Path -LiteralPath $GitDir) { Remove-Item -LiteralPath $GitDir -Recurse -Force }
        Expand-Archive -LiteralPath $zip -DestinationPath $GitDir
        [IO.File]::WriteAllText($marker, $line)
    }
}

# Git without any settings from the PC: no system or Git for Windows config
# (MinGit's own turns on core.autocrlf, which would write CRLF line endings
# into the export), no user config, no credential prompts.
$emptyConfig = Join-Path ([IO.Path]::GetTempPath()) "redis-source-empty-$PID.gitconfig"
[IO.File]::WriteAllText($emptyConfig, '')
# '' means: not set. (Env: items, not [Environment]::SetEnvironmentVariable,
# which PowerShell would hand '' instead of $null.)
function Set-EnvVar([string]$name, [string]$value) {
    if ($value) { Set-Item -LiteralPath "Env:$name" -Value $value } else { Remove-Item -LiteralPath "Env:$name" -ErrorAction SilentlyContinue }
}
$savedEnv = @{}
$gitEnv = @{
    GIT_CONFIG_NOSYSTEM = '1'; GIT_CONFIG_GLOBAL = $emptyConfig; GIT_TERMINAL_PROMPT = '0'
    GIT_ASKPASS = ''; GIT_DIR = ''; GIT_WORK_TREE = ''; GIT_CONFIG_PARAMETERS = ''; GIT_CONFIG_COUNT = ''
}
foreach ($name in $gitEnv.Keys) {
    $savedEnv[$name] = [Environment]::GetEnvironmentVariable($name)
    Set-EnvVar $name $gitEnv[$name]
}
$fixed = @('-c', 'core.autocrlf=false', '-c', 'core.eol=lf', '-c', 'core.symlinks=false', '-c', 'fetch.fsckObjects=true', '-c', 'tar.umask=0022')

# Native program: only the exit code decides; its output goes to the console,
# not into what this script returns.
function Invoke-Git([string[]]$arguments) {
    $ErrorActionPreference = 'Continue'
    $output = & $GitExe @fixed @arguments 2>&1 | ForEach-Object { "$_" }
    $ErrorActionPreference = 'Stop'
    if ($LASTEXITCODE -ne 0) {
        $output | ForEach-Object { Write-Host $_ }
        throw "git $($arguments[0]) failed ($LASTEXITCODE)"
    }
    return $output
}

$repo = Join-Path ([IO.Path]::GetTempPath()) "redis-source-$Version-$PID"
try {
    Write-Host (Invoke-Git @('version'))

    # 2. The tag on GitHub must still point to the pinned commit. For an
    #    annotated tag the ^{} line is the commit it points to.
    $refs = @{}
    foreach ($ref in (Invoke-Git @('ls-remote', $repoUrl, "refs/tags/$Version", "refs/tags/$Version^{}"))) {
        $parts = "$ref" -split '\s+'
        if ($parts.Count -ge 2) { $refs[$parts[1]] = $parts[0].ToLower() }
    }
    $tagCommit = $refs["refs/tags/$Version^{}"]
    if (-not $tagCommit) { $tagCommit = $refs["refs/tags/$Version"] }
    if (-not $tagCommit) { throw "$repoUrl has no tag $Version" }
    if ($tagCommit -ne $commit) {
        throw "The tag $Version in $repoUrl points to $tagCommit, but toolchain/source.lock pins $commit. Nothing was built. Find out why the tag moved before changing the lock."
    }
    Write-Host "Tag $Version -> $commit (as pinned)"

    # 3. Only that commit, into an empty repository.
    if (Test-Path -LiteralPath $repo) { Remove-Item -LiteralPath $repo -Recurse -Force }
    Invoke-Git @('init', '--quiet', '--bare', $repo) | Out-Null
    Invoke-Git @('-C', $repo, 'fetch', '--quiet', '--depth=1', '--no-tags', $repoUrl, $commit) | Out-Null
    $fetched = "$(Invoke-Git @('-C', $repo, 'rev-parse', '--verify', 'FETCH_HEAD^{commit}'))".Trim().ToLower()
    if ($fetched -ne $commit) { throw "Fetched commit $fetched, expected $commit" }

    # 4. Export. The files get the commit's date, which build-msys2.sh uses for
    #    the build ID (SOURCE_DATE_EPOCH).
    $OutFile = [IO.Path]::GetFullPath($OutFile)
    New-Item -ItemType Directory -Force -Path (Split-Path -Parent $OutFile) | Out-Null
    if (Test-Path -LiteralPath $OutFile) { Remove-Item -LiteralPath $OutFile -Force }
    Invoke-Git @('-C', $repo, 'archive', '--format=tar.gz', "--prefix=redis-$Version/", "--output=$OutFile", $commit) | Out-Null
    Write-Host "Redis $Version source: commit $commit, exported to $OutFile (SHA-256 $(Get-Sha256 $OutFile))"
} finally {
    foreach ($name in $savedEnv.Keys) { Set-EnvVar $name $savedEnv[$name] }
    Remove-Item -LiteralPath $emptyConfig -Force -ErrorAction SilentlyContinue
    if (Test-Path -LiteralPath $repo) { Remove-Item -LiteralPath $repo -Recurse -Force -ErrorAction SilentlyContinue }
}
return $commit
