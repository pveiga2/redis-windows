using System.Net;
using System.Net.Sockets;
using System.Text;
using RedisManager.Services;
using Xunit;

namespace RedisManager.Tests;

public class RedisProbeTests
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);

    private static int ClosedPort()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port;
    }

    [Fact]
    public void Responding()
    {
        using var redis = new FakeRedis(_ => FakeRedis.Status("PONG"));
        Assert.Equal(Health.Responding, RedisProbe.Check("127.0.0.1", redis.Port, null, Timeout));
        Assert.Equal(["PING"], redis.Commands);
    }

    [Fact]
    public void Logs_in_first_when_there_is_a_password()
    {
        using var redis = new FakeRedis(c => c[0] == "AUTH" ? FakeRedis.Status("OK") : FakeRedis.Status("PONG"));
        Assert.Equal(Health.Responding, RedisProbe.Check("127.0.0.1", redis.Port, "Secret-Password-1", Timeout));
        Assert.Equal(["AUTH Secret-Password-1", "PING"], redis.Commands);
    }

    [Theory]
    [InlineData(null, "NOAUTH Authentication required.")]
    [InlineData("wrong", "WRONGPASS invalid username-password pair or user is disabled.")]
    [InlineData("wrong", "ERR invalid password")]
    public void Needs_password(string? password, string error)
    {
        using var redis = new FakeRedis(c => c[0] == "AUTH" ? FakeRedis.Error(error) : FakeRedis.Error("NOAUTH Authentication required."));
        Assert.Equal(Health.NeedsPassword, RedisProbe.Check("127.0.0.1", redis.Port, password, Timeout));
    }

    [Fact]
    public void Password_given_but_none_needed_is_fine()
    {
        using var redis = new FakeRedis(c => c[0] == "AUTH"
            ? FakeRedis.Error("ERR AUTH <password> called without any password configured for the default user.")
            : FakeRedis.Status("PONG"));
        Assert.Equal(Health.Responding, RedisProbe.Check("127.0.0.1", redis.Port, "x", Timeout));
    }

    [Fact]
    public void Renamed_PING_still_means_Redis_answers()
    {
        using var redis = new FakeRedis(_ => FakeRedis.Error("ERR unknown command 'PING'"));
        Assert.Equal(Health.Responding, RedisProbe.Check("127.0.0.1", redis.Port, null, Timeout));
    }

    [Fact]
    public void Nothing_listening()
    {
        Assert.Equal(Health.NotResponding, RedisProbe.Check("127.0.0.1", ClosedPort(), null, TimeSpan.FromMilliseconds(500)));
        Assert.Null(RedisProbe.UsedDatabases("127.0.0.1", ClosedPort(), null, TimeSpan.FromMilliseconds(500)));
        Assert.Null(RedisProbe.KeyCount("127.0.0.1", ClosedPort(), null, TimeSpan.FromMilliseconds(500)));
        Assert.Equal("Redis does not answer.", RedisProbe.Save("127.0.0.1", ClosedPort(), null, TimeSpan.FromMilliseconds(500)));
    }

    [Fact]
    public void Something_that_is_not_Redis()
    {
        using var redis = new FakeRedis(_ => "HTTP/1.1 400 Bad Request\r\n\r\n");
        Assert.Equal(Health.NotResponding, RedisProbe.Check("127.0.0.1", redis.Port, null, Timeout));
    }

    [Fact]
    public void Used_databases()
    {
        using var redis = new FakeRedis(_ => FakeRedis.Bulk("# Keyspace\r\ndb0:keys=12,expires=3,avg_ttl=0\r\ndb5:keys=1,expires=0,avg_ttl=0\r\n"));
        Assert.Equal([0, 5], RedisProbe.UsedDatabases("127.0.0.1", redis.Port, null, Timeout));
        Assert.Equal(["INFO keyspace"], redis.Commands);
    }

    [Fact]
    public void No_databases_used()
    {
        using var redis = new FakeRedis(_ => FakeRedis.Bulk("# Keyspace\r\n"));
        Assert.Equal([], RedisProbe.UsedDatabases("127.0.0.1", redis.Port, null, Timeout));
    }

    [Fact]
    public void Wrong_password_gives_no_answer()
    {
        using var redis = new FakeRedis(c => c[0] == "AUTH" ? FakeRedis.Error("WRONGPASS nope") : FakeRedis.Bulk("db0:keys=1\r\n"));
        Assert.Null(RedisProbe.UsedDatabases("127.0.0.1", redis.Port, "wrong", Timeout));
    }

    [Fact]
    public void Key_count_adds_up_all_databases()
    {
        using var redis = new FakeRedis(_ => FakeRedis.Bulk("# Keyspace\r\ndb0:keys=12,expires=3,avg_ttl=0\r\ndb5:keys=1,expires=0,avg_ttl=0\r\n"));
        Assert.Equal(13, RedisProbe.KeyCount("127.0.0.1", redis.Port, null, Timeout));
        Assert.Equal(["INFO keyspace"], redis.Commands);
    }

    [Theory]
    [InlineData("# Keyspace\r\n", 0)]
    [InlineData("db0:keys=3000000000,expires=0,avg_ttl=0\r\n", 3000000000)]
    [InlineData("db0:expires=1,keys=7\r\ndb1:keys=x\r\nkeys=99\r\n", 7)]
    public void Parses_key_counts(string info, long expected) =>
        Assert.Equal(expected, RedisProbe.ParseKeyCount(info));

    [Fact]
    public void Save()
    {
        using var redis = new FakeRedis(_ => FakeRedis.Status("OK"));
        Assert.Null(RedisProbe.Save("127.0.0.1", redis.Port, null, Timeout));
        Assert.Equal(["SAVE"], redis.Commands);
    }

    [Fact]
    public void Failed_save_says_why()
    {
        using var redis = new FakeRedis(_ => FakeRedis.Error("ERR Background save already in progress"));
        Assert.Equal("ERR Background save already in progress", RedisProbe.Save("127.0.0.1", redis.Port, null, Timeout));
    }

    [Fact]
    public void Parses_INFO()
    {
        var info = RedisProbe.ParseInfo("# Persistence\r\nloading:0\r\naof_enabled:1\r\n\r\nweird line\r\nrdb_last_bgsave_status:ok\r\n");
        Assert.Equal("0", info["loading"]);
        Assert.Equal("1", info["aof_enabled"]);
        Assert.Equal("ok", info["rdb_last_bgsave_status"]);
        Assert.Equal(3, info.Count);
    }
}

public class RedisClientTests
{
    private static RedisReply Read(string raw) => new RedisClient(new MemoryStream(Encoding.UTF8.GetBytes(raw))).ReadReply();

    [Fact]
    public void Reads_every_reply_kind()
    {
        Assert.Equal("PONG", Read("+PONG\r\n").Text);
        Assert.True(Read("-ERR x\r\n").IsError);
        Assert.Equal("42", Read(":42\r\n").Text);
        Assert.Equal("a\r\nb", Read("$4\r\na\r\nb\r\n").Text);
        Assert.Equal(ReplyKind.Null, Read("$-1\r\n").Kind);
        Assert.Equal(ReplyKind.Null, Read("*-1\r\n").Kind);
        var array = Read("*2\r\n$9\r\nmaxmemory\r\n$1\r\n0\r\n");
        Assert.Equal(["maxmemory", "0"], array.Items.Select(i => i.Text));
        Assert.Equal("Ünïcödé", Read("$11\r\nÜnïcödé\r\n").Text);
    }

    [Theory]
    [InlineData("")]
    [InlineData("+PONG")]
    [InlineData("?what\r\n")]
    [InlineData("$5\r\nab\r\n")]
    [InlineData("$abc\r\n")]
    [InlineData("$999999999\r\n")]
    [InlineData("*2\r\n+OK\r\n")]
    public void Broken_replies_throw_IOException(string raw) => Assert.Throws<IOException>(() => Read(raw));

    [Fact]
    public void Encodes_commands()
    {
        Assert.Equal("*3\r\n$6\r\nCONFIG\r\n$3\r\nGET\r\n$3\r\nhé\r\n", Encoding.UTF8.GetString(RedisClient.Encode("CONFIG", "GET", "hé")));
    }
}
