<#
.SYNOPSIS
  Builds a Redis release on this PC with exactly the toolchain the GitHub
  release build uses, and optionally compares it with the published release.

.DESCRIPTION
  Runs the same scripts as .github/workflows/build-redis.yml:
    - scripts/redis-source.ps1: the Redis source from github.com/redis/redis at
      the commit pinned in toolchain/source.lock (pinned MinGit, tag checked).
    - scripts/msys2-env.ps1 / build-msys2.ps1 / build-msys2.sh: MSYS2 installer
      and packages from toolchain/toolchain.lock, checked by SHA-256, then the
      Redis build and packaging.
    - dotnet publish of RedisService.exe and RedisManager.exe with the SDK from
      global.json and the packages from packages.lock.json (the SDK must be
      installed; any other version is refused).
    - with -Guide: the configuration guide with the pinned Python
      (scripts/python-env.ps1) and the pinned openssl. The Linux reference
      results come from docs/config/data (CI makes them in the pinned
      container; see scripts/config-guide-linux.sh).
    - with -CompareRelease: downloads the newest published release zip of this
      Redis version and compares every exe and dll section by section (scripts/compare-builds.py).
    - with -Test: RedisManager.exe's unit tests (RedisManager.Tests, a few
      seconds; not with -NoService), then the release workflow's tests that
      need nothing installed: SET/GET, 2,000 concurrent clients and preload-file, with
      redis-server on 127.0.0.1 only.
    - with -ServiceTests (implies -Test; run from an elevated PowerShell): the
      release workflow's Windows service tests (service account, shutdown save,
      crash restart, WinSW parity, BGSAVE). They install temporary services
      named RedisCi* and remove them at the end. Install also registers the
      Event Log source "Redis" (Application log), which stays registered.
      Only run this where installing a service is allowed.
    - with -FullTests (implies -Test): after those, Redis's own test suite
      (scripts/test-suite.ps1; installs nothing, 127.0.0.1 only). About 10 minutes.

  Pull requests don't run on GitHub: run -Test (and -ServiceTests where
  allowed) before merging. GitHub runs everything again for a release.

  Everything is kept under -Workspace (default: the folder that holds this
  checkout). Output, in <workspace>\work\build-<version>\:
    Redis-<version>-Windows-x64-msys2-with-Service\   the exes, DLLs, redis.conf,
                                                      RedisService.exe and RedisManager.exe
    Redis-<version>-Windows-x64-msys2\                the same without those two
    Redis-<version>-Windows-x64-msys2*.zip            both, zipped like the release zips
    SHA256SUMS, sections.txt, toolchain-report.txt    hashes, per-section hashes,
                                                      package versions used
    guide\out\config\                                 configuration guide (-Guide)
    redis-<version>-source.tar.gz                     the Redis source, exported from git
    redis-<version>\                                  the build tree (not needed)
  Also: <workspace>\toolchain\ (pinned MSYS2, MinGit and Python), <workspace>\_cache\
  and <workspace>\_downloads\.

.EXAMPLE
  powershell -ExecutionPolicy Bypass -File .\scripts\build-local.ps1 -Version 8.12.2 -CompareRelease
.EXAMPLE
  powershell -ExecutionPolicy Bypass -File .\scripts\build-local.ps1 -Test
#>
param(
    [string]$Version = '',
    [string]$Workspace = '',
    [switch]$Guide,
    [switch]$CompareRelease,
    # Skip RedisService.exe and RedisManager.exe (and so the with-Service
    # package), e.g. when the .NET SDK from global.json isn't installed.
    [switch]$NoService,
    [switch]$Test,
    [switch]$ServiceTests,
    [switch]$FullTests,
    [string]$Repo = 'pveiga2/redis-windows'
)

$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
[Net.ServicePointManager]::SecurityProtocol = [Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12

$repoRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
if (-not $Version) { $Version = (Get-Content (Join-Path $repoRoot '.github\redis_latest_version.txt') -Raw).Trim() }
if ($Version -notmatch '^\d+\.\d+\.\d+$') { throw "Invalid Redis version '$Version'" }
if ($FullTests) { $Test = $true }
if ($Guide -and $NoService) { throw '-Guide needs the with-Service package; drop -NoService' }
if ($ServiceTests) {
    $Test = $true
    if ($NoService) { throw '-ServiceTests needs RedisService.exe; drop -NoService' }
    $principal = [Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()
    if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
        throw '-ServiceTests installs temporary Windows services: run it from an elevated PowerShell'
    }
}
if (-not $Workspace) { $Workspace = Split-Path -Parent $repoRoot }
$Workspace = [IO.Path]::GetFullPath($Workspace)
# Redis's makefiles split paths at spaces; fail now rather than halfway through the build.
if ($Workspace -match '\s') { throw "The workspace path '$Workspace' has a space in it, which the Redis build can't handle. Use a folder without spaces (-Workspace)." }

$lockPath = Join-Path $repoRoot 'toolchain\toolchain.lock'
$lockId = (Get-FileHash -LiteralPath $lockPath -Algorithm SHA256).Hash.Substring(0, 12).ToLower()
$msysRoot = Join-Path $Workspace "toolchain\msys64-$lockId"   # a new lock gets a new environment
$cache = Join-Path $Workspace '_cache\toolchain'
$downloads = Join-Path $Workspace '_downloads'
$work = Join-Path $Workspace "work\build-$Version"
$dist = "Redis-$Version-Windows-x64"
New-Item -ItemType Directory -Force -Path $cache, $downloads, $work | Out-Null
# One build or test run per version at a time: a second one would replace files
# the first is using. Windows releases the lock when this process ends.
$suiteDir = Join-Path $Workspace "work\test-suite-$Version"
New-Item -ItemType Directory -Force -Path $suiteDir | Out-Null
try { $runLock = [IO.File]::Open((Join-Path $suiteDir 'running.lock'), 'OpenOrCreate', 'ReadWrite', 'None') }
catch { throw "Another build or test run of Redis $Version is still going. Nothing was changed; try again when it has finished." }

function Get-Sha256([string]$path) { (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToLower() }

# Native programs: only the exit code decides (see build-msys2.ps1).
function Invoke-Native([scriptblock]$block, [string]$what) {
    $ErrorActionPreference = 'Continue'
    & $block 2>&1 | ForEach-Object { "$_" }
    $ErrorActionPreference = 'Stop'
    if ($LASTEXITCODE -ne 0) { throw "$what failed ($LASTEXITCODE)" }
}

Write-Host "== Redis $Version, toolchain lock $lockId"

# 1. Source: the redis/redis commit pinned in toolchain/source.lock, fetched
#    with the pinned MinGit and checked against the tag, like the release build.
$sourceLock = Join-Path $repoRoot 'toolchain\source.lock'
$mingitTag = ((Get-Content -LiteralPath $sourceLock | Where-Object { $_ -match '^mingit\s' } | Select-Object -First 1) -split '\s+')[1]
$tarball = Join-Path $work "redis-$Version-source.tar.gz"
$sourceCommit = & (Join-Path $PSScriptRoot 'redis-source.ps1') -Version $Version -OutFile $tarball `
    -GitDir (Join-Path $Workspace "toolchain\mingit-$mingitTag") -Cache $cache

# 2. RedisService.exe and RedisManager.exe: SDK from global.json, packages from
#    packages.lock.json (RedisManager\packages.lock.json for RedisManager.exe).
#    The .NET home, NuGet packages and caches stay inside the workspace.
$env:DOTNET_CLI_HOME = Join-Path $Workspace '_cache\dotnet-home'
$env:NUGET_PACKAGES = Join-Path $Workspace '_cache\nuget'
$env:NUGET_HTTP_CACHE_PATH = Join-Path $Workspace '_cache\nuget-http'
$env:NUGET_PLUGINS_CACHE_PATH = Join-Path $Workspace '_cache\nuget-plugins'
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_NOLOGO = '1'
$env:DOTNET_SKIP_FIRST_TIME_EXPERIENCE = '1'
$env:DOTNET_ADD_GLOBAL_TOOLS_TO_PATH = '0'   # else the first run adds a tools folder to the user's PATH
$publish = ''
if (-not $NoService) {
    $publish = Join-Path $work 'publish'
    Push-Location $repoRoot
    try {
        Invoke-Native { dotnet --version } 'dotnet --version (is the SDK in global.json installed? -NoService skips it)'
        Invoke-Native { dotnet publish RedisService.csproj -c Release -r win-x64 --sc -o $publish -p:RedisVersion=$Version } 'dotnet publish RedisService'
        Invoke-Native { dotnet publish RedisManager\RedisManager.csproj -c Release -o $publish -p:RedisVersion=$Version } 'dotnet publish RedisManager'
    } finally { Pop-Location }
}

# 3. Redis in the pinned MSYS2 environment.
& (Join-Path $PSScriptRoot 'build-msys2.ps1') -Root $msysRoot -Cache $cache -Version $Version `
    -Tarball $tarball -SourceCommit $sourceCommit -WorkDir $work -PublishDir $publish
$package = if ($NoService) { "$dist-msys2" } else { "$dist-msys2-with-Service" }
& (Join-Path $PSScriptRoot 'check-exes.ps1') -Dist (Join-Path $work $package) -Version $Version

# 4. Hashes in the release's SHA256SUMS format, plus the toolchain used.
Push-Location $work
try {
    $sums = @()
    $packages = if ($NoService) { @("$dist-msys2") } else { @("$dist-msys2", "$dist-msys2-with-Service") }
    foreach ($folder in $packages) { $sums += "$(Get-Sha256 "$folder.zip")  $folder.zip" }
    foreach ($folder in $packages) {
        Get-ChildItem ".\$folder" -File | Where-Object { $_.Extension -in '.exe', '.dll' } | Sort-Object Name |
            ForEach-Object { $sums += "$(Get-Sha256 $_.FullName)  $folder/$($_.Name)" }
    }
    [IO.File]::WriteAllText((Join-Path $work 'SHA256SUMS'), ($sums -join "`n") + "`n")
    $report = @("Redis $Version local build", "source: github.com/redis/redis commit $sourceCommit", "source archive sha256 $(Get-Sha256 $tarball)",
        "toolchain.lock sha256 $(Get-Sha256 $lockPath)", "source.lock sha256 $(Get-Sha256 $sourceLock)", '', 'pacman -Q:')
    $report += & (Join-Path $msysRoot 'usr\bin\pacman.exe') --config /dev/null -Q   # see msys2-env.ps1
    if ($LASTEXITCODE -ne 0) { throw 'pacman -Q failed' }
    [IO.File]::WriteAllLines((Join-Path $work 'toolchain-report.txt'), $report)
} finally { Pop-Location }
$python = & (Join-Path $PSScriptRoot 'python-env.ps1') -Dir (Join-Path $Workspace 'toolchain\python') -Cache $cache

# Per-section hashes, the same listing the release workflow prints, so builds
# on two machines can be compared without copying the files.
$ErrorActionPreference = 'Continue'
$sections = & $python -I (Join-Path $PSScriptRoot 'compare-builds.py') --list (Join-Path $work $package)
$ErrorActionPreference = 'Stop'
if ($LASTEXITCODE -ne 0) { throw 'compare-builds.py --list failed' }
[IO.File]::WriteAllLines((Join-Path $work 'sections.txt'), [string[]]$sections)

Write-Host ''
Write-Host "Executables: $(Join-Path $work $package)"
Write-Host "Zips, SHA256SUMS, sections.txt, toolchain-report.txt: $work"

# 5. The release workflow's tests (.github/workflows/build-redis.yml, build-msys2 job).
if ($Test) {
    $exeDir = Join-Path $work $package
    $tests = @()
    function Invoke-Test([string]$name, [scriptblock]$block) {
        Write-Host ''
        Write-Host "== Test: $name"
        $started = Get-Date
        try { & $block; $script:tests += "PASS  $name ($([int]((Get-Date) - $started).TotalSeconds) s)" }
        catch { $script:tests += "FAIL  ${name}: $($_.Exception.Message)"; Write-Warning "$name failed: $($_.Exception.Message)" }
    }

    if (-not $NoService) {
        # RedisManager.exe's unit tests (RedisManager.Tests): seconds; they touch
        # no service, only temporary folders, which go under the workspace.
        Invoke-Test 'RedisManager unit tests' {
            $savedTemp, $savedTmp = $env:TEMP, $env:TMP
            $env:TEMP = $env:TMP = Join-Path $work 'test-tmp'
            New-Item -ItemType Directory -Force -Path $env:TEMP | Out-Null
            Push-Location $repoRoot
            try {
                Invoke-Native { dotnet test RedisManager.Tests\RedisManager.Tests.csproj -c Release } 'dotnet test RedisManager.Tests'
            } finally {
                Pop-Location
                $env:TEMP, $env:TMP = $savedTemp, $savedTmp
            }
        }
    }

    Invoke-Test 'redis-server --version' {
        $info = & (Join-Path $exeDir 'redis-server.exe') --version
        Write-Host $info
        if ($info -notmatch [regex]::Escape($Version)) { throw "expected $Version, got $info" }
    }

    Invoke-Test 'SET/GET' {
        $port = 26380
        $data = Join-Path $work 'test-tmp\setget'
        New-Item -ItemType Directory -Force -Path $data | Out-Null
        $server = Start-Process -PassThru -NoNewWindow -WorkingDirectory $data -FilePath (Join-Path $exeDir 'redis-server.exe') `
            -ArgumentList @('--bind', '127.0.0.1', '--port', $port, '--save', '""')
        try {
            Start-Sleep -Seconds 2
            $cli = Join-Path $exeDir 'redis-cli.exe'
            $null = & $cli -h 127.0.0.1 -p $port SET test_key test_value
            if ($LASTEXITCODE -ne 0) { throw 'SET failed' }
            $value = & $cli -h 127.0.0.1 -p $port GET test_key
            if ($value -ne 'test_value') { throw "GET returned '$value'" }
        } finally { Stop-Process -Id $server.Id -Force -ErrorAction SilentlyContinue }
    }

    # Python tests. Their temporary folders go under the workspace, not %TEMP%.
    function Invoke-PythonTest([string]$name, [string]$file, [string[]]$arguments) {
        Invoke-Test $name {
            $savedTemp, $savedTmp = $env:TEMP, $env:TMP
            $env:TEMP = $env:TMP = Join-Path $work 'test-tmp'
            New-Item -ItemType Directory -Force -Path $env:TEMP | Out-Null
            try {
                $ErrorActionPreference = 'Continue'
                & $python -I (Join-Path $repoRoot ".github\scripts\$file") $exeDir @arguments 2>&1 | ForEach-Object { "$_" }
                $ErrorActionPreference = 'Stop'
                if ($LASTEXITCODE -ne 0) { throw "exit code $LASTEXITCODE" }
            } finally { $env:TEMP, $env:TMP = $savedTemp, $savedTmp }
        }
    }
    Invoke-PythonTest '2,000 concurrent clients' 'test-many-clients.py' @('2000')
    Invoke-PythonTest 'preload-file with the server''s own files' 'test-preload-file.py' @()

    if ($ServiceTests) {
        # The service tests keep their files under RUNNER_TEMP on GitHub; here,
        # under the workspace.
        $env:RUNNER_TEMP = Join-Path $work 'test-tmp'
        New-Item -ItemType Directory -Force -Path $env:RUNNER_TEMP | Out-Null
        try {
            foreach ($serviceTest in 'test-service-shutdown.ps1', 'test-service-winsw-parity.ps1', 'test-service-bgsave.ps1') {
                Invoke-Test $serviceTest { & (Join-Path $repoRoot ".github\scripts\$serviceTest") -Dist $exeDir }
            }
        } finally { Remove-Item Env:RUNNER_TEMP -ErrorAction SilentlyContinue }
    }

    if ($FullTests) {
        Invoke-Test 'Redis test suite' { & (Join-Path $PSScriptRoot 'test-suite.ps1') -Version $Version -Workspace $Workspace -NoLock }
    }

    Write-Host ''
    Write-Host '== Test results'
    $tests | ForEach-Object { Write-Host "  $_" }
    [IO.File]::WriteAllLines((Join-Path $work 'test-results.txt'), [string[]]$tests)
    if (-not $ServiceTests) { Write-Host '  (service tests not run: add -ServiceTests in an elevated PowerShell where installing a service is allowed)' }
    if ($tests -match '^FAIL') { throw "$(@($tests -match '^FAIL').Count) test(s) failed; see above and $work\test-results.txt" }
}

# 6. Configuration guide.
if ($Guide) {
    $guideDir = Join-Path $work 'guide'
    Remove-Item -Recurse -Force -ErrorAction SilentlyContinue -LiteralPath $guideDir
    New-Item -ItemType Directory -Force -Path $guideDir | Out-Null
    # The Linux reference half needs Linux (CI runs it in the pinned container,
    # scripts/config-guide-linux.sh); here it comes from docs/config/data, which
    # each release commits from that run.
    Copy-Item (Join-Path $repoRoot 'docs\config\data\results-linux.json') $guideDir
    $src = Join-Path $work "redis-$Version"
    Copy-Item (Join-Path $src 'redis.conf') (Join-Path $guideDir 'redis.conf.upstream')
    Invoke-Native { & $python -I (Join-Path $repoRoot 'tools\config-guide\configguide.py') extract --source $src --out (Join-Path $guideDir 'options.json') } 'configguide.py extract'
    & (Join-Path $PSScriptRoot 'config-guide-windows.ps1') -Python $python -MsysRoot $msysRoot `
        -Dist (Join-Path $work "$dist-msys2-with-Service") -Guide $guideDir
    Write-Host "Guide in $guideDir\out\config"
}

# 7. Compare with the published release.
if ($CompareRelease) {
    # The newest release of this Redis version: tag <version>-r<N> with the
    # highest N (8.12.2, the first release, has no number and counts as 1).
    $tag = ''
    $highest = 0
    foreach ($ref in (Invoke-RestMethod -Uri "https://api.github.com/repos/$Repo/git/matching-refs/tags/$Version").ref) {
        if ($ref -notmatch "^refs/tags/($([regex]::Escape($Version))(?:-r(\d+))?)$") { continue }
        $number = if ($Matches[2]) { [int]$Matches[2] } else { 1 }
        if ($number -gt $highest) { $highest = $number; $tag = $Matches[1] }
    }
    if (-not $tag) { throw "There is no release of Redis $Version to compare with" }
    $releaseDir = Join-Path $downloads "release-$tag"
    New-Item -ItemType Directory -Force -Path $releaseDir | Out-Null
    $releasePackage = $package.Replace("Redis-$Version-", "Redis-$tag-")
    $zip = Join-Path $releaseDir "$releasePackage.zip"
    # The release's SHA256SUMS says which zip is published now: a copy kept
    # from an earlier download is replaced if the release was published again.
    $sumsFile = Join-Path $releaseDir 'SHA256SUMS'
    Invoke-WebRequest -UseBasicParsing -Uri "https://github.com/$Repo/releases/download/$tag/SHA256SUMS" -OutFile $sumsFile
    $line = Get-Content -LiteralPath $sumsFile | Where-Object { $_ -match "^[0-9a-f]{64}  $([regex]::Escape("$releasePackage.zip"))$" } | Select-Object -First 1
    if (-not $line) { throw "The $tag release's SHA256SUMS has no line for $releasePackage.zip" }
    $published = ($line -split '\s+')[0]
    if (-not (Test-Path -LiteralPath $zip) -or (Get-Sha256 $zip) -ne $published) {
        Invoke-WebRequest -UseBasicParsing -Uri "https://github.com/$Repo/releases/download/$tag/$releasePackage.zip" -OutFile $zip
    }
    if ((Get-Sha256 $zip) -ne $published) { throw "SHA-256 of the downloaded $releasePackage.zip doesn't match the release's SHA256SUMS" }
    Write-Host "Comparing with the published $releasePackage.zip ($published)"
    $ErrorActionPreference = 'Continue'
    & $python -I (Join-Path $PSScriptRoot 'compare-builds.py') $zip (Join-Path $work $package)
    $ErrorActionPreference = 'Stop'
    if ($LASTEXITCODE -ne 0) { Write-Warning 'Code differs from the release (see above)' }
}
