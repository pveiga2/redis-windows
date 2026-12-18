# Checks the RedisService features that replace a WinSW-based install. The
# layout mimics a typical WinSW setup: binaries and redis.conf in one folder,
# relative "dir" and "logfile" paths in redis.conf, a separate logs folder.
# - delayed auto-start, NT AUTHORITY\LocalService, custom restart delays;
# - install grants the account write access to the folders that redis.conf's
#   relative "dir" and "logfile" point to, and to --log-dir;
# - wrapper log plus Redis stdout/stderr log files; "roll" keeps *.old;
# - a key saved on service stop survives a restart;
# - roll-by-size rolls and prunes files (checked in foreground mode).
param(
    [Parameter(Mandatory = $true)][string]$Dist
)

$ErrorActionPreference = 'Stop'
$Dist = (Resolve-Path $Dist).Path
$service = 'RedisCiWinswParity'
$port = 6391
$fgPort = 6392
$root = Join-Path $env:RUNNER_TEMP "redis-parity-$([guid]::NewGuid().ToString('N'))"
$bin = Join-Path $root 'app\bin'
$logs = Join-Path $root 'app\logs'
$data = Join-Path $root 'app\tmp\redis-data'
New-Item -ItemType Directory -Path $bin -Force | Out-Null
Copy-Item -Path (Join-Path $Dist '*') -Destination $bin -Recurse

# Relative paths, as Redis resolves them: "dir" against the working
# directory (the program folder), "logfile" against "dir".
$conf = Join-Path $bin 'redis.conf'
Add-Content -Path $conf -Value "`nport $port`ndir `"../tmp/redis-data`"`nlogfile `"../../logs/redis-server.log`"`n"

$cli = Join-Path $bin 'redis-cli.exe'
$exe = Join-Path $bin 'RedisService.exe'

function Invoke-Cli([int]$p) {
    $out = & $cli -p $p @args 2>&1
    return ($out | Out-String).Trim()
}

function Wait-RedisReady([int]$p) {
    for ($i = 0; $i -lt 60; $i++) {
        if ((Invoke-Cli $p PING) -eq 'PONG') { return }
        Start-Sleep -Milliseconds 500
    }
    throw "Redis did not answer PING on port $p"
}

function Assert-File([string]$path) {
    if (-not (Test-Path $path)) { throw "Expected file is missing: $path" }
}

function Stop-ServiceAndWait {
    Stop-Service $service
    (Get-Service $service).WaitForStatus('Stopped', [TimeSpan]::FromSeconds(90))
}

try {
    # --- Install like the WinSW setup it replaces ---------------------------
    Push-Location $bin
    try {
        & $exe install --service-name $service --display-name 'Redis CI parity test' `
            -c redis.conf --start-mode delayed-auto --account LocalService `
            --restart-delays '120,300' --log-dir ..\logs --log-mode roll
        if ($LASTEXITCODE -ne 0) { throw 'Service install failed' }
    }
    finally {
        Pop-Location
    }

    $reg = Get-ItemProperty "HKLM:\SYSTEM\CurrentControlSet\Services\$service"
    if ($reg.Start -ne 2) { throw "Start type is $($reg.Start), expected 2 (automatic)" }
    if ($reg.DelayedAutostart -ne 1) { throw "DelayedAutostart is '$($reg.DelayedAutostart)', expected 1" }
    Write-Output 'Start type: automatic (delayed start)'

    $startName = (Get-CimInstance Win32_Service -Filter "Name='$service'").StartName
    if ($startName -ne 'NT AUTHORITY\LocalService') { throw "Service runs as '$startName', expected NT AUTHORITY\LocalService" }
    Write-Output "Service account: $startName"

    $failure = (sc.exe qfailure $service) | Out-String
    Write-Output $failure
    if ($failure -notmatch 'RESTART -- Delay = 120000' -or $failure -notmatch 'RESTART -- Delay = 300000') {
        throw 'Recovery actions are not restart after 120 s and 300 s'
    }

    # Install starts an automatic service right away.
    (Get-Service $service).WaitForStatus('Running', [TimeSpan]::FromSeconds(60))
    Wait-RedisReady $port

    $set = Invoke-Cli $port SET parity_key parity_value
    if ($set -ne 'OK') { throw "SET failed: $set" }

    Stop-ServiceAndWait
    Assert-File (Join-Path $data 'dump.rdb')

    # Redis's own logfile (written by LocalService through the relative path)
    # and the wrapper's files in --log-dir.
    Assert-File (Join-Path $logs 'redis-server.log')
    if ((Get-Item (Join-Path $logs 'redis-server.log')).Length -eq 0) { throw 'redis-server.log is empty' }
    Assert-File (Join-Path $logs "$service.out.log")
    Assert-File (Join-Path $logs "$service.err.log")
    $wrapperLog = Join-Path $logs "$service.wrapper.log"
    Assert-File $wrapperLog
    if (-not (Select-String -Path $wrapperLog -Pattern 'Redis process started' -Quiet)) { throw 'Wrapper log has no start entry' }

    # Second start: "roll" moves the previous stdout/stderr logs to *.old,
    # the wrapper log keeps appending.
    Start-Service $service
    Wait-RedisReady $port
    $value = Invoke-Cli $port GET parity_key
    if ($value -ne 'parity_value') { throw "Key lost after restart, got: '$value'" }
    Stop-ServiceAndWait

    Assert-File (Join-Path $logs "$service.out.log.old")
    Assert-File (Join-Path $logs "$service.err.log.old")
    $starts = (Select-String -Path $wrapperLog -Pattern 'Redis process started').Count
    if ($starts -lt 2) { throw "Wrapper log has $starts start entries, expected 2" }
    Write-Output 'Service parity test passed'

    # --- roll-by-size in foreground mode ------------------------------------
    # Redis logs to stdout here (logfile ""), each start writes the logo and
    # several lines, so a 1 KB threshold rolls on every run. With --log-keep 3
    # only fg.0/1/2.out.log may exist after enough runs.
    $fgConf = Join-Path $root 'fg.conf'
    Copy-Item (Join-Path $Dist 'redis.conf') $fgConf
    Add-Content -Path $fgConf -Value "`nlogfile `"`"`nalways-show-logo yes`nloglevel verbose`nsave `"`"`n"
    $fgData = Join-Path $root 'fg-data'
    $fgLogs = Join-Path $root 'fg-logs'
    New-Item -ItemType Directory -Path $fgData -Force | Out-Null

    for ($run = 1; $run -le 5; $run++) {
        $p = Start-Process -FilePath $exe -NoNewWindow -PassThru `
            -ArgumentList @('run', '-f', '-c', "`"$fgConf`"", '--port', $fgPort, '--dir', "`"$fgData`"",
                '--log-dir', "`"$fgLogs`"", '--log-mode', 'roll-by-size', '--log-size', '1', '--log-keep', '3', '--log-name', 'fg') `
            -RedirectStandardOutput (Join-Path $root "fg-console-$run.txt") -RedirectStandardError (Join-Path $root "fg-console-err-$run.txt")
        Wait-RedisReady $fgPort
        Invoke-Cli $fgPort SHUTDOWN | Out-Null
        if (-not $p.WaitForExit(30000)) { $p.Kill(); throw "Foreground wrapper did not exit after Redis shut down (run $run)" }
    }

    Get-ChildItem $fgLogs | Format-Table Name, Length
    foreach ($name in 'fg.out.log', 'fg.0.out.log', 'fg.1.out.log', 'fg.2.out.log', 'fg.wrapper.log') {
        Assert-File (Join-Path $fgLogs $name)
    }
    if (Test-Path (Join-Path $fgLogs 'fg.3.out.log')) { throw 'fg.3.out.log exists although --log-keep is 3' }
    if (-not (Select-String -Path (Join-Path $fgLogs 'fg*.out.log') -Pattern 'Ready to accept connections' -Quiet)) {
        throw 'Redis stdout did not reach the out.log files'
    }
    Write-Output 'roll-by-size test passed'
}
catch {
    foreach ($folder in $logs, (Join-Path $root 'fg-logs')) {
        if (Test-Path $folder) {
            Get-ChildItem $folder | ForEach-Object {
                Write-Output "--- $($_.FullName) ---"
                Get-Content $_.FullName -Tail 30
            }
        }
    }
    Get-ChildItem $root -Filter 'fg-console*.txt' -ErrorAction SilentlyContinue | ForEach-Object {
        Write-Output "--- $($_.Name) ---"
        Get-Content $_.FullName -Tail 30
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
        Where-Object { $_.Path -like "$bin*" } |
        Stop-Process -Force -ErrorAction SilentlyContinue
}
