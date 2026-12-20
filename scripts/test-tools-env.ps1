<#
.SYNOPSIS
  Unpacks the tools Redis's test suite needs (toolchain/test-tools.lock: Tcl and
  procps) into -Dir.

.DESCRIPTION
  Nothing is installed: the packages are checked by SHA-256 and unpacked into a
  folder of their own. The pinned build environment (-MsysRoot) stays as it is;
  it only lends its bsdtar and, at run time, its DLLs.
#>
param(
    [Parameter(Mandatory = $true)][string]$Dir,
    [Parameter(Mandatory = $true)][string]$Cache,
    [Parameter(Mandatory = $true)][string]$MsysRoot,
    [string]$Lock = ''
)

$ErrorActionPreference = 'Stop'
# Set here, not as the param() default: Windows PowerShell 5.1 leaves
# $PSScriptRoot empty in param() defaults when run with -File.
if (-not $Lock) { $Lock = Join-Path $PSScriptRoot '..\toolchain\test-tools.lock' }
$ProgressPreference = 'SilentlyContinue'
[Net.ServicePointManager]::SecurityProtocol = [Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12

$Dir = [IO.Path]::GetFullPath($Dir)
if (Test-Path -LiteralPath (Join-Path $Dir 'bin\ps.exe')) { return }

$staging = "$Dir.extract"
Remove-Item -Recurse -Force -ErrorAction SilentlyContinue -LiteralPath $staging
New-Item -ItemType Directory -Force -Path $Cache, $staging | Out-Null
$entries = @(Get-Content -LiteralPath $Lock | Where-Object { $_ -match '^msys2-package\s' })
if (-not $entries) { throw "$Lock has no msys2-package lines" }
foreach ($entry in $entries) {
    $null, $name, $version, $file, $sha256 = $entry -split '\s+'
    $package = Join-Path $Cache $file
    if (-not (Test-Path -LiteralPath $package) -or (Get-FileHash -LiteralPath $package -Algorithm SHA256).Hash.ToLower() -ne $sha256) {
        Invoke-WebRequest -UseBasicParsing -Uri "https://repo.msys2.org/msys/x86_64/$file" -OutFile "$package.part"
        $actual = (Get-FileHash -LiteralPath "$package.part" -Algorithm SHA256).Hash.ToLower()
        if ($actual -ne $sha256) { Remove-Item -Force "$package.part"; throw "SHA-256 mismatch for ${file}: expected $sha256, got $actual" }
        Move-Item -Force -LiteralPath "$package.part" -Destination $package
    }
    & (Join-Path $MsysRoot 'usr\bin\bsdtar.exe') -xf $package.Replace('\', '/') -C $staging.Replace('\', '/') usr
    if ($LASTEXITCODE -ne 0) { throw "Unpacking $file failed ($LASTEXITCODE)" }
}
# The tests call `ps -o`, which MSYS2's own ps doesn't know; procps does, but
# its package calls the program procps.exe. This folder goes first on PATH.
$bin = Join-Path $staging 'bin'
New-Item -ItemType Directory -Force -Path $bin | Out-Null
Copy-Item (Join-Path $staging 'usr\bin\procps.exe') (Join-Path $bin 'ps.exe')
Copy-Item (Join-Path $staging 'usr\bin\*.dll'), (Join-Path $staging 'usr\bin\tclsh*.exe') $bin
# A half-made folder from an interrupted run would otherwise get the new one moved inside it.
Remove-Item -Recurse -Force -ErrorAction SilentlyContinue -LiteralPath $Dir
Move-Item -LiteralPath $staging -Destination $Dir
