<#
.SYNOPSIS
  Creates (or checks) the pinned MSYS2 build environment described in
  toolchain/toolchain.lock.

.DESCRIPTION
  Used by both the GitHub release build and local builds, so they compile with
  the same packages:
    1. Downloads the pinned MSYS2 installer and checks its SHA-256.
    2. Extracts it into -Root and starts MSYS2 once (first-run setup).
    3. Downloads every locked package the installer doesn't already have at the
       locked version, checks each SHA-256, and installs them with `pacman -U`.
       Nothing is ever installed from the live MSYS2 repositories.
    4. Compares `pacman -Q` with the lock: same packages, same versions, nothing
       extra. Any difference stops the build.
  If -Root already exists, only step 4 runs.

  Everything stays inside -Root and -Cache.

.PARAMETER Root
  Folder for the MSYS2 environment (it will contain usr\bin\bash.exe).
.PARAMETER Cache
  Folder for downloaded files (installer and packages). Reused between runs;
  files are re-checked against the lock every time.
.PARAMETER Lock
  Path of toolchain.lock. Defaults to the one in this repository.
#>
param(
    [Parameter(Mandatory = $true)][string]$Root,
    [Parameter(Mandatory = $true)][string]$Cache,
    [string]$Lock = ''
)

$ErrorActionPreference = 'Stop'
# Set here, not as the param() default: Windows PowerShell 5.1 leaves
# $PSScriptRoot empty in param() defaults when run with -File.
if (-not $Lock) { $Lock = Join-Path $PSScriptRoot '..\toolchain\toolchain.lock' }
$ProgressPreference = 'SilentlyContinue'   # Invoke-WebRequest is very slow with the progress bar
[Net.ServicePointManager]::SecurityProtocol = [Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12

$PackageMirrors = @(
    'https://repo.msys2.org/msys/x86_64'
    'https://mirror.msys2.org/msys/x86_64'
    'https://ftp2.osuosl.org/pub/msys2/msys/x86_64'
    'https://mirrors.dotsrc.org/msys2/msys/x86_64'
)

function Read-Lock([string]$path) {
    $result = @{ Packages = [ordered]@{}; Installer = $null; MSystem = $null }
    foreach ($raw in Get-Content -LiteralPath $path) {
        $line = $raw.Trim()
        if ($line -eq '' -or $line.StartsWith('#')) { continue }
        $f = $line -split '\s+'
        switch ($f[0]) {
            'msystem' { $result.MSystem = $f[1] }
            'msys2-installer' { $result.Installer = @{ Tag = $f[1]; File = $f[2]; Sha256 = $f[3] } }
            'msys2-package' { $result.Packages[$f[1]] = @{ Version = $f[2]; File = $f[3]; Sha256 = $f[4] } }
        }
    }
    if (-not $result.Installer -or -not $result.MSystem -or $result.Packages.Count -eq 0) {
        throw "$path has no msystem, msys2-installer or msys2-package lines"
    }
    return $result
}

function Get-Sha256([string]$path) { (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToLower() }

# Downloads $urls[0], or the next one if it fails, to $dest unless a file with
# the right hash is already there. Always checks the hash.
function Get-Pinned([string[]]$urls, [string]$dest, [string]$sha256) {
    if ((Test-Path -LiteralPath $dest) -and (Get-Sha256 $dest) -eq $sha256) { return }
    $tmp = "$dest.part"
    foreach ($url in $urls) {
        try {
            Invoke-WebRequest -Uri $url -OutFile $tmp -UseBasicParsing
            $actual = Get-Sha256 $tmp
            if ($actual -eq $sha256) { Move-Item -Force -LiteralPath $tmp -Destination $dest; return }
            Write-Warning "SHA-256 mismatch for $url (expected $sha256, got $actual)"
        } catch {
            Write-Warning "Download failed: $url ($($_.Exception.Message))"
        }
        Remove-Item -Force -ErrorAction SilentlyContinue -LiteralPath $tmp
    }
    throw "Could not download $(Split-Path -Leaf $dest) with SHA-256 $sha256"
}

function Invoke-Msys([string]$command) {
    $env:MSYSTEM = 'MSYS'
    $env:MSYS2_PATH_TYPE = 'minimal'
    $env:CHERE_INVOKING = '1'
    # Windows PowerShell 5.1 turns a native program's stderr into errors when
    # output is captured; only the exit code decides here.
    $ErrorActionPreference = 'Continue'
    & (Join-Path $Root 'usr\bin\bash.exe') -lc $command 2>&1 | ForEach-Object { "$_" }
    $ErrorActionPreference = 'Stop'
    if ($LASTEXITCODE -ne 0) { throw "MSYS2 command failed ($LASTEXITCODE): $command" }
}

function Get-Installed {
    $installed = [ordered]@{}
    # Without a configuration file: -Q only reads what is installed, and pacman
    # would warn about every repository whose database was removed (below).
    foreach ($line in (& (Join-Path $Root 'usr\bin\pacman.exe') --config /dev/null -Q)) {
        $name, $version = $line -split ' '
        $installed[$name] = $version
    }
    if ($LASTEXITCODE -ne 0) { throw 'pacman -Q failed' }
    return $installed
}

function Assert-MatchesLock($pins) {
    $installed = Get-Installed
    $problems = @()
    foreach ($name in $pins.Packages.Keys) {
        $want = $pins.Packages[$name].Version
        if (-not $installed.Contains($name)) { $problems += "missing  $name $want" }
        elseif ($installed[$name] -ne $want) { $problems += "version  $name $($installed[$name]) (lock: $want)" }
    }
    foreach ($name in $installed.Keys) {
        if (-not $pins.Packages.Contains($name)) { $problems += "extra    $name $($installed[$name])" }
    }
    if ($problems) {
        $problems | ForEach-Object { Write-Host "  $_" }
        throw "MSYS2 at $Root does not match $Lock ($($problems.Count) differences). Delete the folder to recreate it."
    }
    Write-Host "MSYS2 at $Root matches the lock: $($installed.Count) packages, same versions."
}

# Not $lock: PowerShell names are case-insensitive, and the [string] $Lock
# parameter would turn the table into a string.
$pins = Read-Lock $Lock
$Root = [IO.Path]::GetFullPath($Root)
$Cache = [IO.Path]::GetFullPath($Cache)
New-Item -ItemType Directory -Force -Path $Cache | Out-Null

if (Test-Path -LiteralPath (Join-Path $Root 'usr\bin\bash.exe')) {
    Assert-MatchesLock $pins
    return
}
if (Test-Path -LiteralPath $Root) { throw "$Root exists but has no MSYS2 in it; remove it first" }

# 1. Installer (7-Zip self-extracting archive of the msys64 folder).
$installer = Join-Path $Cache $pins.Installer.File
Get-Pinned @("https://github.com/msys2/msys2-installer/releases/download/$($pins.Installer.Tag)/$($pins.Installer.File)") $installer $pins.Installer.Sha256

# 2. Extract to a sibling folder, then move msys64 into place.
$parent = Split-Path -Parent $Root
New-Item -ItemType Directory -Force -Path $parent | Out-Null
$staging = Join-Path $parent ("msys2-extract-" + [Guid]::NewGuid().ToString('N').Substring(0, 8))
& $installer -y "-o$staging" | Out-Null
if ($LASTEXITCODE -ne 0) { throw "Extracting $installer failed ($LASTEXITCODE)" }
Move-Item -LiteralPath (Join-Path $staging 'msys64') -Destination $Root
Remove-Item -Recurse -Force -LiteralPath $staging
# No repository databases: if a locked package needed something not in the
# lock, pacman must fail instead of fetching it from a live repository.
Remove-Item -Force -ErrorAction SilentlyContinue -Path (Join-Path $Root 'var\lib\pacman\sync\*')

# First start: creates the home folder and the pacman keyring.
Invoke-Msys 'true'

# 3. Locked packages the installer doesn't already have at the locked version.
$installed = Get-Installed
$needed = @($pins.Packages.Keys | Where-Object { $installed[$_] -ne $pins.Packages[$_].Version })
$pkgDir = Join-Path $Root 'var\cache\pacman\pkg'
New-Item -ItemType Directory -Force -Path $pkgDir | Out-Null
$files = @()
foreach ($name in $needed) {
    $p = $pins.Packages[$name]
    $cached = Join-Path $Cache $p.File
    Get-Pinned ($PackageMirrors | ForEach-Object { "$_/$([Uri]::EscapeDataString($p.File))" }) $cached $p.Sha256
    Copy-Item -Force -LiteralPath $cached -Destination $pkgDir
    $files += "/var/cache/pacman/pkg/$($p.File)"
}
if ($files) {
    Write-Host "Installing $($files.Count) locked packages over the base installation"
    # -U with local files only: pacman never contacts a repository here.
    Invoke-Msys ("pacman -U --noconfirm --overwrite '*' " + (($files | ForEach-Object { "'$_'" }) -join ' '))
    Invoke-Msys 'pacman -Scc --noconfirm >/dev/null'
}

# 4.
Assert-MatchesLock $pins
