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
        Assert.Null(RedisProbe.ConfigGet("127.0.0.1", ClosedPort(), null, "appendonly", TimeSpan.FromMilliseconds(500)));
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
    public void Config_get()
    {
        using var redis = new FakeRedis(_ => FakeRedis.Array("appendonly", "no"));
        Assert.Equal("no", RedisProbe.ConfigGet("127.0.0.1", redis.Port, null, "appendonly", Timeout));
        Assert.Equal(["CONFIG GET appendonly"], redis.Commands);
    }

    [Fact]
    public void Renamed_CONFIG_gives_no_answer()
    {
        using var redis = new FakeRedis(_ => FakeRedis.Error("ERR unknown command 'CONFIG', with args beginning with: 'GET' 'appendonly' "));
        Assert.Null(RedisProbe.ConfigGet("127.0.0.1", redis.Port, null, "appendonly", Timeout));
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

    /// <summary>A Redis whose change-log rewrite takes <paramref name="busyPolls"/> INFO calls and then ends with <paramref name="status"/>.</summary>
    private static FakeRedis RewritingRedis(int busyPolls, string status = "ok", string? setError = null)
    {
        var polls = 0;
        return new FakeRedis(c =>
        {
            if (c[0] == "CONFIG")
                return setError != null ? FakeRedis.Error(setError) : FakeRedis.Status("OK");
            var busy = polls++ < busyPolls;
            return FakeRedis.Bulk($"# Persistence\r\naof_enabled:1\r\naof_rewrite_in_progress:{(busy ? 1 : 0)}\r\naof_rewrite_scheduled:0\r\naof_last_bgrewrite_status:{status}\r\n");
        });
    }

    private static void TurnOn(FakeRedis redis, TimeSpan maxWait)
    {
        using var client = RedisClient.Connect("127.0.0.1", redis.Port, Timeout)!;
        RedisProbe.TurnOnAppendOnly(client, maxWait, new Progress<string>(), TimeSpan.FromMilliseconds(10));
    }

    [Fact]
    public void Turning_on_the_change_log_waits_until_Redis_has_written_it()
    {
        using var redis = RewritingRedis(busyPolls: 3);
        TurnOn(redis, Timeout);
        Assert.Equal("CONFIG SET appendonly yes", redis.Commands[0]);
        Assert.Equal(5, redis.Commands.Count); // CONFIG SET, 3 busy INFO, 1 done
    }

    [Fact]
    public void Turning_on_the_change_log_reports_a_failed_rewrite()
    {
        using var redis = RewritingRedis(busyPolls: 1, status: "err");
        var ex = Assert.Throws<OperationFailedException>(() => TurnOn(redis, Timeout));
        Assert.Contains("could not write the change log", ex.Message);
    }

    [Fact]
    public void Turning_on_the_change_log_reports_a_refusal()
    {
        using var redis = RewritingRedis(busyPolls: 0, setError: "ERR unknown command 'CONFIG'");
        var ex = Assert.Throws<OperationFailedException>(() => TurnOn(redis, Timeout));
        Assert.Contains("refused", ex.Message);
    }

    [Fact]
    public void Turning_on_the_change_log_gives_up_after_the_time_limit()
    {
        using var redis = RewritingRedis(busyPolls: int.MaxValue);
        var ex = Assert.Throws<OperationFailedException>(() => TurnOn(redis, TimeSpan.FromMilliseconds(100)));
        Assert.Contains("still writing", ex.Message);
    }

    [Fact]
    public void Turning_off_the_change_log()
    {
        using var redis = new FakeRedis(_ => FakeRedis.Status("OK"));
        Assert.True(RedisProbe.TurnOffAppendOnly("127.0.0.1", redis.Port, null));
        Assert.Equal(["CONFIG SET appendonly no"], redis.Commands);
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
