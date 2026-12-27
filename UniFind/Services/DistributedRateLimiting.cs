using System.Collections.Concurrent;
using System.Security.Claims;
using Microsoft.AspNetCore.RateLimiting;
using StackExchange.Redis;

namespace UniFind.Services;

public interface IDistributedRequestRateLimiter
{
    Task<bool> TryAcquireAsync(string policy, string partition, int permitLimit, TimeSpan window);
}

/// <summary>Cross-replica fixed-window limiter backed by an atomic Redis script.</summary>
public sealed class RedisDistributedRequestRateLimiter : IDistributedRequestRateLimiter
{
    private const string Script = "local n=redis.call('INCR',KEYS[1]); if n==1 then redis.call('PEXPIRE',KEYS[1],ARGV[1]); end; return n";
    private readonly IDatabase _database;
    public RedisDistributedRequestRateLimiter(IConnectionMultiplexer connection) => _database = connection.GetDatabase();

    public async Task<bool> TryAcquireAsync(string policy, string partition, int permitLimit, TimeSpan window)
    {
        var seconds = Math.Max(1, (long)Math.Ceiling(window.TotalSeconds));
        var bucket = DateTimeOffset.UtcNow.ToUnixTimeSeconds() / seconds;
        var key = (RedisKey)$"unifind:ratelimit:http:{policy}:{partition}:{bucket}";
        var count = (long)await _database.ScriptEvaluateAsync(
            Script, new[] { key }, new RedisValue[] { (long)window.TotalMilliseconds });
        return count <= permitLimit;
    }
}

/// <summary>Single-process fallback for local development only.</summary>
public sealed class LocalDistributedRequestRateLimiter : IDistributedRequestRateLimiter
{
    private sealed class WindowCounter { public long Bucket; public int Count; public readonly object Gate = new(); }
    private readonly ConcurrentDictionary<string, WindowCounter> _counters = new(StringComparer.Ordinal);

    public Task<bool> TryAcquireAsync(string policy, string partition, int permitLimit, TimeSpan window)
    {
        var seconds = Math.Max(1, (long)Math.Ceiling(window.TotalSeconds));
        var bucket = DateTimeOffset.UtcNow.ToUnixTimeSeconds() / seconds;
        var key = $"{policy}:{partition}";
        var counter = _counters.GetOrAdd(key, _ => new WindowCounter { Bucket = bucket });
        lock (counter.Gate)
        {
            if (counter.Bucket != bucket) { counter.Bucket = bucket; counter.Count = 0; }
            counter.Count++;
            return Task.FromResult(counter.Count <= permitLimit);
        }
    }
}

/// <summary>Enforces endpoint EnableRateLimiting metadata using a shared Redis counter.</summary>
public sealed class DistributedRateLimitMiddleware
{
    private static readonly TimeSpan Window = TimeSpan.FromMinutes(1);
    private readonly RequestDelegate _next;
    public DistributedRateLimitMiddleware(RequestDelegate next) => _next = next;

    public async Task InvokeAsync(HttpContext context, IDistributedRequestRateLimiter limiter)
    {
        var policy = context.GetEndpoint()?.Metadata.GetMetadata<EnableRateLimitingAttribute>()?.PolicyName;
        if (string.IsNullOrWhiteSpace(policy)) { await _next(context); return; }

        var remoteIp = context.Connection.RemoteIpAddress?.MapToIPv4().ToString() ?? "unknown";
        var userId = context.User.FindFirstValue(ClaimTypes.NameIdentifier);
        var (partition, limit) = policy switch
        {
            "auth" => ($"ip:{remoteIp}", 8),
            "verify" => ($"user:{userId ?? remoteIp}", 10),
            "user-action" => ($"user:{userId ?? remoteIp}", 12),
            _ => ($"ip:{remoteIp}", 30)
        };

        if (!await limiter.TryAcquireAsync(policy, partition, limit, Window))
        {
            context.Response.StatusCode = StatusCodes.Status429TooManyRequests;
            context.Response.Headers["Retry-After"] = "60";
            return;
        }
        await _next(context);
    }
}
