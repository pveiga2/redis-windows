<#
.SYNOPSIS
  Unpacks the pinned Python (toolchain/toolchain.lock, line python-nuget) and
  returns the path of its python.exe.

.DESCRIPTION
  Python Software Foundation's "python" package on nuget.org is a complete,
  portable 64-bit Python: no installer, no registry, nothing outside -Dir.
  The configuration guide (tools/config-guide) and the CI test helpers run
  with it, on GitHub and on local PCs alike.
#>
param(
    [Parameter(Mandatory = $true)][string]$Dir,
    [Parameter(Mandatory = $true)][string]$Cache,
    [string]$Lock = ''
)

$ErrorActionPreference = 'Stop'
# Set here, not as the param() default: Windows PowerShell 5.1 leaves
# $PSScriptRoot empty in param() defaults when run with -File.
if (-not $Lock) { $Lock = Join-Path $PSScriptRoot '..\toolchain\toolchain.lock' }
$ProgressPreference = 'SilentlyContinue'
[Net.ServicePointManager]::SecurityProtocol = [Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12

$entry = Get-Content -LiteralPath $Lock | Where-Object { $_ -match '^python-nuget\s' } | Select-Object -First 1
if (-not $entry) { throw "$Lock has no python-nuget line" }
$null, $version, $file, $sha256 = $entry -split '\s+'

$Dir = [IO.Path]::GetFullPath($Dir)
$python = Join-Path $Dir 'python.exe'
if (-not (Test-Path -LiteralPath $python)) {
    New-Item -ItemType Directory -Force -Path $Cache | Out-Null
    $package = Join-Path $Cache $file
    if (-not (Test-Path -LiteralPath $package) -or (Get-FileHash -LiteralPath $package -Algorithm SHA256).Hash.ToLower() -ne $sha256) {
        Invoke-WebRequest -UseBasicParsing -Uri "https://api.nuget.org/v3-flatcontainer/python/$version/$file" -OutFile "$package.part"
        $actual = (Get-FileHash -LiteralPath "$package.part" -Algorithm SHA256).Hash.ToLower()
        if ($actual -ne $sha256) { Remove-Item -Force "$package.part"; throw "SHA-256 mismatch for ${file}: expected $sha256, got $actual" }
        Move-Item -Force -LiteralPath "$package.part" -Destination $package
    }
    $staging = "$Dir.extract"
    Remove-Item -Recurse -Force -ErrorAction SilentlyContinue -LiteralPath $staging
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    [IO.Compression.ZipFile]::ExtractToDirectory($package, $staging)
    New-Item -ItemType Directory -Force -Path (Split-Path -Parent $Dir) | Out-Null
    # A half-made folder from an interrupted run would otherwise get the new one moved inside it.
    Remove-Item -Recurse -Force -ErrorAction SilentlyContinue -LiteralPath $Dir
    Move-Item -LiteralPath (Join-Path $staging 'tools') -Destination $Dir
    Remove-Item -Recurse -Force -LiteralPath $staging
}

$reported = (& $python -I -c 'import platform; print(platform.python_version())').Trim()
if ($reported -ne $version) { throw "$python is Python $reported, the lock says $version" }
return $python
