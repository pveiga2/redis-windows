using System.Text;
using RedisManager.Services;
using Xunit;

namespace RedisManager.Tests;

public class RedisConfigFileTests
{
    /// <summary>A few lines in the style of the stock redis.conf.</summary>
    internal const string Stock =
        "# Redis configuration file example.\n" +
        "#\n" +
        "# bind 192.168.1.100 10.0.0.1\n" +
        "bind 127.0.0.1 -::1\n" +
        "\n" +
        "protected-mode yes\n" +
        "port 6379\n" +
        "timeout 0\n" +
        "\n" +
        "# requirepass foobared\n" +
        "\n" +
        "# maxclients 10000\n" +
        "\n" +
        "# maxmemory <bytes>\n" +
        "\n" +
        "# maxmemory-policy noeviction\n" +
        "\n" +
        "# save 3600 1 300 100 60 10000\n" +
        "\n" +
        "appendonly no\n" +
        "databases 16\n" +
        "loglevel notice\n" +
        "logfile \"\"\n";

    [Fact]
    public void Unchanged_file_is_written_back_byte_for_byte()
    {
        foreach (var text in new[] { Stock, Stock.Replace("\n", "\r\n"), Stock.TrimEnd('\n'), "", "\n", "port 1", "\r\n\r\n" })
        {
            var file = RedisConfigFile.Parse(text);
            Assert.Equal(text, file.Text);
        }
    }

    [Fact]
    public void Byte_order_mark_is_kept()
    {
        var bytes = new byte[] { 0xEF, 0xBB, 0xBF }.Concat(Encoding.UTF8.GetBytes("port 6380\r\n")).ToArray();
        var file = RedisConfigFile.Parse(bytes);
        Assert.Equal("6380", file.Last("port")!.Value);
        Assert.Equal(bytes, file.ToBytes());

        file.Set("port", "6381");
        Assert.Equal(new byte[] { 0xEF, 0xBB, 0xBF }.Concat(Encoding.UTF8.GetBytes("port 6381\r\n")), file.ToBytes());
    }

    [Fact]
    public void No_byte_order_mark_is_added()
    {
        var file = RedisConfigFile.Parse(Encoding.UTF8.GetBytes("port 6380\n"));
        file.Set("port", "1");
        Assert.Equal(Encoding.UTF8.GetBytes("port 1\n"), file.ToBytes());
    }

    [Fact]
    public void Set_rewrites_the_existing_line_in_place_and_keeps_everything_else()
    {
        var file = RedisConfigFile.Parse(Stock);
        file.Set("port", "6380");
        Assert.Equal(Stock.Replace("port 6379\n", "port 6380\n"), file.Text);
    }

    [Fact]
    public void Set_keeps_the_line_endings()
    {
        var crlf = Stock.Replace("\n", "\r\n");
        var file = RedisConfigFile.Parse(crlf);
        file.Set("maxmemory", "1gb");
        Assert.DoesNotContain("\n", file.Text.Replace("\r\n", ""));
        Assert.Contains("# maxmemory <bytes>\r\nmaxmemory 1gb\r\n", file.Text);
    }

    [Fact]
    public void Last_directive_wins_and_earlier_ones_are_commented_out()
    {
        var file = RedisConfigFile.Parse("port 1\nport 2\n# port 3\nPORT 4\n");
        Assert.Equal("4", file.Last("port")!.Value);
        Assert.Equal(3, file.All("port").Count);

        file.Set("port", "5");
        Assert.Equal(
            RedisConfigFile.DisabledMark + "port 1\n" +
            RedisConfigFile.DisabledMark + "port 2\n" +
            "# port 3\n" +
            "port 5\n", file.Text);
        Assert.Single(file.All("port"));
    }

    [Fact]
    public void New_setting_goes_after_the_commented_out_example()
    {
        var file = RedisConfigFile.Parse(Stock);
        file.Set("maxmemory", "512mb");
        Assert.Contains("# maxmemory <bytes>\nmaxmemory 512mb\n", file.Text);
        // Not after "# maxmemory-policy ...": that is another directive.
        file.Set("maxmemory-policy", "allkeys-lru");
        Assert.Contains("# maxmemory-policy noeviction\nmaxmemory-policy allkeys-lru\n", file.Text);
    }

    [Fact]
    public void New_setting_without_an_example_goes_under_one_header_at_the_end()
    {
        var file = RedisConfigFile.Parse("port 6379\n");
        file.Set("hz", "20");
        file.Set("lazyfree-lazy-eviction", "yes");
        Assert.Equal("port 6379\n\n# Settings added by Redis Manager\nhz 20\nlazyfree-lazy-eviction yes\n", file.Text);
    }

    [Fact]
    public void Lines_commented_out_by_the_editor_are_not_used_as_examples()
    {
        var file = RedisConfigFile.Parse("port 6379\nmaxclients 100\n");
        file.Remove("maxclients");
        file.Set("maxclients", "200");
        Assert.Equal(1, file.Text.Split('\n').Count(l => l == "maxclients 200"));
        Assert.EndsWith("# Settings added by Redis Manager\nmaxclients 200\n", file.Text);
    }

    [Fact]
    public void Remove_comments_out_every_line()
    {
        var file = RedisConfigFile.Parse("maxmemory 1gb\nmaxmemory 2gb\n");
        file.Remove("maxmemory");
        Assert.Null(file.Last("maxmemory"));
        Assert.Equal(RedisConfigFile.DisabledMark + "maxmemory 1gb\n" + RedisConfigFile.DisabledMark + "maxmemory 2gb\n", file.Text);
    }

    [Theory]
    [InlineData("requirepass")]
    [InlineData("masterauth")]
    public void Secrets_are_not_left_readable_when_commented_out(string name)
    {
        var file = RedisConfigFile.Parse($"{name} OldSecret123\n{name} Second-Secret\n");
        file.Set(name, "NewSecret");
        Assert.DoesNotContain("OldSecret123", file.Text);
        Assert.DoesNotContain("Second-Secret", file.Text);
        Assert.Equal("NewSecret", file.Last(name)!.Value);

        file.Remove(name);
        Assert.DoesNotContain("NewSecret", file.Text);
    }

    [Fact]
    public void Save_rules_replace_all_save_lines()
    {
        var file = RedisConfigFile.Parse("save 900 1\nsave 300 10\nappendonly no\n");
        file.SetSaveRules([new SaveRule(3600, 1), new SaveRule(60, 10000)]);
        Assert.Equal(RedisConfigFile.DisabledMark + "save 900 1\nsave 3600 1 60 10000\nappendonly no\n", file.Text);

        file.SetSaveRules([]);
        Assert.Equal(RedisConfigFile.DisabledMark + "save 900 1\nsave \"\"\nappendonly no\n", file.Text);
    }

    [Fact]
    public void Save_rules_are_added_after_the_example()
    {
        var file = RedisConfigFile.Parse(Stock);
        file.SetSaveRules([]);
        Assert.Contains("# save 3600 1 300 100 60 10000\nsave \"\"\n", file.Text);
    }

    [Fact]
    public void Clone_is_independent()
    {
        var file = RedisConfigFile.Parse("port 1\n");
        var copy = file.Clone();
        copy.Set("port", "2");
        Assert.Equal("port 1\n", file.Text);
        Assert.Equal("port 2\n", copy.Text);
    }

    [Theory]
    [InlineData("abc", "abc")]
    [InlineData("", "\"\"")]
    [InlineData("a b", "\"a b\"")]
    [InlineData("C:\\Redis\\data", "\"C:\\\\Redis\\\\data\"")]
    [InlineData("say \"hi\"", "\"say \\\"hi\\\"\"")]
    [InlineData("it's", "\"it's\"")]
    [InlineData("tab\there", "\"tab\\there\"")]
    public void Quote(string value, string expected) => Assert.Equal(expected, RedisConfigFile.Quote(value));

    [Theory]
    [InlineData("abc")]
    [InlineData("")]
    [InlineData("a b  c")]
    [InlineData("C:\\Redis\\data")]
    [InlineData("say \"hi\" it's")]
    [InlineData("new\nline\r\ttab")]
    [InlineData("Ünïcödé")]
    public void Quoted_values_read_back_unchanged(string value)
    {
        var tokens = RedisConfigFile.Tokenize("dir " + RedisConfigFile.Quote(value));
        Assert.Equal(["dir", value], tokens);
    }

    [Theory]
    [InlineData("", new string[0])]
    [InlineData("   ", new string[0])]
    [InlineData("# port 6379", new string[0])]
    [InlineData("   # port 6379", new string[0])]
    [InlineData("port 6379", new[] { "port", "6379" })]
    [InlineData("  bind   127.0.0.1\t-::1  ", new[] { "bind", "127.0.0.1", "-::1" })]
    [InlineData("save \"\"", new[] { "save", "" })]
    [InlineData("logfile ''", new[] { "logfile", "" })]
    [InlineData("dir 'C:\\Redis'", new[] { "dir", "C:\\Redis" })]
    [InlineData("requirepass \"a\\\"b\"", new[] { "requirepass", "a\"b" })]
    [InlineData("requirepass \"a\\nb\"", new[] { "requirepass", "a\nb" })]
    public void Tokenize(string line, string[] expected) => Assert.Equal(expected, RedisConfigFile.Tokenize(line));
}
