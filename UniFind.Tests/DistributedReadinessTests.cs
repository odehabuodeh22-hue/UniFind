using UniFind.Services;
using Xunit;

namespace UniFind.Tests;

public class DistributedReadinessTests
{
    [Fact]
    public async Task LocalPresenceTracksMultipleConnectionsPerUser()
    {
        var presence = new LocalOnlinePresence();
        await presence.ConnectedAsync(42, "connection-a");
        await presence.ConnectedAsync(42, "connection-b");

        Assert.True(await presence.IsOnlineAsync(42));
        await presence.DisconnectedAsync(42, "connection-a");
        Assert.True(await presence.IsOnlineAsync(42));
        await presence.DisconnectedAsync(42, "connection-b");
        Assert.False(await presence.IsOnlineAsync(42));
    }

    [Fact]
    public async Task LocalChatLimiterAllowsTwentyMessagesPerMinute()
    {
        var limiter = new LocalChatMessageRateLimiter();
        for (var i = 0; i < 20; i++)
            Assert.True(await limiter.TryAcquireAsync(7));
        Assert.False(await limiter.TryAcquireAsync(7));
    }
    [Fact]
    public async Task LocalDistributedLimiterSeparatesPoliciesAndPartitions()
    {
        var limiter = new LocalDistributedRequestRateLimiter();
        for (var i = 0; i < 2; i++)
            Assert.True(await limiter.TryAcquireAsync("auth", "ip:127.0.0.1", 2, TimeSpan.FromMinutes(1)));
        Assert.False(await limiter.TryAcquireAsync("auth", "ip:127.0.0.1", 2, TimeSpan.FromMinutes(1)));
        Assert.True(await limiter.TryAcquireAsync("auth", "ip:127.0.0.2", 2, TimeSpan.FromMinutes(1)));
        Assert.True(await limiter.TryAcquireAsync("verify", "ip:127.0.0.1", 2, TimeSpan.FromMinutes(1)));
    }

}
