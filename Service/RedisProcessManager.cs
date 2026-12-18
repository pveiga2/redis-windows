using System.Diagnostics;
using Microsoft.Extensions.Logging;

namespace RedisService.Service;

/// <summary>
/// Redis process manager
/// </summary>
public class RedisProcessManager : IDisposable
{
    private Process? _redisProcess;
    private readonly RedisConfiguration _config;
    private readonly ILogger<RedisProcessManager>? _logger;
    private readonly SemaphoreSlim _startLock = new(1, 1);
    private bool _disposed;
    private volatile bool _stopping;
    private Task<string>? _cliStdout;
    private Task<string>? _cliStderr;

    /// <summary>
    /// Process exit event
    /// </summary>
    public event EventHandler<ProcessExitedEventArgs>? ProcessExited;

    public RedisProcessManager(RedisConfiguration config, ILogger<RedisProcessManager>? logger = null)
    {
        _config = config;
        _logger = logger;
    }

    /// <summary>
    /// Whether the process is running
    /// </summary>
    public bool IsRunning => _redisProcess != null && !_redisProcess.HasExited;

    /// <summary>
    /// Process ID
    /// </summary>
    public int? ProcessId => _redisProcess?.Id;

    /// <summary>
    /// Start the Redis process
    /// </summary>
    public async Task<bool> StartAsync(CancellationToken cancellationToken = default)
    {
        await _startLock.WaitAsync(cancellationToken);
        try
        {
            if (_redisProcess != null && !_redisProcess.HasExited)
            {
                _logger?.LogWarning("Redis process is already running");
                return true;
            }

            _stopping = false;

            var basePath = AppContext.BaseDirectory;
            var redisServerPath = Path.Combine(basePath, "redis-server.exe");

            if (!File.Exists(redisServerPath))
            {
                _logger?.LogError("redis-server.exe not found: {Path}", redisServerPath);
                return false;
            }

            var arguments = _config.BuildArguments();
            _logger?.LogInformation("Starting Redis: {Path} {Args}", redisServerPath, arguments);

            var startInfo = new ProcessStartInfo(redisServerPath, arguments)
            {
                WorkingDirectory = basePath,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };

            _redisProcess = Process.Start(startInfo);

            if (_redisProcess == null)
            {
                _logger?.LogError("Cannot start the Redis process");
                return false;
            }

            // Enable event handling
            _redisProcess.EnableRaisingEvents = true;
            _redisProcess.Exited += OnProcessExited;
            _redisProcess.OutputDataReceived += OnOutputDataReceived;
            _redisProcess.ErrorDataReceived += OnErrorDataReceived;

            // Start reading output asynchronously
            _redisProcess.BeginOutputReadLine();
            _redisProcess.BeginErrorReadLine();

            // Keep a local reference: if Redis exits immediately, the Exited
            // handler clears _redisProcess while we are still waiting here.
            var process = _redisProcess;
            var pid = process.Id;

            // Wait briefly to confirm the process has started
            await Task.Delay(100, cancellationToken);

            if (_redisProcess == null || process.HasExited)
            {
                _logger?.LogError("Redis exited immediately after start (see the [Redis] log lines above for its error)");
                return false;
            }

            _logger?.LogInformation("Redis process started, PID: {ProcessId}", pid);
            return true;
        }
        finally
        {
            _startLock.Release();
        }
    }

    /// <summary>
    /// Stops Redis: asks it to SHUTDOWN (which saves according to redis.conf),
    /// waits up to GracefulShutdownTimeoutMs for it to exit, and only then
    /// force-kills it. A force-kill loses writes made since the last save.
    /// </summary>
    public async Task StopAsync(CancellationToken cancellationToken = default)
    {
        var process = _redisProcess;
        if (process == null || process.HasExited)
        {
            _logger?.LogDebug("Redis process is not running");
            return;
        }

        _stopping = true;
        _logger?.LogInformation("Stopping Redis (graceful timeout {TimeoutMs} ms)...", _config.GracefulShutdownTimeoutMs);

        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(_config.GracefulShutdownTimeoutMs);

        var exited = WaitForExitAsync(process, deadline.Token);
        using var cli = StartShutdownCli();

        try
        {
            await exited;
            _logger?.LogInformation("Redis exited gracefully");
        }
        catch (OperationCanceledException)
        {
            _logger?.LogError("Redis did not exit within {TimeoutMs} ms; force-killing it. Unsaved writes are lost.", _config.GracefulShutdownTimeoutMs);
            try
            {
                process.Kill(entireProcessTree: true);
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "Failed to kill the Redis process");
            }
        }
        finally
        {
            await LogCliResultAsync(cli);
        }

        CleanupProcess();
    }

    /// <summary>
    /// Starts "redis-cli -h host -p port SHUTDOWN". The password from
    /// requirepass is passed through the REDISCLI_AUTH environment variable so
    /// it never appears on a command line.
    /// </summary>
    private Process? StartShutdownCli()
    {
        var redisCliPath = Path.Combine(AppContext.BaseDirectory, "redis-cli.exe");
        if (!File.Exists(redisCliPath))
        {
            _logger?.LogWarning("redis-cli.exe not found; cannot send SHUTDOWN");
            return null;
        }

        try
        {
            var connection = RedisConnectionSettings.FromConfigFile(Path.GetFullPath(_config.ConfigFilePath));
            var args = _config.BuildCliShutdownArguments(connection);
            _logger?.LogInformation("Sending: redis-cli {Args}", args);

            var startInfo = new ProcessStartInfo(redisCliPath, args)
            {
                WorkingDirectory = AppContext.BaseDirectory,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            startInfo.Environment.Remove("REDISCLI_AUTH");
            if (!string.IsNullOrEmpty(connection.Password))
                startInfo.Environment["REDISCLI_AUTH"] = connection.Password;

            var cli = Process.Start(startInfo);
            if (cli != null)
            {
                _cliStdout = cli.StandardOutput.ReadToEndAsync();
                _cliStderr = cli.StandardError.ReadToEndAsync();
            }
            return cli;
        }
        catch (Exception ex)
        {
            _logger?.LogWarning(ex, "Failed to start redis-cli SHUTDOWN");
            return null;
        }
    }

    /// <summary>
    /// Logs what redis-cli printed (for example an auth error, or Redis
    /// refusing to shut down because the save failed).
    /// </summary>
    private async Task LogCliResultAsync(Process? cli)
    {
        if (cli == null)
            return;

        try
        {
            using var wait = new CancellationTokenSource(TimeSpan.FromSeconds(2));
            await cli.WaitForExitAsync(wait.Token);
        }
        catch (OperationCanceledException)
        {
            try { cli.Kill(); } catch { }
            _logger?.LogWarning("redis-cli SHUTDOWN did not finish");
            return;
        }

        var stdout = _cliStdout != null ? await _cliStdout : "";
        var stderr = _cliStderr != null ? await _cliStderr : "";
        var output = (stdout + stderr).Trim();
        if (output.Length > 0)
            _logger?.LogWarning("redis-cli SHUTDOWN output (exit code {ExitCode}): {Output}", cli.ExitCode, output);
        else
            _logger?.LogDebug("redis-cli SHUTDOWN exit code {ExitCode}", cli.ExitCode);
    }

    /// <summary>
    /// Wait asynchronously for the process to exit (does not block the thread pool)
    /// </summary>
    private static Task WaitForExitAsync(Process process, CancellationToken cancellationToken)
    {
        if (process.HasExited)
            return Task.CompletedTask;

        var tcs = new TaskCompletionSource<bool>();

        void OnExited(object? sender, EventArgs e)
        {
            process.Exited -= OnExited;
            tcs.TrySetResult(true);
        }

        process.Exited += OnExited;

        // Handle the case where it has already exited
        if (process.HasExited)
        {
            process.Exited -= OnExited;
            return Task.CompletedTask;
        }

        // Register for cancellation
        cancellationToken.Register(() =>
        {
            process.Exited -= OnExited;
            tcs.TrySetCanceled(cancellationToken);
        });

        return tcs.Task;
    }

    private void OnProcessExited(object? sender, EventArgs e)
    {
        var process = sender as Process;
        try
        {
            // Let the async stdout/stderr readers drain, so Redis's last
            // messages (e.g. a startup error) reach the log before cleanup.
            process?.WaitForExit();
        }
        catch { }
        var exitCode = process?.ExitCode ?? -1;
        if (_stopping)
            _logger?.LogInformation("Redis process exited, exit code: {ExitCode}", exitCode);
        else
            _logger?.LogWarning("Redis process exited unexpectedly, exit code: {ExitCode}", exitCode);

        ProcessExited?.Invoke(this, new ProcessExitedEventArgs(exitCode, process?.StartTime ?? DateTime.MinValue, DateTime.Now));

        CleanupProcess();
    }

    private void OnOutputDataReceived(object sender, DataReceivedEventArgs e)
    {
        if (!string.IsNullOrEmpty(e.Data))
        {
            _logger?.LogInformation("[Redis] {Data}", e.Data);
        }
    }

    private void OnErrorDataReceived(object sender, DataReceivedEventArgs e)
    {
        if (!string.IsNullOrEmpty(e.Data))
        {
            _logger?.LogError("[Redis] {Data}", e.Data);
        }
    }

    private void CleanupProcess()
    {
        if (_redisProcess != null)
        {
            try
            {
                _redisProcess.Exited -= OnProcessExited;
                _redisProcess.OutputDataReceived -= OnOutputDataReceived;
                _redisProcess.ErrorDataReceived -= OnErrorDataReceived;
                _redisProcess.Dispose();
            }
            catch { }
            _redisProcess = null;
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        CleanupProcess();
        _startLock.Dispose();
    }
}

/// <summary>
/// Process exit event arguments
/// </summary>
public class ProcessExitedEventArgs(int exitCode, DateTime startTime, DateTime exitTime) : EventArgs
{
    public int ExitCode { get; } = exitCode;
    public DateTime StartTime { get; } = startTime;
    public DateTime ExitTime { get; } = exitTime;
    public TimeSpan Duration => ExitTime - StartTime;
}
