<#
.SYNOPSIS
  Works out the tag of the next release, <Redis version>-r<N>, and checks that
  RedisService.exe and RedisManager.exe got a new version if they changed.

.DESCRIPTION
  N counts the releases of one Redis version: 8.12.3-r1 is the first one with
  Redis 8.12.3, 8.12.3-r2 the next one, for example with only RedisService.exe and
  RedisManager.exe updated. 8.12.2 was published before this scheme, without a
  number, and counts as the first release of Redis 8.12.2, so 8.12.2-r2 follows it.

  Compares this commit with the newest release: if a source file of
  RedisService.exe or RedisManager.exe changed and WindowsToolsVersion in
  Directory.Build.props is not higher than it was there, the release would ship
  two different programs under one version, so it stops.

  Used by the release workflow. Needs the GitHub CLI (gh) and git; changes
  nothing but the local copy of the newest release's tag.

.OUTPUTS
  An object with Tag (8.12.2-r2), Number (2), ToolsVersion (1.0.0) and
  PreviousTag (the newest release, or '' if there is none).
#>
param(
    [Parameter(Mandatory = $true)][string]$Version,
    [string]$Repo = 'pveiga2/redis-windows'
)

$ErrorActionPreference = 'Stop'
if ($Version -notmatch '^\d+\.\d+\.\d+$') { throw "Invalid Redis version '$Version'" }
$repoRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))

function Read-ToolsVersion([string]$props) {
    $value = "$(([xml]$props).Project.PropertyGroup.WindowsToolsVersion)".Trim()
    if ($value -notmatch '^\d+\.\d+\.\d+$') { throw "WindowsToolsVersion in Directory.Build.props is '$value', not a version like 1.0.0" }
    return $value
}
$toolsVersion = Read-ToolsVersion (Get-Content -Raw -LiteralPath (Join-Path $repoRoot 'Directory.Build.props'))

# Tags starting with this version; the pattern leaves out 8.12.20 for 8.12.2.
$refs = @(gh api "repos/$Repo/git/matching-refs/tags/$Version" --jq '.[].ref')
if ($LASTEXITCODE -ne 0) { throw 'Cannot list the existing tags' }
$last = 0
foreach ($ref in $refs) {
    if ($ref -notmatch "^refs/tags/$([regex]::Escape($Version))(?:-r(\d+))?$") { continue }
    $number = if ($Matches[1]) { [int]$Matches[1] } else { 1 }
    if ($number -gt $last) { $last = $number }
}

$previous = @(gh api "repos/$Repo/releases?per_page=100" --jq '[.[] | select(.draft | not)] | sort_by(.published_at) | last | .tag_name // empty')
if ($LASTEXITCODE -ne 0) { throw 'Cannot list the existing releases' }
$previous = "$previous".Trim()
if ($previous) {
    git -C $repoRoot fetch --quiet --depth 1 origin "+refs/tags/${previous}:refs/tags/$previous"
    if ($LASTEXITCODE -ne 0) { throw "Cannot fetch the tag $previous" }
    # Everything that goes into the two programs.
    $sources = 'RedisService.csproj', 'Program.cs', 'BuildInfo.cs', 'CommandLine', 'Logging', 'Native', 'Service',
        'RedisManager', 'app.manifest', 'assets', 'global.json', 'packages.lock.json'
    $changed = @(git -C $repoRoot diff --name-only $previous HEAD -- $sources)
    if ($LASTEXITCODE -ne 0) { throw "Cannot compare with $previous" }
    $hadVersion = git -C $repoRoot ls-tree --name-only $previous -- Directory.Build.props
    if ($changed -and $hadVersion) {
        $before = Read-ToolsVersion ((git -C $repoRoot show "${previous}:Directory.Build.props") -join "`n")
        if ([version]$toolsVersion -le [version]$before) {
            throw "RedisService.exe or RedisManager.exe changed since release $previous ($($changed -join ', ')), but their version is $toolsVersion and was $before there. Raise WindowsToolsVersion in Directory.Build.props first."
        }
    }
}

[pscustomobject]@{ Tag = "$Version-r$($last + 1)"; Number = $last + 1; ToolsVersion = $toolsVersion; PreviousTag = $previous }
