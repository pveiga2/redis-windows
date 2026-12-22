<#
.SYNOPSIS
  Checks the packaged executables: Windows version details, exploit
  protection flags, application manifest, RedisService.exe's version output
  and RedisManager.exe's build details.

.DESCRIPTION
  - Version details (Properties > Details): every Redis exe carries the
    version resource scripts/build-msys2.sh links in (the Redis version as
    file and product version, product name, Redis's copyright line, English
    (United States)); RedisService.exe and RedisManager.exe their own version
    (WindowsToolsVersion in Directory.Build.props) and a product name that says
    which Redis they ship with.
  - Exploit protection flags in the PE header: the Redis exes are marked
    DEP-compatible and are NOT ASLR (MSYS2's fork() emulation, used by BGSAVE,
    needs the exe at the same address in parent and child); RedisService.exe
    has ASLR (high entropy), DEP and Control Flow Guard; RedisManager.exe
    (.NET Framework, no native code, so no Control Flow Guard) ASLR (high
    entropy) and DEP.
  - Every exe embeds app.manifest (asInvoker, Windows 10+, longPathAware)
    and the icon assets/redis-windows.ico; RedisManager.exe its own
    RedisManager\app.manifest, the same but requireAdministrator.
  - "RedisService.exe --version" prints its own version, the Redis version, a
    40-character commit and the SHA-256 of toolchain/toolchain.lock; RedisManager.exe
    (a window program, so read from its metadata) records the same.
  The DLLs are MSYS2's and OpenSSL's own files and are left as they are.
  Prints a table and fails on any mismatch.

.EXAMPLE
  .\scripts\check-exes.ps1 -Dist .\Redis-8.12.2-Windows-x64-msys2-with-Service -Version 8.12.2
#>
param(
    [Parameter(Mandatory = $true)][string]$Dist,
    [Parameter(Mandatory = $true)][string]$Version
)

$ErrorActionPreference = 'Stop'
if ($Version -notmatch '^\d+\.\d+\.\d+$') { throw "Invalid Redis version '$Version'" }

# The language as a code (0409 = English (United States), codepage 04b0 =
# Unicode): FileVersionInfo.Language gives the name in the PC's own language.
if (-not ('VersionInfoCheck.Native' -as [type])) {
    Add-Type -Namespace VersionInfoCheck -Name Native -MemberDefinition @'
[DllImport("version.dll", CharSet = CharSet.Unicode, SetLastError = true)]
public static extern int GetFileVersionInfoSizeW(string file, out int handle);
[DllImport("version.dll", CharSet = CharSet.Unicode, SetLastError = true)]
public static extern bool GetFileVersionInfoW(string file, int handle, int size, IntPtr data);
[DllImport("version.dll", CharSet = CharSet.Unicode)]
public static extern bool VerQueryValueW(IntPtr block, string subBlock, out IntPtr buffer, out int size);
'@
}
if (-not ('ExeCheck.Resources' -as [type])) {
    Add-Type -Namespace ExeCheck -Name Resources -MemberDefinition @'
[DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
public static extern IntPtr LoadLibraryExW(string file, IntPtr reserved, uint flags);
[DllImport("kernel32.dll", SetLastError = true)]
public static extern bool FreeLibrary(IntPtr module);
[DllImport("kernel32.dll", SetLastError = true)]
public static extern IntPtr FindResourceW(IntPtr module, IntPtr name, IntPtr type);
[DllImport("kernel32.dll", SetLastError = true)]
public static extern IntPtr LoadResource(IntPtr module, IntPtr resource);
[DllImport("kernel32.dll", SetLastError = true)]
public static extern IntPtr LockResource(IntPtr data);
[DllImport("kernel32.dll", SetLastError = true)]
public static extern uint SizeofResource(IntPtr module, IntPtr resource);
'@
}

# The embedded application manifest (resource type 24, id 1), or ''.
function Get-Manifest([string]$path) {
    # LOAD_LIBRARY_AS_DATAFILE | LOAD_LIBRARY_AS_IMAGE_RESOURCE: read only, runs nothing.
    $module = [ExeCheck.Resources]::LoadLibraryExW($path, [IntPtr]::Zero, 0x22)
    if ($module -eq [IntPtr]::Zero) { return '' }
    try {
        $resource = [ExeCheck.Resources]::FindResourceW($module, [IntPtr]1, [IntPtr]24)
        if ($resource -eq [IntPtr]::Zero) { return '' }
        $size = [ExeCheck.Resources]::SizeofResource($module, $resource)
        $pointer = [ExeCheck.Resources]::LockResource([ExeCheck.Resources]::LoadResource($module, $resource))
        $bytes = New-Object byte[] $size
        [Runtime.InteropServices.Marshal]::Copy($pointer, $bytes, 0, $size)
        return [Text.Encoding]::UTF8.GetString($bytes)
    } finally {
        [ExeCheck.Resources]::FreeLibrary($module) | Out-Null
    }
}

if (-not ('ExeCheck.Icons' -as [type])) {
    Add-Type -TypeDefinition @'
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
namespace ExeCheck {
public static class Icons {
    delegate bool EnumResNameProc(IntPtr module, IntPtr type, IntPtr name, IntPtr param);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern IntPtr LoadLibraryExW(string file, IntPtr reserved, uint flags);
    [DllImport("kernel32.dll")] static extern bool FreeLibrary(IntPtr module);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    static extern bool EnumResourceNamesW(IntPtr module, IntPtr type, EnumResNameProc callback, IntPtr param);
    [DllImport("kernel32.dll")] static extern IntPtr FindResourceW(IntPtr module, IntPtr name, IntPtr type);
    [DllImport("kernel32.dll")] static extern IntPtr LoadResource(IntPtr module, IntPtr resource);
    [DllImport("kernel32.dll")] static extern IntPtr LockResource(IntPtr data);
    [DllImport("kernel32.dll")] static extern uint SizeofResource(IntPtr module, IntPtr resource);

    // Every resource of one type (3 = RT_ICON images, 14 = RT_GROUP_ICON).
    public static List<byte[]> Resources(string path, int type) {
        var result = new List<byte[]>();
        IntPtr module = LoadLibraryExW(path, IntPtr.Zero, 0x22);
        if (module == IntPtr.Zero) return result;
        try {
            EnumResNameProc callback = (m, t, name, p) => {
                IntPtr resource = FindResourceW(m, name, t);
                if (resource == IntPtr.Zero) return true;
                int size = (int)SizeofResource(m, resource);
                IntPtr data = LockResource(LoadResource(m, resource));
                var bytes = new byte[size];
                Marshal.Copy(data, bytes, 0, size);
                result.Add(bytes);
                return true;
            };
            EnumResourceNamesW(module, (IntPtr)type, callback, IntPtr.Zero);
            GC.KeepAlive(callback);
        } finally {
            FreeLibrary(module);
        }
        return result;
    }
}
}
'@
}

# The images in assets/redis-windows.ico, as Base64 (an exe stores each one
# byte for byte as an RT_ICON resource).
$icoPath = Join-Path $PSScriptRoot '..\assets\redis-windows.ico'
$ico = [IO.File]::ReadAllBytes($icoPath)
$icoImages = @()
for ($i = 0; $i -lt [BitConverter]::ToUInt16($ico, 4); $i++) {
    $size = [BitConverter]::ToInt32($ico, 6 + 16 * $i + 8)
    $offset = [BitConverter]::ToInt32($ico, 6 + 16 * $i + 12)
    $icoImages += [Convert]::ToBase64String($ico, $offset, $size)
}

# DllCharacteristics from the PE optional header.
function Get-DllCharacteristics([string]$path) {
    $bytes = [IO.File]::ReadAllBytes($path)
    $pe = [BitConverter]::ToInt32($bytes, 0x3c)
    if ([BitConverter]::ToUInt32($bytes, $pe) -ne 0x4550) { throw "$path is not a PE file" }
    # Signature (4) + COFF header (20), then DllCharacteristics at offset 70
    # of the optional header (the same for PE32 and PE32+).
    return [BitConverter]::ToUInt16($bytes, $pe + 24 + 70)
}
# A plain hashtable: an [ordered] one would read an int key as a position.
$flagNames = @{ 0x20 = 'HighEntropyASLR'; 0x40 = 'ASLR'; 0x100 = 'DEP'; 0x4000 = 'CFG' }
function Format-Flags([int]$value) {
    (@(0x40, 0x20, 0x100, 0x4000 | Where-Object { $value -band $_ } | ForEach-Object { $flagNames[$_] }) -join ',')
}

function Get-Translation([string]$path) {
    $handle = 0
    $size = [VersionInfoCheck.Native]::GetFileVersionInfoSizeW($path, [ref]$handle)
    if ($size -le 0) { return '' }
    $data = [Runtime.InteropServices.Marshal]::AllocHGlobal($size)
    try {
        if (-not [VersionInfoCheck.Native]::GetFileVersionInfoW($path, 0, $size, $data)) { return '' }
        $buffer = [IntPtr]::Zero
        $length = 0
        if (-not [VersionInfoCheck.Native]::VerQueryValueW($data, '\VarFileInfo\Translation', [ref]$buffer, [ref]$length) -or $length -lt 4) { return '' }
        $language = [Runtime.InteropServices.Marshal]::ReadInt16($buffer, 0) -band 0xffff
        $codepage = [Runtime.InteropServices.Marshal]::ReadInt16($buffer, 2) -band 0xffff
        return '{0:x4}{1:x4}' -f $language, $codepage
    } finally {
        [Runtime.InteropServices.Marshal]::FreeHGlobal($data)
    }
}

$product = "Redis $Version for Windows (redis-windows fork build)"
# RedisService.exe and RedisManager.exe have their own version, not Redis's.
$toolsVersion = "$(([xml](Get-Content -Raw -LiteralPath (Join-Path $PSScriptRoot '..\Directory.Build.props'))).Project.PropertyGroup.WindowsToolsVersion)".Trim()
if ($toolsVersion -notmatch '^\d+\.\d+\.\d+$') { throw "WindowsToolsVersion in Directory.Build.props is '$toolsVersion', not a version like 1.0.0" }
$toolsProduct = "Redis for Windows tools (shipped with Redis $Version)"
$redisExes = [ordered]@{
    'redis-server.exe'    = @{ Description = 'Redis server'; Original = 'redis-server.exe' }
    'redis-sentinel.exe'  = @{ Description = 'Redis server'; Original = 'redis-server.exe' }
    'redis-check-aof.exe' = @{ Description = 'Redis server'; Original = 'redis-server.exe' }
    'redis-check-rdb.exe' = @{ Description = 'Redis server'; Original = 'redis-server.exe' }
    'redis-cli.exe'       = @{ Description = 'Redis command line client'; Original = 'redis-cli.exe' }
    'redis-benchmark.exe' = @{ Description = 'Redis benchmark tool'; Original = 'redis-benchmark.exe' }
}

$failures = @()
$rows = @()
$exes = Get-ChildItem -LiteralPath $Dist -File -Filter '*.exe' | Sort-Object Name
foreach ($exe in $exes) {
    $info = [Diagnostics.FileVersionInfo]::GetVersionInfo($exe.FullName)
    $translation = Get-Translation $exe.FullName
    $flags = Get-DllCharacteristics $exe.FullName
    $manifest = Get-Manifest $exe.FullName
    # Icon: every image of assets/redis-windows.ico, in one icon group.
    $groups = [ExeCheck.Icons]::Resources($exe.FullName, 14)
    $images = @([ExeCheck.Icons]::Resources($exe.FullName, 3) | ForEach-Object { [Convert]::ToBase64String($_) })
    $missing = @($icoImages | Where-Object { $images -notcontains $_ }).Count
    $rows += [pscustomobject]@{
        File = $exe.Name; Description = $info.FileDescription; FileVersion = $info.FileVersion
        ProductVersion = $info.ProductVersion; Product = $info.ProductName; Language = $translation
        Original = $info.OriginalFilename; Copyright = $info.LegalCopyright; Protection = (Format-Flags $flags)
        Icon = $(if ($missing -eq 0) { 'redis-windows.ico' } else { 'missing' })
        Manifest = $(if ($manifest -match 'longPathAware') { 'app.manifest' } elseif ($manifest) { 'other' } else { 'none' })
    }

    if ($groups.Count -ne 1 -or $missing -gt 0) {
        $failures += "$($exe.Name): $($groups.Count) icon groups, $missing of the $($icoImages.Count) images of redis-windows.ico missing"
    }

    # Manifest: ours, not MSYS2's or .NET's default one. RedisManager.exe
    # installs and controls services, so it asks for administrator rights.
    $level = if ($exe.Name -eq 'RedisManager.exe') { 'level="requireAdministrator"' } else { 'level="asInvoker"' }
    foreach ($needle in $level, '{8e0f7a12-bfb3-4fe8-b9a5-48fd50a15a9a}', '<ws2:longPathAware>true</ws2:longPathAware>') {
        if (-not $manifest.Contains($needle)) { $failures += "$($exe.Name): embedded manifest lacks $needle" }
    }

    $expect = @{}
    if ($redisExes.Contains($exe.Name)) {
        $want = $redisExes[$exe.Name]
        $expect = [ordered]@{
            FileDescription = $want.Description; OriginalFilename = $want.Original
            FileVersion = $Version; ProductVersion = $Version; ProductName = $product
            FileVersionNumber = "$Version.0"; ProductVersionNumber = "$Version.0"; Translation = '040904b0'
        }
        if ($info.LegalCopyright -notlike '*Redis Ltd*') { $failures += "$($exe.Name): copyright is '$($info.LegalCopyright)'" }
        # DEP marked; ASLR must stay off for MSYS2's fork() emulation.
        if (($flags -band 0x100) -eq 0) { $failures += "$($exe.Name): not marked DEP-compatible (NX)" }
        if (($flags -band 0x60) -ne 0) { $failures += "$($exe.Name): ASLR is on ($(Format-Flags $flags)), which breaks MSYS2's fork() (BGSAVE)" }
    } elseif ($exe.Name -eq 'RedisService.exe') {
        $expect = [ordered]@{
            FileDescription = 'Redis Windows service'; FileVersion = "$toolsVersion.0"; ProductVersion = $toolsVersion
            ProductName = $toolsProduct; FileVersionNumber = "$toolsVersion.0"
        }
        foreach ($bit in 0x20, 0x40, 0x100, 0x4000) {
            if (($flags -band $bit) -eq 0) { $failures += "$($exe.Name): $($flagNames[$bit]) is off" }
        }

        # Version output: own version, Redis version, commit, toolchain lock hash.
        $lock = Join-Path $PSScriptRoot '..\toolchain\toolchain.lock'
        $lockHash = (Get-FileHash -LiteralPath $lock -Algorithm SHA256).Hash.ToLower()
        # Continue: Windows PowerShell 5.1 would stop on any line it writes to stderr.
        $ErrorActionPreference = 'Continue'
        $versionText = (& $exe.FullName --version 2>&1 | ForEach-Object { "$_" } | Out-String)
        $ErrorActionPreference = 'Stop'
        Write-Host $versionText
        if ($versionText -notmatch "(?m)^RedisService $([regex]::Escape($toolsVersion))\s*$") { $failures += "RedisService.exe --version: no 'RedisService $toolsVersion'" }
        if ($versionText -notmatch "(?m)^Shipped with:\s+Redis $([regex]::Escape($Version))\s*$") { $failures += "RedisService.exe --version: no 'Shipped with: Redis $Version'" }
        if ($versionText -notmatch "(?m)^redis-server:\s+Redis server v=$([regex]::Escape($Version)) ") { $failures += "RedisService.exe --version: redis-server.exe does not report $Version" }
        if ($versionText -notmatch '(?m)^Build commit:\s+([0-9a-f]{40})\s*$') { $failures += 'RedisService.exe --version: no 40-character build commit' }
        elseif ($env:GITHUB_SHA -and $Matches[1] -ne $env:GITHUB_SHA) { $failures += "RedisService.exe --version: build commit $($Matches[1]), expected GITHUB_SHA $env:GITHUB_SHA" }
        if ($versionText -notmatch "(?m)^Toolchain lock:\s+sha256 $lockHash\s*$") { $failures += "RedisService.exe --version: toolchain lock hash is not $lockHash" }
    } elseif ($exe.Name -eq 'RedisManager.exe') {
        $expect = [ordered]@{
            FileDescription = 'Redis service manager'; OriginalFilename = 'RedisManager.exe'; FileVersion = "$toolsVersion.0"
            ProductVersion = $toolsVersion; ProductName = $toolsProduct; FileVersionNumber = "$toolsVersion.0"
        }
        # .NET Framework code is IL only: Control Flow Guard does not apply.
        foreach ($bit in 0x20, 0x40, 0x100) {
            if (($flags -band $bit) -eq 0) { $failures += "$($exe.Name): $($flagNames[$bit]) is off" }
        }

        # Build details: AssemblyMetadata attributes, stored as length-prefixed
        # UTF-8 strings (key, then value). Read from the file: running a window
        # program here would open a window, and loading it would lock the file.
        $lock = Join-Path $PSScriptRoot '..\toolchain\toolchain.lock'
        $lockHash = (Get-FileHash -LiteralPath $lock -Algorithm SHA256).Hash.ToLower()
        $text = [Text.Encoding]::GetEncoding(28591).GetString([IO.File]::ReadAllBytes($exe.FullName))
        $metadata = @{}
        foreach ($m in [regex]::Matches($text, '(RedisVersion|BuildCommit|ToolchainLockSha256)([\x00-\x7f])')) {
            $length = [int][char]$m.Groups[2].Value
            $start = $m.Index + $m.Length
            if ($start + $length -le $text.Length -and -not $metadata.ContainsKey($m.Groups[1].Value)) {
                $value = $text.Substring($start, $length)
                if ($value -match '^[0-9a-f.]+$') { $metadata[$m.Groups[1].Value] = $value }
            }
        }
        Write-Host "RedisManager.exe build details: Redis $($metadata['RedisVersion']), commit $($metadata['BuildCommit']), toolchain lock $($metadata['ToolchainLockSha256'])"
        if ($metadata['RedisVersion'] -ne $Version) { $failures += "RedisManager.exe: Redis version is '$($metadata['RedisVersion'])', expected $Version" }
        if ($metadata['BuildCommit'] -notmatch '^[0-9a-f]{40}$') { $failures += 'RedisManager.exe: no 40-character build commit' }
        elseif ($env:GITHUB_SHA -and $metadata['BuildCommit'] -ne $env:GITHUB_SHA) { $failures += "RedisManager.exe: build commit $($metadata['BuildCommit']), expected GITHUB_SHA $env:GITHUB_SHA" }
        if ($metadata['ToolchainLockSha256'] -ne $lockHash) { $failures += "RedisManager.exe: toolchain lock hash is not $lockHash" }
    } else {
        $failures += "$($exe.Name): unexpected exe, no version details defined for it"
        continue
    }
    $actual = @{
        FileDescription = $info.FileDescription; OriginalFilename = $info.OriginalFilename
        FileVersion = $info.FileVersion; ProductVersion = $info.ProductVersion; ProductName = $info.ProductName
        FileVersionNumber = '{0}.{1}.{2}.{3}' -f $info.FileMajorPart, $info.FileMinorPart, $info.FileBuildPart, $info.FilePrivatePart
        ProductVersionNumber = '{0}.{1}.{2}.{3}' -f $info.ProductMajorPart, $info.ProductMinorPart, $info.ProductBuildPart, $info.ProductPrivatePart
        Translation = $translation
    }
    foreach ($key in $expect.Keys) {
        if ($actual[$key] -ne $expect[$key]) { $failures += "$($exe.Name): $key is '$($actual[$key])', expected '$($expect[$key])'" }
    }
}
foreach ($name in $redisExes.Keys) {
    if (-not (Test-Path -LiteralPath (Join-Path $Dist $name))) { $failures += "$name is missing" }
}

$rows | Format-List | Out-String -Width 200 | Write-Host
if ($failures) {
    $failures | ForEach-Object { Write-Host "FAIL $_" }
    throw "Version details check failed ($($failures.Count) problems)"
}
Write-Host "Version details OK for $($exes.Count) exes"
