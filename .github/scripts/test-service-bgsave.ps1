# Checks background saves (BGSAVE) under the Windows service, once for each
# account the service can run as: its own virtual account (the default) and
# NT AUTHORITY\LocalService. Upstream redis-windows issue #47 reports BGSAVE
# leaving an empty temp-*.rdb that is never renamed to dump.rdb, so only a
# clean shutdown would persist data. For each account:
# - a periodic "save" rule fires and writes dump.rdb;
# - BGSAVE twice in a row replaces an existing dump.rdb;
# - no temp-*.rdb file is left behind;
# - a key written after the last explicit save survives redis-server being
#   killed (no shutdown save), so it can only come from a periodic BGSAVE.
param(
    [Parameter(Mandatory = $true)][string]$Dist,
    [int]$Keys = 200000
)

$ErrorActionPreference = 'Stop'
$Dist = (Resolve-Path $Dist).Path
$port = 6393
$exe = Join-Path $Dist 'RedisService.exe'
$cli = Join-Path $Dist 'redis-cli.exe'
$root = Join-Path $env:RUNNER_TEMP "redis-bgsave-$([guid]::NewGuid().ToString('N'))"

function Invoke-Cli {
    $out = & $cli -p $port @args 2>&1
    return ($out | Out-String).Trim()
}

function Wait-RedisReady {
    for ($i = 0; $i -lt 60; $i++) {
        if ((Invoke-Cli PING) -eq 'PONG') { return }
        Start-Sleep -Milliseconds 500
    }
    throw "Redis did not answer PING on port $port"
}

function Get-Persistence {
    $info = @{}
    foreach ($line in (Invoke-Cli INFO persistence) -split "`r?`n") {
        if ($line -match '^([a-z_]+):(.*)$') { $info[$Matches[1]] = $Matches[2].Trim() }
    }
    if (-not $info.ContainsKey('rdb_saves')) { throw "INFO persistence returned no rdb_saves: $($info | Out-String)" }
    return $info
}

# Waits until at least $After saves have completed and none is running, then
# checks that the last one succeeded.
function Wait-Save([int]$After, [int]$Seconds = 120) {
    for ($i = 0; $i -lt $Seconds * 2; $i++) {
        $p = Get-Persistence
        if ([int]$p.rdb_saves -ge $After -and $p.rdb_bgsave_in_progress -eq '0') {
            if ($p.rdb_last_bgsave_status -ne 'ok') { throw "Last background save failed: $($p | Out-String)" }
            return $p
        }
        Start-Sleep -Milliseconds 500
    }
    throw "No background save completed within $Seconds s: $(Get-Persistence | Out-String)"
}

function Assert-Dump([string]$data) {
    $dump = Join-Path $data 'dump.rdb'
    if (-not (Test-Path $dump)) { throw "dump.rdb missing in $data" }
    $temp = @(Get-ChildItem $data -Filter 'temp-*.rdb')
    if ($temp.Count -gt 0) { throw "Temporary RDB files left behind: $($temp.Name -join ', ')" }
    return Get-Item $dump
}

foreach ($account in @('', 'LocalService')) {
    $label = if ($account) { $account } else { 'virtual account' }
    $service = if ($account) { 'RedisCiBgsaveLocalService' } else { 'RedisCiBgsaveVirtual' }
    $work = Join-Path $root $service
    $data = Join-Path $work 'data'
    $logs = Join-Path $work 'logs'
    New-Item -ItemType Directory -Path $data, $logs -Force | Out-Null

    # Save after 1 change within 2 s, so periodic saves come quickly.
    $conf = Join-Path $work 'redis.conf'
    Copy-Item (Join-Path $Dist 'redis.conf') $conf
    Add-Content -Path $conf -Value "`nsave `"2 1`"`n"

    Write-Output "=== BGSAVE under the service, $label ==="
    try {
        $install = @('install', '--service-name', $service, '-c', $conf, '--dir', $data, '--port', $port,
            '--start-mode', 'manual', '--log-dir', $logs)
        if ($account) { $install += @('--account', $account) }
        & $exe @install
        if ($LASTEXITCODE -ne 0) { throw 'Service install failed' }
        $startName = (Get-CimInstance Win32_Service -Filter "Name='$service'").StartName
        Write-Output "Service account: $startName"

        Start-Service $service
        Wait-RedisReady

        # Periodic save rule: enough data for a fork to matter (~30 MB).
        $before = [int](Get-Persistence).rdb_saves
        $fill = Invoke-Cli EVAL "for i=1,tonumber(ARGV[1]) do redis.call('SET','bg:'..i,string.rep('x',100)) end return 1" 0 $Keys
        if ($fill -ne '1') { throw "Filling the dataset failed: $fill" }
        $p = Wait-Save ($before + 1)
        $dump = Assert-Dump $data
        if ($dump.Length -lt 1MB) { throw "dump.rdb is only $($dump.Length) bytes after saving $Keys keys" }
        Write-Output "Periodic save wrote dump.rdb ($($dump.Length) bytes)"

        # Explicit BGSAVE twice: each must replace the existing dump.rdb.
        for ($n = 1; $n -le 2; $n++) {
            $before = [int](Get-Persistence).rdb_saves
            $lastWrite = (Get-Item (Join-Path $data 'dump.rdb')).LastWriteTimeUtc
            Start-Sleep -Milliseconds 1100
            $reply = Invoke-Cli BGSAVE
            if ($reply -notmatch 'Background saving started') { throw "BGSAVE answered: $reply" }
            Wait-Save ($before + 1) | Out-Null
            $dump = Assert-Dump $data
            if ($dump.LastWriteTimeUtc -le $lastWrite) { throw "BGSAVE $n did not replace dump.rdb" }
            Write-Output "BGSAVE $n replaced dump.rdb ($($dump.Length) bytes)"
        }

        # A key written now can only reach disk through the periodic save.
        $before = [int](Get-Persistence).rdb_saves
        if ((Invoke-Cli SET bgsave_marker periodic) -ne 'OK') { throw 'SET bgsave_marker failed' }
        $p = Wait-Save ($before + 1)
        if ($p.rdb_changes_since_last_save -ne '0') { throw "Unsaved changes after periodic save: $($p.rdb_changes_since_last_save)" }
        Assert-Dump $data | Out-Null

        # Kill Redis (no shutdown save) and let Windows restart the service.
        $pid0 = (Get-CimInstance Win32_Service -Filter "Name='$service'").ProcessId
        Stop-Process -Name 'redis-server' -Force
        $recovered = $false
        for ($i = 0; $i -lt 90; $i++) {
            Start-Sleep -Seconds 1
            $svc = Get-CimInstance Win32_Service -Filter "Name='$service'"
            if ($svc.State -eq 'Running' -and $svc.ProcessId -ne $pid0 -and (Invoke-Cli PING) -eq 'PONG') {
                $recovered = $true
                break
            }
        }
        if (-not $recovered) { throw 'Service did not restart Redis after it was killed' }
        for ($i = 0; $i -lt 60 -and (Invoke-Cli GET bgsave_marker) -match 'LOADING'; $i++) { Start-Sleep -Milliseconds 500 }
        $value = Invoke-Cli GET bgsave_marker
        if ($value -ne 'periodic') { throw "Key saved by periodic BGSAVE lost after kill, got: '$value'" }
        $size = [int](Invoke-Cli DBSIZE)
        if ($size -lt $Keys + 1) { throw "Only $size keys after restart, expected $($Keys + 1)" }
        Write-Output "BGSAVE test passed for $label ($size keys reloaded after kill)"
    }
    catch {
        if (Test-Path $data) { Get-ChildItem $data | Format-Table Name, Length, LastWriteTimeUtc }
        if (Test-Path $logs) {
            Get-ChildItem $logs | ForEach-Object {
                Write-Output "--- $($_.Name) ---"
                Get-Content $_.FullName -Tail 40
            }
        }
        Write-Output '--- Recent Application event log entries ---'
        Get-WinEvent -LogName Application -MaxEvents 40 -ErrorAction SilentlyContinue |
            Where-Object { $_.TimeCreated -gt (Get-Date).AddMinutes(-10) } |
            Format-List TimeCreated, ProviderName, LevelDisplayName, Message
        throw
    }
    finally {
        Stop-Service $service -ErrorAction SilentlyContinue
        & $exe uninstall --service-name $service | Out-Null
        Get-Process redis-server -ErrorAction SilentlyContinue |
            Where-Object { $_.Path -like "$Dist*" } |
            Stop-Process -Force -ErrorAction SilentlyContinue
    }
}
