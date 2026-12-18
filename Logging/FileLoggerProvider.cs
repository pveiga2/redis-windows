using Microsoft.Extensions.Logging;

namespace RedisService.Logging;

/// <summary>
/// Writes the wrapper's own log messages to &lt;name&gt;.wrapper.log, one line
/// per message: "2026-01-31 12:00:00,123 INFO  - message".
/// </summary>
public sealed class FileLoggerProvider(RollingLogFile file) : ILoggerProvider
{
    public ILogger CreateLogger(string categoryName) => new FileLogger(file);

    public void Dispose() => file.Dispose();

    private sealed class FileLogger(RollingLogFile file) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => logLevel != LogLevel.None;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (!IsEnabled(logLevel))
                return;

            var line = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss,fff} {LevelName(logLevel),-5} - {formatter(state, exception)}";
            if (exception != null)
                line += Environment.NewLine + exception;

            try
            {
                file.WriteLine(line);
            }
            catch (IOException)
            {
                // Never let a full disk or locked file take the service down.
            }
        }

        private static string LevelName(LogLevel level) => level switch
        {
            LogLevel.Trace => "TRACE",
            LogLevel.Debug => "DEBUG",
            LogLevel.Information => "INFO",
            LogLevel.Warning => "WARN",
            LogLevel.Error => "ERROR",
            LogLevel.Critical => "FATAL",
            _ => level.ToString().ToUpperInvariant()
        };
    }
}
