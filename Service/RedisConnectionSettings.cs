namespace RedisService.Service;

/// <summary>
/// The settings redis-cli needs to reach the local server for SHUTDOWN, read
/// from redis.conf: host (from "bind"), port and password ("requirepass"),
/// plus the "dir" and "logfile" paths the service account must be able to
/// write. Only the given file is read; "include" directives are not followed.
/// </summary>
public sealed class RedisConnectionSettings
{
    public string Host { get; init; } = "127.0.0.1";
    public int Port { get; init; } = 6379;
    public string? Password { get; init; }

    /// <summary>The "dir" value as written in redis.conf, or null.</summary>
    public string? Dir { get; init; }

    /// <summary>The "logfile" value as written in redis.conf, or null/empty for stdout.</summary>
    public string? LogFile { get; init; }

    public static RedisConnectionSettings FromConfigFile(string configFilePath)
    {
        string? host = null;
        int port = 6379;
        string? password = null;
        string? dir = null;
        string? logFile = null;

        if (File.Exists(configFilePath))
        {
            // Redis applies directives in order, so the last one wins.
            foreach (var rawLine in File.ReadLines(configFilePath))
            {
                var tokens = Tokenize(rawLine);
                if (tokens.Count < 2)
                    continue;

                switch (tokens[0].ToLowerInvariant())
                {
                    case "port" when int.TryParse(tokens[1], out var p):
                        port = p;
                        break;
                    case "requirepass":
                        password = tokens[1].Length > 0 ? tokens[1] : null;
                        break;
                    case "bind":
                        host = PickConnectHost(tokens.Skip(1));
                        break;
                    case "dir":
                        dir = tokens[1];
                        break;
                    case "logfile":
                        logFile = tokens[1];
                        break;
                }
            }
        }

        return new RedisConnectionSettings
        {
            Host = host ?? "127.0.0.1",
            Port = port,
            Password = password,
            Dir = dir,
            LogFile = logFile
        };
    }

    /// <summary>
    /// Chooses an address to connect to from a "bind" line. Wildcards mean the
    /// server listens everywhere, so loopback works; otherwise prefer a
    /// loopback address if bound, else the first address listed.
    /// </summary>
    private static string? PickConnectHost(IEnumerable<string> bindAddresses)
    {
        // A leading "-" marks an optional address ("-::1").
        var addresses = bindAddresses.Select(a => a.TrimStart('-')).Where(a => a.Length > 0).ToList();
        if (addresses.Count == 0)
            return null;

        if (addresses.Any(a => a is "*" or "0.0.0.0" or "::*" or "::"))
            return "127.0.0.1";

        return addresses.FirstOrDefault(a => a.StartsWith("127.")) ?? addresses[0];
    }

    /// <summary>
    /// Splits a redis.conf line into arguments, honouring double and single
    /// quotes and ignoring comment lines.
    /// </summary>
    private static List<string> Tokenize(string line)
    {
        var tokens = new List<string>();
        var trimmed = line.Trim();
        if (trimmed.Length == 0 || trimmed[0] == '#')
            return tokens;

        var current = new System.Text.StringBuilder();
        char quote = '\0';
        bool inToken = false;

        for (int i = 0; i < trimmed.Length; i++)
        {
            var c = trimmed[i];
            if (quote != '\0')
            {
                if (c == '\\' && quote == '"' && i + 1 < trimmed.Length)
                {
                    current.Append(trimmed[++i]);
                }
                else if (c == quote)
                {
                    quote = '\0';
                }
                else
                {
                    current.Append(c);
                }
            }
            else if (c == '"' || c == '\'')
            {
                quote = c;
                inToken = true;
            }
            else if (char.IsWhiteSpace(c))
            {
                if (inToken)
                {
                    tokens.Add(current.ToString());
                    current.Clear();
                    inToken = false;
                }
            }
            else
            {
                current.Append(c);
                inToken = true;
            }
        }

        if (inToken)
            tokens.Add(current.ToString());

        return tokens;
    }
}
