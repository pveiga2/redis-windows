# Installs the packaged RedisService as a real Windows service and checks:
# - it runs as its own virtual account (NT SERVICE\<name>), not LocalSystem;
# - stopping the service makes Redis save, so a key survives a restart;
# - if redis-server is killed, Windows restarts the service automatically;
# - each start, clean stop and crash is in the Application event log
#   (source "Redis", event IDs 1000, 1001 and 1002).
# Uses a password (requirepass) so the shutdown path must authenticate.
param(
    [Parameter(Mandatory = $true)][string]$Dist
)

$ErrorActionPreference = 'Stop'
$Dist = (Resolve-Path $Dist).Path
$service = 'RedisCiShutdownTest'
$port = 6390
$password = 'ci-secret'
$work = Join-Path $env:RUNNER_TEMP "redis-shutdown-test-$([guid]::NewGuid().ToString('N'))"
$data = Join-Path $work 'data'
New-Item -ItemType Directory -Path $data -Force | Out-Null

$conf = Join-Path $work 'redis.conf'
Copy-Item (Join-Path $Dist 'redis.conf') $conf
Add-Content -Path $conf -Value "`nrequirepass $password`n"

$cli = Join-Path $Dist 'redis-cli.exe'
$env:REDISCLI_AUTH = $password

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

$testStart = Get-Date
try {
    & (Join-Path $Dist 'RedisService.exe') install --service-name $service -c $conf --dir $data --port $port --start-mode manual
    if ($LASTEXITCODE -ne 0) { throw 'Service install failed' }

    $startName = (Get-CimInstance Win32_Service -Filter "Name='$service'").StartName
    if ($startName -ne "NT SERVICE\$service") { throw "Service runs as '$startName', expected NT SERVICE\$service" }
    Write-Output "Service account: $startName"

    Start-Service $service
    Wait-RedisReady

    $set = Invoke-Cli SET persist_key persist_value
    if ($set -ne 'OK') { throw "SET failed: $set" }

    $sw = [Diagnostics.Stopwatch]::StartNew()
    Stop-Service $service
    (Get-Service $service).WaitForStatus('Stopped', [TimeSpan]::FromSeconds(90))
    Write-Output "Service stopped in $($sw.Elapsed.TotalSeconds) s"

    $dump = Join-Path $data 'dump.rdb'
    if (-not (Test-Path $dump)) {
        throw "dump.rdb was not written to ${data}: Redis did not save on service stop"
    }

    Start-Service $service
    Wait-RedisReady
    $value = Invoke-Cli GET persist_key
    if ($value -ne 'persist_value') { throw "Key lost after restart, got: '$value'" }

    Write-Output 'Shutdown persistence test passed'

    # Crash recovery: kill redis-server behind the service's back. The
    # wrapper must fail the service so Windows restarts it (first restart
    # after 5 s).
    $before = (Get-CimInstance Win32_Service -Filter "Name='$service'").ProcessId
    Stop-Process -Name 'redis-server' -Force
    $recovered = $false
    for ($i = 0; $i -lt 60; $i++) {
        Start-Sleep -Seconds 1
        $svc = Get-CimInstance Win32_Service -Filter "Name='$service'"
        if ($svc.State -eq 'Running' -and $svc.ProcessId -ne $before -and (Invoke-Cli PING) -eq 'PONG') {
            $recovered = $true
            break
        }
    }
    if (-not $recovered) { throw 'Service did not restart Redis after it was killed' }
    $value = Invoke-Cli GET persist_key
    if ($value -ne 'persist_value') { throw "Key lost after crash restart, got: '$value'" }
    Write-Output "Crash recovery test passed (restarted in $i s)"

    # Event Log: install registered the "Redis" source; the service account
    # wrote a start event for each of the 3 starts, a stop event for the
    # clean stop and a crash event for the kill.
    $events = @(Get-WinEvent -FilterHashtable @{ LogName = 'Application'; ProviderName = 'Redis'; StartTime = $testStart } -ErrorAction SilentlyContinue)
    $events | Sort-Object TimeCreated | Format-Table TimeCreated, Id, LevelDisplayName, @{ n = 'Message'; e = { ($_.Message -split "`n" | Where-Object { $_.Trim() } | Select-Object -Last 1).Trim() } } -AutoSize -Wrap
    $count = @{}
    foreach ($id in 1000, 1001, 1002) { $count[$id] = @($events | Where-Object Id -eq $id).Count }
    if ($count[1000] -lt 3) { throw "Expected 3 'Redis started' events (1000), found $($count[1000])" }
    if ($count[1001] -lt 1) { throw "Expected a 'Redis stopped' event (1001), found none" }
    if ($count[1002] -lt 1) { throw "Expected a 'Redis exited unexpectedly' event (1002), found none" }
    $crash = $events | Where-Object Id -eq 1002 | Select-Object -First 1
    if ($crash.LevelDisplayName -ne 'Error' -and $crash.Level -ne 2) { throw "The crash event is not an error: $($crash.LevelDisplayName)" }
    Write-Output 'Event log test passed'
}
catch {
    # The service host only logs warnings and errors to the event log, and
    # Redis writes its own errors to stdout, so re-run redis-server directly
    # with both path styles to show why it would not start.
    $drive = $conf.Substring(0, 1).ToLower()
    $rest = $conf.Substring(2).Replace('\', '/')
    foreach ($confPath in @("/$drive$rest", "/cygdrive/$drive$rest")) {
        Write-Output "--- redis-server $confPath ---"
        $p = Start-Process -FilePath (Join-Path $Dist 'redis-server.exe') -ArgumentList "`"$confPath`" --port $port" `
            -WorkingDirectory $Dist -NoNewWindow -PassThru `
            -RedirectStandardOutput "$work\diag-out.txt" -RedirectStandardError "$work\diag-err.txt"
        if (-not $p.WaitForExit(3000)) { $p.Kill(); Write-Output '(still running after 3 s: this path works)' }
        Get-Content "$work\diag-out.txt", "$work\diag-err.txt" -ErrorAction SilentlyContinue | Select-Object -Last 15
    }

    Write-Output '--- Recent Application event log entries ---'
    Get-WinEvent -LogName Application -MaxEvents 40 -ErrorAction SilentlyContinue |
        Where-Object { $_.TimeCreated -gt (Get-Date).AddMinutes(-10) } |
        Format-List TimeCreated, ProviderName, LevelDisplayName, Message
    throw
}
finally {
    Stop-Service $service -ErrorAction SilentlyContinue
    & (Join-Path $Dist 'RedisService.exe') uninstall --service-name $service | Out-Null
    Remove-Item Env:REDISCLI_AUTH -ErrorAction SilentlyContinue
}
