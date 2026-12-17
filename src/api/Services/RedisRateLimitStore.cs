using System.Collections.Concurrent;
using StackExchange.Redis;

namespace EnterpriseSaaS.Api.Services;

public sealed class RedisRateLimitStore : IDisposable
{
    private const string IncrementScript = "local value = redis.call('INCR', KEYS[1]); if value == 1 then redis.call('PEXPIRE', KEYS[1], ARGV[1]); end; return value;";
    private readonly ConcurrentDictionary<string, (long Window, long Count)> fallback = new();
    private readonly ConnectionMultiplexer? redis;
    private readonly ILogger<RedisRateLimitStore> logger;

    public RedisRateLimitStore(IConfiguration configuration, ILogger<RedisRateLimitStore> logger)
    {
        this.logger = logger;
        var connectionString = configuration["REDIS_CONNECTION"];
        if (!string.IsNullOrWhiteSpace(connectionString))
        {
            try { redis = ConnectionMultiplexer.Connect(connectionString); }
            catch (Exception exception) { logger.LogWarning(exception, "Redis is unavailable; rate limiting will use the in-process fallback."); }
        }
    }

    public async Task<bool> TryAcquireAsync(string key, int permitLimit, TimeSpan window)
    {
        if (redis is not null && redis.IsConnected)
        {
            try
            {
                var result = await redis.GetDatabase().ScriptEvaluateAsync(
                    IncrementScript,
                    new RedisKey[] { "ratelimit:" + key },
                    new RedisValue[] { (long)window.TotalMilliseconds });
                return (long)result <= permitLimit;
            }
            catch (RedisException exception)
            {
                logger.LogWarning(exception, "Redis rate-limit operation failed; using in-process fallback.");
            }
        }

        var windowMs = Math.Max(1, (long)window.TotalMilliseconds);
        var currentWindow = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() / windowMs;
        var current = fallback.AddOrUpdate(
            key,
            _ => (currentWindow, 1),
            (_, existing) => existing.Window == currentWindow
                ? (existing.Window, existing.Count + 1)
                : (currentWindow, 1));
        return current.Count <= permitLimit;
    }

    public void Dispose() => redis?.Dispose();
}