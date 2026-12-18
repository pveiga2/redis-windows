# Installs the packaged RedisService as a real Windows service, writes a key,
# stops the service and checks that Redis saved the key to disk before exiting.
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

try {
    & (Join-Path $Dist 'RedisService.exe') install --service-name $service -c $conf --dir $data --port $port --start-mode manual
    if ($LASTEXITCODE -ne 0) { throw 'Service install failed' }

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
}
catch {
    # The service host only logs warnings and errors to the event log, and
    # Redis writes its own errors to stdout, so re-run redis-server directly
    # with both path styles to show why it would not start.
    $drive = $conf.Substring(0, 1).ToLower()
    $rest = $conf.Substring(2).Replace('\\', '/')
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
