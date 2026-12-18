<#
.SYNOPSIS
  Builds a Redis release on this PC with exactly the toolchain the GitHub
  release build uses, and optionally compares it with the published release.

.DESCRIPTION
  Runs the same scripts as .github/workflows/build-redis.yml:
    - scripts/msys2-env.ps1 / build-msys2.ps1 / build-msys2.sh: MSYS2 installer
      and packages from toolchain/toolchain.lock, checked by SHA-256, then the
      Redis build and packaging.
    - dotnet publish of RedisService.exe with the SDK from global.json and the
      packages from packages.lock.json (the SDK must be installed; any other
      version is refused).
    - with -Guide: the configuration guide with the pinned Python
      (scripts/python-env.ps1) and the pinned openssl. The Linux reference
      results come from docs/config/data (CI makes them in the pinned
      container; see scripts/config-guide-linux.sh).
    - with -CompareRelease: downloads the published release zip and compares
      every exe and dll section by section (scripts/compare-builds.py).

  Everything is kept under -Workspace (default: the folder that holds this
  checkout). Output, in <workspace>\work\build-<version>\:
    Redis-<version>-Windows-x64-msys2-with-Service\   the exes, DLLs, redis.conf
                                                      and RedisService.exe
    Redis-<version>-Windows-x64-msys2\                the same without RedisService.exe
    Redis-<version>-Windows-x64-msys2*.zip            both, zipped like the release zips
    SHA256SUMS, sections.txt, toolchain-report.txt    hashes, per-section hashes,
                                                      package versions used
    guide\out\config\                                 configuration guide (-Guide)
    redis-<version>\                                  the build tree (not needed)
  Also: <workspace>\toolchain\ (pinned MSYS2 and Python), <workspace>\_cache\
  and <workspace>\_downloads\.

.EXAMPLE
  powershell -ExecutionPolicy Bypass -File .\scripts\build-local.ps1 -Version 8.12.2 -CompareRelease
#>
param(
    [string]$Version = '',
    [string]$Workspace = '',
    [switch]$Guide,
    [switch]$CompareRelease,
    # Skip RedisService.exe (and so the with-Service package), e.g. when the
    # .NET SDK from global.json isn't installed.
    [switch]$NoService,
    [string]$Repo = 'pveiga2/redis-windows'
)

$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
[Net.ServicePointManager]::SecurityProtocol = [Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12

$repoRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
if (-not $Version) { $Version = (Get-Content (Join-Path $repoRoot '.github\redis_latest_version.txt') -Raw).Trim() }
if ($Version -notmatch '^\d+\.\d+\.\d+$') { throw "Invalid Redis version '$Version'" }
if (-not $Workspace) { $Workspace = Split-Path -Parent $repoRoot }
$Workspace = [IO.Path]::GetFullPath($Workspace)

$lockPath = Join-Path $repoRoot 'toolchain\toolchain.lock'
$lockId = (Get-FileHash -LiteralPath $lockPath -Algorithm SHA256).Hash.Substring(0, 12).ToLower()
$msysRoot = Join-Path $Workspace "toolchain\msys64-$lockId"   # a new lock gets a new environment
$cache = Join-Path $Workspace '_cache\toolchain'
$downloads = Join-Path $Workspace '_downloads'
$work = Join-Path $Workspace "work\build-$Version"
$dist = "Redis-$Version-Windows-x64"
New-Item -ItemType Directory -Force -Path $cache, $downloads, $work | Out-Null

function Get-Sha256([string]$path) { (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToLower() }

# Native programs: only the exit code decides (see build-msys2.ps1).
function Invoke-Native([scriptblock]$block, [string]$what) {
    $ErrorActionPreference = 'Continue'
    & $block 2>&1 | ForEach-Object { "$_" }
    $ErrorActionPreference = 'Stop'
    if ($LASTEXITCODE -ne 0) { throw "$what failed ($LASTEXITCODE)" }
}

Write-Host "== Redis $Version, toolchain lock $lockId"

# 1. Source tarball, checked against redis/redis-hashes like the release build.
$tarball = Join-Path $downloads "redis-$Version.tar.gz"
$hashes = (Invoke-WebRequest -UseBasicParsing -Uri 'https://raw.githubusercontent.com/redis/redis-hashes/master/README').Content
$line = $hashes -split "`n" | Where-Object { $_ -match "^hash $([regex]::Escape("redis-$Version.tar.gz")) sha256 " } | Select-Object -First 1
if (-not $line) { throw "No published SHA-256 for redis-$Version.tar.gz in redis/redis-hashes" }
$expected = ($line -split '\s+')[3].ToLower()
if (-not (Test-Path -LiteralPath $tarball) -or (Get-Sha256 $tarball) -ne $expected) {
    Invoke-WebRequest -UseBasicParsing -Uri "https://download.redis.io/releases/redis-$Version.tar.gz" -OutFile $tarball
}
if ((Get-Sha256 $tarball) -ne $expected) { throw "SHA-256 mismatch for $tarball (expected $expected)" }
Write-Host "Source tarball OK: $expected"

# 2. RedisService.exe: SDK from global.json, packages from packages.lock.json.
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
        Invoke-Native { dotnet publish -c Release -r win-x64 --sc -o $publish -p:RedisVersion=$Version } 'dotnet publish'
    } finally { Pop-Location }
}

# 3. Redis in the pinned MSYS2 environment.
& (Join-Path $PSScriptRoot 'build-msys2.ps1') -Root $msysRoot -Cache $cache -Version $Version `
    -Tarball $tarball -WorkDir $work -PublishDir $publish
$package = if ($NoService) { "$dist-msys2" } else { "$dist-msys2-with-Service" }
& (Join-Path $PSScriptRoot 'check-version-info.ps1') -Dist (Join-Path $work $package) -Version $Version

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
    $report = @("Redis $Version local build", "toolchain.lock sha256 $(Get-Sha256 $lockPath)", '', 'pacman -Q:')
    $report += & (Join-Path $msysRoot 'usr\bin\pacman.exe') -Q
    [IO.File]::WriteAllLines((Join-Path $work 'toolchain-report.txt'), $report)
} finally { Pop-Location }
if ($Guide -and $NoService) { throw '-Guide needs the with-Service package; drop -NoService' }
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

# 5. Configuration guide.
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

# 6. Compare with the published release.
if ($CompareRelease) {
    $releaseDir = Join-Path $downloads "release-$Version"
    New-Item -ItemType Directory -Force -Path $releaseDir | Out-Null
    $zip = Join-Path $releaseDir "$package.zip"
    if (-not (Test-Path -LiteralPath $zip)) {
        Invoke-WebRequest -UseBasicParsing -Uri "https://github.com/$Repo/releases/download/$Version/$package.zip" -OutFile $zip
    }
    $ErrorActionPreference = 'Continue'
    & $python -I (Join-Path $PSScriptRoot 'compare-builds.py') $zip (Join-Path $work $package)
    $ErrorActionPreference = 'Stop'
    if ($LASTEXITCODE -ne 0) { Write-Warning 'Code differs from the release (see above)' }
}
