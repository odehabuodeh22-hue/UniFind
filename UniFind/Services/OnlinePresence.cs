using System.Collections.Concurrent;
using StackExchange.Redis;

namespace UniFind.Services;

public interface IOnlinePresence
{
    Task ConnectedAsync(int userId, string connectionId);
    Task DisconnectedAsync(int userId, string connectionId);
    Task<bool> IsOnlineAsync(int userId);
    Task<bool[]> AreOnlineAsync(IReadOnlyCollection<int> userIds);
}

/// <summary>Redis-backed presence shared by every application replica.</summary>
public sealed class RedisOnlinePresence : IOnlinePresence
{
    private static readonly TimeSpan PresenceTtl = TimeSpan.FromMinutes(2);
    private readonly IDatabase _redis;
    public RedisOnlinePresence(IConnectionMultiplexer connection) => _redis = connection.GetDatabase();

    private static RedisKey Key(int userId) => $"unifind:presence:{userId}";
    private static double NowMs() => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

    private const string ConnectScript = "redis.call('ZADD',KEYS[1],ARGV[1],ARGV[2]); redis.call('PEXPIRE',KEYS[1],ARGV[3]); return 1";
    private const string DisconnectScript = "redis.call('ZREM',KEYS[1],ARGV[1]); if redis.call('ZCARD',KEYS[1])==0 then redis.call('DEL',KEYS[1]); end; return 1";
    private const string IsOnlineScript = "redis.call('ZREMRANGEBYSCORE',KEYS[1],'-inf',ARGV[1]); return redis.call('ZCARD',KEYS[1])";

    public async Task ConnectedAsync(int userId, string connectionId)
    {
        await _redis.ScriptEvaluateAsync(ConnectScript, new[] { Key(userId) },
            new RedisValue[] { NowMs() + PresenceTtl.TotalMilliseconds, connectionId, (long)PresenceTtl.TotalMilliseconds });
    }

    public async Task DisconnectedAsync(int userId, string connectionId)
    {
        await _redis.ScriptEvaluateAsync(DisconnectScript, new[] { Key(userId) }, new RedisValue[] { connectionId });
    }

    public async Task<bool> IsOnlineAsync(int userId)
    {
        var count = (long)await _redis.ScriptEvaluateAsync(IsOnlineScript, new[] { Key(userId) }, new RedisValue[] { NowMs() });
        return count > 0;
    }

    public async Task<bool[]> AreOnlineAsync(IReadOnlyCollection<int> userIds)
    {
        if (userIds.Count == 0) return Array.Empty<bool>();
        var batch = _redis.CreateBatch();
        var pending = userIds.Select(userId => batch.ScriptEvaluateAsync(
            IsOnlineScript, new[] { Key(userId) }, new RedisValue[] { NowMs() })).ToArray();
        batch.Execute();
        var counts = await Task.WhenAll(pending);
        return counts.Select(count => (long)count > 0).ToArray();
    }
}

/// <summary>Development-only fallback. Production startup requires Redis.</summary>
public sealed class LocalOnlinePresence : IOnlinePresence
{
    private readonly ConcurrentDictionary<int, ConcurrentDictionary<string, byte>> _connections = new();
    public Task ConnectedAsync(int userId, string connectionId)
    {
        _connections.GetOrAdd(userId, _ => new()).TryAdd(connectionId, 0);
        return Task.CompletedTask;
    }
    public Task DisconnectedAsync(int userId, string connectionId)
    {
        if (_connections.TryGetValue(userId, out var set))
        {
            set.TryRemove(connectionId, out _);
            if (set.IsEmpty) _connections.TryRemove(userId, out _);
        }
        return Task.CompletedTask;
    }
    public Task<bool> IsOnlineAsync(int userId) => Task.FromResult(_connections.TryGetValue(userId, out var set) && !set.IsEmpty);
    public Task<bool[]> AreOnlineAsync(IReadOnlyCollection<int> userIds) => Task.FromResult(userIds.Select(id => _connections.TryGetValue(id, out var set) && !set.IsEmpty).ToArray());
}

public interface IChatMessageRateLimiter
{
    Task<bool> TryAcquireAsync(int userId);
}

/// <summary>Atomic, cross-replica fixed-window limit implemented by a Redis Lua script.</summary>
public sealed class RedisChatMessageRateLimiter : IChatMessageRateLimiter
{
    private const string Script = "local n=redis.call('INCR',KEYS[1]); if n==1 then redis.call('PEXPIRE',KEYS[1],ARGV[1]); end; return n";
    private readonly IDatabase _redis;
    public RedisChatMessageRateLimiter(IConnectionMultiplexer connection) => _redis = connection.GetDatabase();
    public async Task<bool> TryAcquireAsync(int userId)
    {
        var key = (RedisKey)$"unifind:ratelimit:chat:{userId}:{DateTimeOffset.UtcNow.ToUnixTimeSeconds() / 60}";
        var count = (long)await _redis.ScriptEvaluateAsync(Script, new[] { key }, new RedisValue[] { 65_000 });
        return count <= 20;
    }
}

/// <summary>Development-only fallback.</summary>
public sealed class LocalChatMessageRateLimiter : IChatMessageRateLimiter
{
    private readonly ConcurrentDictionary<int, (long Window, int Count)> _counts = new();
    public Task<bool> TryAcquireAsync(int userId)
    {
        var window = DateTimeOffset.UtcNow.ToUnixTimeSeconds() / 60;
        while (true)
        {
            var current = _counts.GetOrAdd(userId, _ => (window, 0));
            var next = current.Window == window ? (window, current.Count + 1) : (window, 1);
            if (_counts.TryUpdate(userId, next, current)) return Task.FromResult(next.Item2 <= 20);
        }
    }
}
