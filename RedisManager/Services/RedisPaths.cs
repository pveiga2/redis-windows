namespace RedisManager.Services;

/// <summary>Path and text helpers.</summary>
internal static class RedisPaths
{
    /// <summary>
    /// Turns a path as written in redis.conf or on a command line into a
    /// Windows path: /cygdrive/c/x and c:/x become C:\x, relative paths are
    /// resolved against <paramref name="relativeTo"/>. Returns null for
    /// MSYS2/Cygwin paths outside /cygdrive, which have no fixed Windows
    /// location. (The same rules as RedisConfiguration.FromRedisPath in
    /// RedisService.exe.)
    /// </summary>
    public static string? ToWindowsPath(string path, string relativeTo)
    {
        path = path.Trim();
        if (path.Length == 0)
            return null;

        try
        {
            if (path.StartsWith("/cygdrive/", StringComparison.OrdinalIgnoreCase) && path.Length >= 11
                && IsAsciiLetter(path[10]) && (path.Length == 11 || path[11] == '/'))
            {
                var rest = path.Length > 12 ? path.Substring(12) : "";
                return Path.GetFullPath($"{char.ToUpperInvariant(path[10])}:\\{rest.Replace('/', '\\')}");
            }

            if (path.Length >= 2 && IsAsciiLetter(path[0]) && path[1] == ':')
                return Path.GetFullPath(path.Replace('/', '\\'));

            if (path.StartsWith(@"\\", StringComparison.Ordinal))
                return Path.GetFullPath(path);

            if (path[0] == '/' || path[0] == '\\')
                return null;

            return relativeTo.Length == 0 ? null : Path.GetFullPath(Path.Combine(relativeTo, path.Replace('/', '\\')));
        }
        catch (Exception)
        {
            return null; // invalid characters: shown as unknown
        }
    }

    public static bool SamePath(string? a, string? b)
    {
        if (string.IsNullOrWhiteSpace(a) || string.IsNullOrWhiteSpace(b))
            return false;
        try
        {
            return string.Equals(Path.GetFullPath(a).TrimEnd('\\'), Path.GetFullPath(b).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception)
        {
            return false;
        }
    }

    /// <summary>
    /// Quotes one argument for a Windows command line so the program receives
    /// it unchanged (backslashes before a quote are doubled).
    /// </summary>
    public static string QuoteArgument(string argument)
    {
        if (argument.Length > 0 && argument.IndexOfAny([' ', '\t', '"']) < 0)
            return argument;

        var result = new System.Text.StringBuilder("\"");
        var backslashes = 0;
        foreach (var c in argument)
        {
            if (c == '\\')
            {
                backslashes++;
                continue;
            }
            result.Append('\\', c == '"' ? backslashes * 2 + 1 : backslashes);
            backslashes = 0;
            result.Append(c);
        }
        result.Append('\\', backslashes * 2);
        result.Append('"');
        return result.ToString();
    }

    public static string JoinArguments(IEnumerable<string> arguments) =>
        string.Join(" ", arguments.Select(QuoteArgument));

    public static bool ContainsIgnoreCase(this string? text, string value) =>
        text != null && text.IndexOf(value, StringComparison.OrdinalIgnoreCase) >= 0;

    private static bool IsAsciiLetter(char c) => (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z');
}
