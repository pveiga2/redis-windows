using RedisManager.Services;
using Xunit;

namespace RedisManager.Tests;

public class EventTextTests
{
    [Theory]
    [InlineData("Category: RedisService.Events\r\nEventId: 1000\r\n\r\nRedis 8.12.2 started (port 6379).\r\n", "Redis 8.12.2 started (port 6379).")]
    [InlineData("Category: RedisService.Events\nEventId: 1003\n\nRedis exited unexpectedly.\nSecond line.", "Redis exited unexpectedly.\nSecond line.")]
    [InlineData("Category: Microsoft.Hosting.Lifetime\r\n\r\nHosting failed to start", "Hosting failed to start")]
    [InlineData("The Redis service entered the stopped state.", "The Redis service entered the stopped state.")]
    [InlineData("Redis said: Category: x\nEventId: 1", "Redis said: Category: x\nEventId: 1")]
    [InlineData("Category: RedisService.Events\nEventId: 1\n", "Category: RedisService.Events\nEventId: 1")]
    public void Leaves_out_the_technical_lines_at_the_start(string text, string shown) =>
        Assert.Equal(shown, EventText.Clean(text));
}
