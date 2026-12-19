<#
.SYNOPSIS
    Publishes the pages in docs/wiki to the repository's GitHub wiki.

.DESCRIPTION
    The wiki pages are kept in this repository under docs/wiki, one Markdown
    file per page (Home.md is the start page), and change through normal pull
    requests. This script copies them into a local clone of the wiki
    repository (<repo>.wiki.git), shows what changes, and after you confirm,
    commits and pushes.

    It uses your normal git and SSH setup, so you type your SSH key's
    passphrase if it has one. No token or other credential is stored.

    Pages that exist only on the wiki (made on the website) are left alone
    and listed; pass -Prune to delete them.

.EXAMPLE
    .\scripts\publish-wiki.ps1
    .\scripts\publish-wiki.ps1 -DryRun
    .\scripts\publish-wiki.ps1 -Prune -Yes
#>
param(
    # owner/repo whose wiki to publish to
    [string]$Repo = 'pveiga2/redis-windows',
    # Local clone of the wiki. Created on first use, next to this checkout.
    [string]$WikiDir = '',
    # Author of the wiki commit. The default keeps your real email private.
    [string]$AuthorName = 'pvm',
    [string]$AuthorEmail = '64362156+pveiga2@users.noreply.github.com',
    # Delete wiki pages that are not in docs/wiki.
    [switch]$Prune,
    # Show what would change, then stop without committing or pushing.
    [switch]$DryRun,
    # Do not ask before committing and pushing.
    [switch]$Yes
)

$ErrorActionPreference = 'Stop'

# git's exit code decides. Output is not redirected, so ssh can still ask for
# the key passphrase on the console.
function Invoke-Git {
    & git @args
    if ($LASTEXITCODE -ne 0) { throw "git $($args -join ' ') failed ($LASTEXITCODE)" }
}

if (-not (Get-Command git -ErrorAction SilentlyContinue)) { throw 'git not found' }

$checkout = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$source = Join-Path $checkout 'docs\wiki'
if (-not (Test-Path (Join-Path $source 'Home.md'))) { throw "No Home.md in $source" }
if (-not $WikiDir) { $WikiDir = "$checkout.wiki" }

$sourceCommit = (& git -C $checkout rev-parse --short HEAD)
if ($LASTEXITCODE -ne 0) { throw "$checkout is not a git checkout" }
$dirty = (& git -C $checkout status --porcelain -- docs/wiki)
if ($dirty) { Write-Warning "docs/wiki has uncommitted changes; they are published as they are on disk" }

# --- 1. Clone or update the wiki ---------------------------------------------
if (-not (Test-Path (Join-Path $WikiDir '.git'))) {
    Write-Output "Cloning the wiki of $Repo into $WikiDir"
    Invoke-Git clone -q "git@github.com:$Repo.wiki.git" $WikiDir
} else {
    if (& git -C $WikiDir status --porcelain) { throw "$WikiDir has uncommitted changes; commit or discard them first" }
    Write-Output "Updating $WikiDir"
    Invoke-Git -C $WikiDir pull -q --ff-only
}
# Copy files byte for byte: no line-ending conversion in the wiki clone.
Invoke-Git -C $WikiDir config core.autocrlf false

# --- 2. Copy the pages ---------------------------------------------------------
$pages = @(Get-ChildItem -LiteralPath $source -Recurse -File)
foreach ($page in $pages) {
    $relative = $page.FullName.Substring($source.Length).TrimStart('\', '/')
    $target = Join-Path $WikiDir $relative
    New-Item -ItemType Directory -Force -Path (Split-Path $target) | Out-Null
    Copy-Item -LiteralPath $page.FullName -Destination $target -Force
}
$wanted = @($pages | ForEach-Object { $_.FullName.Substring($source.Length).TrimStart('\', '/').Replace('\', '/') })
$onWiki = @(& git -C $WikiDir ls-files)
$extra = @($onWiki | Where-Object { $wanted -notcontains $_ })
if ($extra.Count -gt 0) {
    if ($Prune) {
        foreach ($file in $extra) { Invoke-Git -C $WikiDir rm -q -- $file }
    } else {
        Write-Output "On the wiki but not in docs/wiki (kept; -Prune deletes them):"
        $extra | ForEach-Object { Write-Output "  $_" }
    }
}

# --- 3. Show, confirm, commit, push --------------------------------------------
Invoke-Git -C $WikiDir add -A
if (-not (& git -C $WikiDir status --porcelain)) {
    Write-Output "The wiki already matches docs/wiki at $sourceCommit; nothing to publish."
    exit 0
}
Write-Output ''
Invoke-Git -C $WikiDir --no-pager diff --cached --stat
if ($DryRun) {
    Invoke-Git -C $WikiDir reset -q --hard
    Write-Output 'Dry run: nothing committed or pushed.'
    exit 0
}
if (-not $Yes) {
    $answer = Read-Host 'Publish these changes to the public wiki? (y/n)'
    if ($answer -notmatch '^(y|yes)$') {
        Invoke-Git -C $WikiDir reset -q --hard
        Write-Output 'Cancelled: nothing committed or pushed.'
        exit 1
    }
}
$author = "$AuthorName <$AuthorEmail>"
Invoke-Git -C $WikiDir -c "user.name=$AuthorName" -c "user.email=$AuthorEmail" commit -q --author=$author -m "Sync from docs/wiki at $sourceCommit"
Invoke-Git -C $WikiDir push -q origin HEAD
Write-Output "Published docs/wiki at $sourceCommit to https://github.com/$Repo/wiki"
