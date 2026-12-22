<#
.SYNOPSIS
    Checks a published release and signs its SHA256SUMS with your SSH key.

.DESCRIPTION
    Run this on your own PC after the release workflow has published a release.
    It downloads SHA256SUMS and every zip it lists from the release, checks every hash
    (the zips and every exe and dll inside them), checks GitHub's build
    provenance with `gh attestation verify` when the GitHub CLI is installed,
    and only then signs SHA256SUMS with `ssh-keygen -Y sign -n file`.

    The signature is then verified against the public keys GitHub lists for
    the repository owner (https://github.com/<owner>.keys), exactly as anyone
    else would verify it. Your private key never leaves this PC: only
    SHA256SUMS.sig is uploaded, and only with -Upload.

.EXAMPLE
    .\scripts\sign-release.ps1 -Tag 8.12.2-r2
    .\scripts\sign-release.ps1 -Tag 8.12.2-r2 -KeyFile E:\keys\id_ed25519 -Upload
    .\scripts\sign-release.ps1 -Repo pveiga2/phpredis-windows -Tag 6.3.0-php8.5-r1 -Upload
#>
param(
    # Release tag, e.g. 8.12.2-r2 (or 6.3.0-php8.5-r1 for phpredis-windows)
    [Parameter(Mandatory = $true)][string]$Tag,
    # owner/repo of the release
    [string]$Repo = 'pveiga2/redis-windows',
    # Private SSH key to sign with. Its public key must be on your GitHub
    # account (Settings > SSH and GPG keys) so others can verify.
    [string]$KeyFile = (Join-Path $HOME '.ssh\id_ed25519'),
    # Where the downloads, SHA256SUMS.sig and allowed_signers go. Default:
    # _downloads\signed-<tag> in the folder that holds this checkout (the
    # workspace build-local.ps1 uses), never inside the checkout itself.
    [string]$OutDir = '',
    # Attach SHA256SUMS.sig to the release with the GitHub CLI (gh).
    [switch]$Upload
)

$ErrorActionPreference = 'Stop'
# Set here, not as the param() default: Windows PowerShell 5.1 leaves
# $PSScriptRoot empty in param() defaults when run with -File.
if (-not $OutDir) { $OutDir = Join-Path (Split-Path -Parent (Split-Path -Parent $PSScriptRoot)) "_downloads\signed-$Tag" }
$ProgressPreference = 'SilentlyContinue'  # Invoke-WebRequest is slow with it
[Net.ServicePointManager]::SecurityProtocol = [Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12

# Redis releases are tagged like 8.12.2-r2 (the first one was just 8.12.2);
# other repositories (for example
# phpredis-windows, 6.3.0-php8.5-r1) use their own scheme. The tag goes into
# a URL and a folder name, so only plain characters are accepted.
if ($Repo -eq 'pveiga2/redis-windows' -and $Tag -notmatch '^\d+\.\d+\.\d+(-r[1-9]\d*)?$') { throw "Tag '$Tag' is not a release tag like 8.12.2-r2" }
if ($Tag -notmatch '^[0-9A-Za-z][0-9A-Za-z._-]*$' -or $Tag -match '\.\.') { throw "Tag '$Tag' is not a usable release tag" }
if ($Repo -notmatch '^[0-9A-Za-z_.-]+/[0-9A-Za-z_.-]+$') { throw "Repo '$Repo' is not in the form owner/name" }
if (-not (Test-Path $KeyFile)) { throw "SSH key not found: $KeyFile (pass -KeyFile)" }
if (-not (Get-Command ssh-keygen -ErrorAction SilentlyContinue)) { throw 'ssh-keygen not found (Windows OpenSSH client or Git for Windows provides it)' }

$owner = $Repo.Split('/')[0]
$base = "https://github.com/$Repo/releases/download/$Tag"
New-Item -ItemType Directory -Path $OutDir -Force | Out-Null
$OutDir = (Resolve-Path $OutDir).Path
$sums = Join-Path $OutDir 'SHA256SUMS'
$sig = "$sums.sig"

# --- 1. Download SHA256SUMS and the zips it lists -----------------------------
Write-Output "Downloading release $Tag of $Repo to $OutDir"
Invoke-WebRequest -Uri "$base/SHA256SUMS" -OutFile $sums -UseBasicParsing
$entries = foreach ($line in Get-Content $sums) {
    if (-not $line.Trim()) { continue }
    $hash, $name = $line -split '  ', 2
    if ($hash -notmatch '^[0-9a-f]{64}$' -or -not $name -or $name -match '\.\.|^[\\/]|:') { throw "Unexpected line in SHA256SUMS: $line" }
    [pscustomobject]@{ Hash = $hash; Name = $name }
}
$zips = @($entries | Where-Object { $_.Name -notmatch '/' -and $_.Name -like '*.zip' })
if ($zips.Count -eq 0) { throw 'SHA256SUMS lists no zip files' }

foreach ($zip in $zips) {
    $path = Join-Path $OutDir $zip.Name
    Write-Output "Downloading $($zip.Name)"
    Invoke-WebRequest -Uri "$base/$($zip.Name)" -OutFile $path -UseBasicParsing
}

# --- 2. Check every hash: zips first, then the files inside them -------------
foreach ($zip in $zips) {
    $actual = (Get-FileHash (Join-Path $OutDir $zip.Name) -Algorithm SHA256).Hash.ToLower()
    if ($actual -ne $zip.Hash) { throw "Hash mismatch for $($zip.Name): expected $($zip.Hash), got $actual" }
    Expand-Archive -Path (Join-Path $OutDir $zip.Name) -DestinationPath $OutDir -Force
}
foreach ($entry in $entries) {
    $path = Join-Path $OutDir ($entry.Name -replace '/', '\')
    if (-not (Test-Path $path)) { throw "Listed in SHA256SUMS but not in any zip: $($entry.Name)" }
    $actual = (Get-FileHash $path -Algorithm SHA256).Hash.ToLower()
    if ($actual -ne $entry.Hash) { throw "Hash mismatch for $($entry.Name): expected $($entry.Hash), got $actual" }
}
Write-Output "All $($entries.Count) hashes in SHA256SUMS match the downloaded files."

# --- 3. GitHub build provenance (optional, needs gh) -------------------------
if (Get-Command gh -ErrorAction SilentlyContinue) {
    foreach ($zip in $zips) {
        & gh attestation verify (Join-Path $OutDir $zip.Name) --repo $Repo
        if ($LASTEXITCODE -ne 0) { throw "Build provenance check failed for $($zip.Name)" }
    }
    Write-Output "Build provenance verified for all $($zips.Count) zips."
}
else {
    Write-Output 'GitHub CLI (gh) not found: skipping the build provenance check.'
}

# --- 4. Sign ------------------------------------------------------------------
Write-Output ''
Write-Output "About to sign SHA256SUMS of release $Tag with $KeyFile."
$answer = Read-Host 'Sign it? (y/N)'
if ($answer -notmatch '^(y|yes)$') { Write-Output 'Not signed.'; exit 1 }
Remove-Item $sig -ErrorAction SilentlyContinue
& ssh-keygen -Y sign -f $KeyFile -n file $sums
if ($LASTEXITCODE -ne 0 -or -not (Test-Path $sig)) { throw 'ssh-keygen could not sign SHA256SUMS' }

# --- 5. Verify the way others will, with the keys GitHub publishes -----------
$keys = (Invoke-WebRequest -Uri "https://github.com/$owner.keys" -UseBasicParsing).Content -split "`r?`n" | Where-Object { $_.Trim() }
if (-not $keys) { throw "https://github.com/$owner.keys lists no public keys" }
$allowed = Join-Path $OutDir 'allowed_signers'
[IO.File]::WriteAllText($allowed, (($keys | ForEach-Object { "$owner $_" }) -join "`n") + "`n")

$verify = Start-Process -FilePath (Get-Command ssh-keygen).Source -NoNewWindow -Wait -PassThru `
    -ArgumentList @('-Y', 'verify', '-f', "`"$allowed`"", '-I', $owner, '-n', 'file', '-s', "`"$sig`"") `
    -RedirectStandardInput $sums
if ($verify.ExitCode -ne 0) {
    throw "The signature does not verify against https://github.com/$owner.keys. Add the public key of $KeyFile to your GitHub account (Settings > SSH and GPG keys, type Authentication) and run this again."
}
Write-Output "Signature verifies against https://github.com/$owner.keys"

# --- 6. Attach --------------------------------------------------------------------
if ($Upload) {
    if (-not (Get-Command gh -ErrorAction SilentlyContinue)) { throw 'GitHub CLI (gh) not found; attach the file by hand instead' }
    & gh release upload $Tag $sig --repo $Repo --clobber
    if ($LASTEXITCODE -ne 0) { throw 'Upload failed' }
    Write-Output "Attached SHA256SUMS.sig to https://github.com/$Repo/releases/tag/$Tag"
}
else {
    Write-Output "Signature: $sig"
    Write-Output "Attach it at https://github.com/$Repo/releases/edit/$Tag (or run again with -Upload)."
}
