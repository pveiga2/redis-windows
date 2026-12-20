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
    /// (sdssplitargs): double quotes with backslash escapes, single quotes
    /// without. Comment and blank lines give no arguments.
    /// </summary>
    public static List<string> Tokenize(string line)
    {
        var tokens = new List<string>();
        var trimmed = line.Trim();
        if (trimmed.Length == 0 || trimmed[0] == '#')
            return tokens;

        var i = 0;
        while (i < trimmed.Length)
        {
            while (i < trimmed.Length && char.IsWhiteSpace(trimmed[i]))
                i++;
            if (i >= trimmed.Length)
                break;
            var current = new StringBuilder();
            var quote = trimmed[i] is '"' or '\'' ? trimmed[i++] : '\0';
            while (i < trimmed.Length)
            {
                var c = trimmed[i];
                if (quote == '"' && c == '\\' && i + 1 < trimmed.Length)
                {
                    var next = trimmed[++i];
                    current.Append(next switch { 'n' => '\n', 'r' => '\r', 't' => '\t', 'a' => '\a', 'b' => '\b', _ => next });
                    i++;
                    continue;
                }
                if (quote != '\0' && c == quote)
                {
                    i++;
                    break;
                }
                if (quote == '\0' && char.IsWhiteSpace(c))
                    break;
                current.Append(c);
                i++;
            }
            tokens.Add(current.ToString());
        }
        return tokens;
    }
}
