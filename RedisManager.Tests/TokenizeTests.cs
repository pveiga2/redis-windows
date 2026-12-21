using RedisManager.Services;
using Xunit;

namespace RedisManager.Tests;

/// <summary>redis.conf lines are split exactly as Redis's sdssplitargs does.</summary>
public class TokenizeTests
{
    [Theory]
    [InlineData("dir \"\\x43:\\\\Redis\"", new[] { "dir", "C:\\Redis" })]
    [InlineData("a \"\\x4\"", new[] { "a", "x4" })]
    [InlineData("a b\"c d\"", new[] { "a", "bc d" })]
    [InlineData("a 'it\\'s'", new[] { "a", "it's" })]
    [InlineData("a 'no \\n escape'", new[] { "a", "no \\n escape" })]
    [InlineData("a \"\\b\\a\"", new[] { "a", "\b\a" })]
    [InlineData("a\t\"\"\t''", new[] { "a", "", "" })]
    public void Splits_like_Redis(string line, string[] expected)
    {
        Assert.True(RedisConfigFile.TryTokenize(line, out var tokens));
        Assert.Equal(expected, tokens);
    }

    [Theory]
    [InlineData("dir \"C:\\Redis")]
    [InlineData("dir 'C:\\Redis")]
    [InlineData("dir \"a\"b")]
    [InlineData("dir 'a'b")]
    [InlineData("requirepass \"abc")]
    public void Lines_Redis_refuses(string line)
    {
        Assert.False(RedisConfigFile.TryTokenize(line, out var tokens));
        Assert.NotEmpty(tokens);
    }

    [Fact]
    public void Problems_names_the_lines()
    {
        var file = RedisConfigFile.Parse("port 6379\n# a \"comment\n\ndir \"C:\\Redis\nloglevel notice\n");
        Assert.Equal(["line 4: dir \"C:\\Redis"], file.Problems());
        Assert.Empty(RedisConfigFile.Parse(RedisConfigFileTests.Stock).Problems());
    }

    [Fact]
    public void Problems_hide_passwords()
    {
        var problems = RedisConfigFile.Parse("requirepass \"Secret-Password-1\nmasterauth 'Other-Secret\n").Problems();
        Assert.Equal(["line 1: requirepass (value hidden)", "line 2: masterauth (value hidden)"], problems);
    }
}

public class ErrorTextTests
{
    [Fact]
    public void Joins_inner_messages_once()
    {
        var ex = new InvalidOperationException("Cannot start service Redis on computer '.'.",
            new System.ComponentModel.Win32Exception(5, "Access is denied."));
        Assert.Equal("Cannot start service Redis on computer '.': Access is denied.", ErrorText.Describe(ex));
        Assert.Equal("Same.", ErrorText.Describe(new Exception("Same.", new Exception("Same"))));
    }
}
