using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace RedisManager.Services;

internal sealed class CommandResult(int exitCode, string output)
{
    /// <summary>The exit code, or -1 if the program did not finish in time.</summary>
    public int ExitCode { get; } = exitCode;
    /// <summary>Standard output and error, interleaved as written.</summary>
    public string Output { get; } = output;
}

/// <summary>Runs a console program without a window and collects its output.</summary>
internal static class CommandRunner
{
    public static CommandResult Run(string exe, IEnumerable<string> arguments, TimeSpan timeout)
    {
        var output = new StringBuilder();
        var encoding = ConsoleEncoding();
        var startInfo = new ProcessStartInfo(exe, RedisPaths.JoinArguments(arguments))
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = encoding,
            StandardErrorEncoding = encoding,
            WorkingDirectory = Path.GetDirectoryName(exe) ?? Environment.CurrentDirectory
        };

        using var process = new Process { StartInfo = startInfo };
        DataReceivedEventHandler collect = (_, e) =>
        {
            if (e.Data == null)
                return;
            lock (output)
                output.AppendLine(e.Data);
        };
        process.OutputDataReceived += collect;
        process.ErrorDataReceived += collect;

        try
        {
            process.Start();
        }
        catch (Exception ex)
        {
            throw new OperationFailedException($"Cannot run {exe}: {ex.Message}");
        }
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();

        if (!process.WaitForExit((int)timeout.TotalMilliseconds))
        {
            lock (output)
                output.AppendLine($"(still running after {(int)timeout.TotalSeconds} s; left running)");
            return new CommandResult(-1, Snapshot(output));
        }
        process.WaitForExit(); // let the output readers finish
        return new CommandResult(process.ExitCode, Snapshot(output));
    }

    [DllImport("kernel32.dll")]
    private static extern uint GetOEMCP();

    /// <summary>
    /// The encoding a console program writes in when its output is redirected:
    /// the system's OEM code page (what GetOEMCP returns, not the user
    /// culture's OEMCodePage, which is 1 for some locales). UTF-8 if Windows
    /// uses UTF-8 or the code page isn't available.
    /// </summary>
    private static Encoding ConsoleEncoding()
    {
        try
        {
            var codePage = (int)GetOEMCP();
            if (codePage > 1)
                return Encoding.GetEncoding(codePage);
        }
        catch (Exception)
        {
            // Unknown code page: fall through.
        }
        return new UTF8Encoding(false);
    }

    private static string Snapshot(StringBuilder output)
    {
        lock (output)
            return output.ToString().TrimEnd();
    }
}
