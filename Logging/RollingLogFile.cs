using System.Text;

namespace RedisService.Logging;

/// <summary>
/// A thread-safe, line-oriented log file that follows the WinSW 2.x log modes.
/// Size-rolled files are named like WinSW's: redis.out.log is the current
/// file, redis.0.out.log the newest rolled one, up to redis.(keep-1).out.log.
/// The file is opened with shared read/write/delete so it can be tailed or
/// copied while the service runs.
/// </summary>
public sealed class RollingLogFile : IDisposable
{
    private static readonly byte[] NewLine = "\r\n"u8.ToArray();

    private readonly object _lock = new();
    private readonly string _basePath;
    private readonly string _extension;
    private readonly long _sizeThresholdBytes;
    private readonly int _keepFiles;
    private FileStream? _stream;
    private long _length;

    public string Path { get; }

    public RollingLogFile(string directory, string baseName, string extension, LogFileMode mode, long sizeThresholdBytes, int keepFiles)
    {
        System.IO.Directory.CreateDirectory(directory);
        _basePath = System.IO.Path.Combine(directory, baseName);
        _extension = extension;
        _sizeThresholdBytes = mode == LogFileMode.RollBySize ? Math.Max(1, sizeThresholdBytes) : 0;
        _keepFiles = Math.Max(1, keepFiles);
        Path = _basePath + extension;

        if (mode == LogFileMode.Roll && File.Exists(Path))
        {
            File.Move(Path, Path + ".old", overwrite: true);
        }

        _stream = Open(mode == LogFileMode.Reset ? FileMode.Create : FileMode.Append);
        _length = _stream.Length;
    }

    public void WriteLine(string line)
    {
        var bytes = Encoding.UTF8.GetBytes(line);
        lock (_lock)
        {
            if (_stream == null)
                return;

            _stream.Write(bytes);
            _stream.Write(NewLine);
            _stream.Flush();
            _length += bytes.Length + NewLine.Length;

            if (_sizeThresholdBytes > 0 && _length > _sizeThresholdBytes)
                Roll();
        }
    }

    /// <summary>
    /// Shift redis.N.out.log to redis.(N+1).out.log, dropping the oldest, then
    /// move the current file to redis.0.out.log and start a new one.
    /// </summary>
    private void Roll()
    {
        _stream?.Dispose();
        _stream = null;

        try
        {
            for (int j = _keepFiles; j >= 2; j--)
            {
                var source = RolledPath(j - 2);
                if (File.Exists(source))
                    File.Move(source, RolledPath(j - 1), overwrite: true);
            }

            File.Move(Path, RolledPath(0), overwrite: true);
        }
        catch (IOException)
        {
            // Start a new file anyway, or every later line would retry the roll.
        }
        catch (UnauthorizedAccessException)
        {
        }

        _stream = Open(FileMode.Create);
        _length = 0;
    }

    private string RolledPath(int index) => $"{_basePath}.{index}{_extension}";

    private FileStream Open(FileMode mode) =>
        new(Path, mode, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);

    public void Dispose()
    {
        lock (_lock)
        {
            _stream?.Dispose();
            _stream = null;
        }
    }
}
