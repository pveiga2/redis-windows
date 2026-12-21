using System.Text;

namespace RedisManager.Services;

/// <summary>
/// A redis.conf as a list of lines that can be changed one directive at a
/// time. Everything the editor does not touch (comments, blank lines, other
/// directives, line endings) stays exactly as it was. Redis applies the
/// directives in order and the last one wins, so a change goes to the last
/// active line of that directive, and earlier ones are commented out.
/// </summary>
internal sealed class RedisConfigFile
{
    /// <summary>Put in front of lines the editor comments out, so people can see why.</summary>
    public const string DisabledMark = "# (replaced by Redis Manager) ";
    private const string AppendedHeader = "# Settings added by Redis Manager";

    private readonly List<string> _lines;
    private readonly string _newLine;
    private readonly bool _bom;
    private readonly bool _endsWithNewLine;

    private RedisConfigFile(List<string> lines, string newLine, bool bom, bool endsWithNewLine)
    {
        _lines = lines;
        _newLine = newLine;
        _bom = bom;
        _endsWithNewLine = endsWithNewLine;
    }

    public static RedisConfigFile Load(string path) => Parse(File.ReadAllBytes(path));

    public static RedisConfigFile Parse(byte[] bytes)
    {
        var bom = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF;
        var text = new UTF8Encoding(false).GetString(bytes, bom ? 3 : 0, bytes.Length - (bom ? 3 : 0));
        return Parse(text, bom);
    }

    public static RedisConfigFile Parse(string text, bool bom = false)
    {
        var newLine = text.Contains("\r\n") ? "\r\n" : "\n";
        var endsWithNewLine = text.EndsWith("\n", StringComparison.Ordinal);
        var body = endsWithNewLine ? text.Substring(0, text.Length - 1).TrimEnd('\r') : text;
        var lines = body.Length == 0 && endsWithNewLine ? [""] : body.Split('\n').Select(l => l.TrimEnd('\r')).ToList();
        if (text.Length == 0)
            lines.Clear();
        return new RedisConfigFile(lines, newLine, bom, endsWithNewLine || text.Length == 0);
    }

    public string Text
    {
        get
        {
            if (_lines.Count == 0)
                return ""; // an empty file stays empty
            var text = string.Join(_newLine, _lines);
            return _endsWithNewLine ? text + _newLine : text;
        }
    }

    public byte[] ToBytes()
    {
        var body = new UTF8Encoding(false).GetBytes(Text);
        if (!_bom)
            return body;
        var bytes = new byte[body.Length + 3];
        bytes[0] = 0xEF; bytes[1] = 0xBB; bytes[2] = 0xBF;
        Buffer.BlockCopy(body, 0, bytes, 3, body.Length);
        return bytes;
    }

    public RedisConfigFile Clone() => new([.. _lines], _newLine, _bom, _endsWithNewLine);

    /// <summary>One active directive line: its index and its arguments after the name.</summary>
    public sealed class Directive(int line, string name, IReadOnlyList<string> arguments)
    {
        public int Line { get; } = line;
        public string Name { get; } = name;
        public IReadOnlyList<string> Arguments { get; } = arguments;
        public string Value => string.Join(" ", Arguments);
    }

    /// <summary>All active lines of a directive, in file order.</summary>
    public List<Directive> All(string name)
    {
        var found = new List<Directive>();
        for (var i = 0; i < _lines.Count; i++)
        {
            var tokens = Tokenize(_lines[i]);
            if (tokens.Count > 0 && tokens[0].Equals(name, StringComparison.OrdinalIgnoreCase))
                found.Add(new Directive(i, name, tokens.Skip(1).ToList()));
        }
        return found;
    }

    /// <summary>The directive that counts (the last one), or null.</summary>
    public Directive? Last(string name)
    {
        var all = All(name);
        return all.Count > 0 ? all[all.Count - 1] : null;
    }

    public bool Has(string name) => Last(name) != null;

    /// <summary>
    /// Sets a directive to the given arguments: rewrites its last line, comments
    /// out earlier ones, or adds a line (after the commented-out example in the
    /// stock redis.conf, if there is one, else at the end).
    /// </summary>
    public void Set(string name, params string[] arguments)
    {
        var line = name + (arguments.Length > 0 ? " " + string.Join(" ", arguments.Select(Quote)) : "");
        var all = All(name);
        if (all.Count > 0)
        {
            foreach (var earlier in all.Take(all.Count - 1))
                _lines[earlier.Line] = Disabled(earlier);
            _lines[all[all.Count - 1].Line] = line;
            return;
        }
        Insert(name, [line]);
    }

    /// <summary>Comments out every active line of a directive, so Redis uses its default.</summary>
    public void Remove(string name)
    {
        foreach (var directive in All(name))
            _lines[directive.Line] = Disabled(directive);
    }

    /// <summary>Directives whose value must not stay readable once commented out.</summary>
    private static readonly string[] Secrets = ["requirepass", "masterauth"];

    private string Disabled(Directive directive) =>
        Secrets.Contains(directive.Name, StringComparer.OrdinalIgnoreCase)
            ? DisabledMark + directive.Name + " (old value removed)"
            : DisabledMark + _lines[directive.Line].Trim();

    /// <summary>
    /// Replaces all "save" lines with the given rules ("save" lines add up in
    /// Redis, so they are handled as one setting). An empty list writes
    /// save "", which turns snapshots off.
    /// </summary>
    public void SetSaveRules(IReadOnlyList<SaveRule> rules)
    {
        var lines = rules.Count == 0
            ? ["save \"\""]
            : new List<string> { "save " + string.Join(" ", rules.Select(r => $"{r.Seconds} {r.Changes}")) };
        var all = All("save");
        if (all.Count == 0)
        {
            Insert("save", lines);
            return;
        }
        var last = all[all.Count - 1].Line;
        foreach (var directive in all.Take(all.Count - 1))
            _lines[directive.Line] = Disabled(directive);
        _lines[last] = lines[0];
    }

    private void Insert(string name, List<string> lines)
    {
        // The stock redis.conf documents most options with a commented-out
        // example such as "# maxmemory <bytes>": add the setting right after it.
        for (var i = _lines.Count - 1; i >= 0; i--)
        {
            var trimmed = _lines[i].TrimStart();
            if (!trimmed.StartsWith("#", StringComparison.Ordinal))
                continue;
            var tokens = Tokenize(trimmed.TrimStart('#'));
            if (tokens.Count > 0 && tokens[0].Equals(name, StringComparison.OrdinalIgnoreCase)
                && !trimmed.StartsWith(DisabledMark, StringComparison.Ordinal))
            {
                _lines.InsertRange(i + 1, lines);
                return;
            }
        }

        if (!_lines.Any(l => l.Trim() == AppendedHeader))
        {
            if (_lines.Count > 0 && _lines[_lines.Count - 1].Trim().Length > 0)
                _lines.Add("");
            _lines.Add(AppendedHeader);
        }
        _lines.AddRange(lines);
    }

    /// <summary>Quotes a value for redis.conf if it needs it.</summary>
    public static string Quote(string value)
    {
        if (value.Length > 0 && value.All(c => c > ' ' && c < 127 && c != '"' && c != '\'' && c != '\\'))
            return value;
        var text = new StringBuilder("\"");
        foreach (var c in value)
        {
            switch (c)
            {
                case '"': text.Append("\\\""); break;
                case '\\': text.Append("\\\\"); break;
                case '\n': text.Append("\\n"); break;
                case '\r': text.Append("\\r"); break;
                case '\t': text.Append("\\t"); break;
                default: text.Append(c); break;
            }
        }
        return text.Append('"').ToString();
    }

    /// <summary>
    /// Splits a redis.conf line into arguments the way Redis does
    /// (sdssplitargs): double quotes with backslash escapes (\n, \xHH, ...),
    /// single quotes with only \' escaped. Comment and blank lines give no
    /// arguments. A line Redis can't read (unbalanced quotes) gives the
    /// arguments read so far; <see cref="TryTokenize"/> tells.
    /// </summary>
    public static List<string> Tokenize(string line)
    {
        TryTokenize(line, out var tokens);
        return tokens;
    }

    /// <summary>Like <see cref="Tokenize"/>; false when Redis would refuse the line ("Unbalanced quotes").</summary>
    public static bool TryTokenize(string line, out List<string> tokens)
    {
        tokens = [];
        // Redis trims spaces, tabs and line ends and skips comment lines.
        var text = line.Trim(' ', '\t', '\r', '\n');
        if (text.Length == 0 || text[0] == '#')
            return true;

        var i = 0;
        while (true)
        {
            while (i < text.Length && IsSpace(text[i]))
                i++;
            if (i >= text.Length)
                return true;

            var current = new StringBuilder();
            var inDouble = false;
            var inSingle = false;
            while (true)
            {
                if (inDouble)
                {
                    if (i >= text.Length)
                        return Unbalanced(tokens, current);
                    var c = text[i];
                    if (c == '\\' && i + 3 < text.Length && text[i + 1] == 'x' && IsHex(text[i + 2]) && IsHex(text[i + 3]))
                    {
                        current.Append((char)Convert.ToInt32(text.Substring(i + 2, 2), 16));
                        i += 3;
                    }
                    else if (c == '\\' && i + 1 < text.Length)
                    {
                        i++;
                        current.Append(text[i] switch { 'n' => '\n', 'r' => '\r', 't' => '\t', 'b' => '\b', 'a' => '\a', var other => other });
                    }
                    else if (c == '"')
                    {
                        // The closing quote must be followed by a space or the end.
                        if (i + 1 < text.Length && !IsSpace(text[i + 1]))
                            return Unbalanced(tokens, current);
                        i++;
                        break;
                    }
                    else
                    {
                        current.Append(c);
                    }
                }
                else if (inSingle)
                {
                    if (i >= text.Length)
                        return Unbalanced(tokens, current);
                    var c = text[i];
                    if (c == '\\' && i + 1 < text.Length && text[i + 1] == '\'')
                    {
                        i++;
                        current.Append('\'');
                    }
                    else if (c == '\'')
                    {
                        if (i + 1 < text.Length && !IsSpace(text[i + 1]))
                            return Unbalanced(tokens, current);
                        i++;
                        break;
                    }
                    else
                    {
                        current.Append(c);
                    }
                }
                else
                {
                    if (i >= text.Length || IsSpace(text[i]) || text[i] == '\0')
                        break;
                    if (text[i] == '"')
                        inDouble = true;
                    else if (text[i] == '\'')
                        inSingle = true;
                    else
                        current.Append(text[i]);
                }
                i++;
            }
            tokens.Add(current.ToString());
        }
    }

    private static bool Unbalanced(List<string> tokens, StringBuilder current)
    {
        tokens.Add(current.ToString());
        return false;
    }

    private static bool IsSpace(char c) => c is ' ' or '\t' or '\n' or '\r' or '\v' or '\f';

    private static bool IsHex(char c) => c is >= '0' and <= '9' or >= 'a' and <= 'f' or >= 'A' and <= 'F';

    /// <summary>
    /// Lines Redis would refuse at startup because of their quotes, as
    /// "line 12: ...". The editor saves nothing while there are any.
    /// </summary>
    public List<string> Problems()
    {
        var problems = new List<string>();
        for (var i = 0; i < _lines.Count; i++)
        {
            if (!TryTokenize(_lines[i], out var tokens))
            {
                var text = _lines[i].Trim();
                if (tokens.Count > 1 && Secrets.Contains(tokens[0], StringComparer.OrdinalIgnoreCase))
                    text = tokens[0] + " (value hidden)";
                problems.Add($"line {i + 1}: {(text.Length > 80 ? text.Substring(0, 80) + "..." : text)}");
            }
        }
        return problems;
    }
}
