<#
.SYNOPSIS
  Checks the Windows version details (Properties > Details) of the packaged
  executables.

.DESCRIPTION
  Every Redis exe must carry the version resource that scripts/build-msys2.sh
  links in: the Redis version as file and product version, the product name,
  Redis's copyright line and English (United States) as the language.
  RedisService.exe, when present, must carry the same versions and product
  name (set in RedisService.csproj). The DLLs are MSYS2's and OpenSSL's own
  files and are left as they are. Prints a table and fails on any mismatch.

.EXAMPLE
  .\scripts\check-version-info.ps1 -Dist .\Redis-8.12.2-Windows-x64-msys2-with-Service -Version 8.12.2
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
    $rows += [pscustomobject]@{
        File = $exe.Name; Description = $info.FileDescription; FileVersion = $info.FileVersion
        ProductVersion = $info.ProductVersion; Product = $info.ProductName; Language = $translation
        Original = $info.OriginalFilename; Copyright = $info.LegalCopyright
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
    } elseif ($exe.Name -eq 'RedisService.exe') {
        $expect = [ordered]@{
            FileDescription = 'Redis Windows service'; FileVersion = "$Version.0"; ProductVersion = $Version
            ProductName = $product; FileVersionNumber = "$Version.0"
        }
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
