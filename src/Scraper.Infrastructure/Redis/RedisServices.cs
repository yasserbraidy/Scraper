using System.Text.Json;
using Scraper.Application.Abstractions;
using StackExchange.Redis;

namespace Scraper.Infrastructure.Redis;

/// <summary>The crawl's "seen" set and page budget, shared by all workers and updated atomically in one Lua call.</summary>
public sealed class RedisSeenUrlStore(IConnectionMultiplexer redis) : ISeenUrlStore
{
    private const string Script = """
        if redis.call('SISMEMBER', KEYS[1], ARGV[1]) == 1 then return 0 end
        local n = tonumber(redis.call('GET', KEYS[2]) or '0')
        if n >= tonumber(ARGV[2]) then return -1 end
        redis.call('SADD', KEYS[1], ARGV[1])
        redis.call('INCR', KEYS[2])
        redis.call('EXPIRE', KEYS[1], ARGV[3])
        redis.call('EXPIRE', KEYS[2], ARGV[3])
        return 1
        """;

    private static readonly int TtlSeconds = (int)TimeSpan.FromDays(7).TotalSeconds;

    public async Task<AdmitResult> TryAdmitAsync(Guid crawlId, string urlHash, int maxPages, CancellationToken ct)
    {
        var result = (long)await redis.GetDatabase().ScriptEvaluateAsync(
            Script,
            [$"seen:{crawlId:N}", $"seen:{crawlId:N}:count"],
            [urlHash, maxPages, TtlSeconds]);

        return result switch
        {
            1 => AdmitResult.Admitted,
            -1 => AdmitResult.LimitReached,
            _ => AdmitResult.AlreadySeen
        };
    }
}

/// <summary>
/// Token bucket per host in Redis. Because the bucket lives in Redis and is updated by one atomic script, N workers share
/// one budget: with a limit of 1 request/second the site sees 1 request/second in total, not N. Capacity is one token, so
/// requests are evenly spaced rather than bursty. A penalty key (set after 429/503) blocks all workers until it expires.
/// </summary>
public sealed class RedisDomainRateLimiter(IConnectionMultiplexer redis) : IDomainRateLimiter
{
    private const string Script = """
        local t = redis.call('TIME')
        local now = tonumber(t[1]) * 1000 + math.floor(tonumber(t[2]) / 1000)
        local blocked = tonumber(redis.call('GET', KEYS[2]) or '0')
        if blocked > now then return blocked - now end
        local rate = tonumber(ARGV[1])
        local data = redis.call('HMGET', KEYS[1], 'tokens', 'ts')
        local tokens = tonumber(data[1])
        local ts = tonumber(data[2])
        if tokens == nil then tokens = 1; ts = now end
        tokens = math.min(1, tokens + (now - ts) * rate / 1000)
        if tokens >= 1 then
            redis.call('HSET', KEYS[1], 'tokens', tokens - 1, 'ts', now)
            redis.call('PEXPIRE', KEYS[1], 60000)
            return 0
        end
        redis.call('HSET', KEYS[1], 'tokens', tokens, 'ts', now)
        redis.call('PEXPIRE', KEYS[1], 60000)
        return math.ceil((1 - tokens) * 1000 / rate)
        """;

    public async Task<TimeSpan> TryAcquireAsync(string host, double requestsPerSecond, CancellationToken ct)
    {
        var rate = Math.Max(0.01, requestsPerSecond);
        var waitMs = (long)await redis.GetDatabase().ScriptEvaluateAsync(
            Script,
            [$"rl:{host}", $"rl:{host}:blocked"],
            [rate.ToString(System.Globalization.CultureInfo.InvariantCulture)]);
        return TimeSpan.FromMilliseconds(waitMs);
    }

    private const string PenalizeScript = """
        local t = redis.call('TIME')
        local now = tonumber(t[1]) * 1000 + math.floor(tonumber(t[2]) / 1000)
        local blockedUntil = now + tonumber(ARGV[1])
        local current = tonumber(redis.call('GET', KEYS[1]) or '0')
        if blockedUntil > current then
            redis.call('SET', KEYS[1], blockedUntil, 'PX', tonumber(ARGV[1]) + 5000)
        end
        return 1
        """;

    public async Task PenalizeAsync(string host, TimeSpan duration, CancellationToken ct) =>
        await redis.GetDatabase().ScriptEvaluateAsync(
            PenalizeScript, [$"rl:{host}:blocked"], [(long)duration.TotalMilliseconds]);
}

public sealed class RedisWorkerRegistry(IConnectionMultiplexer redis, TimeProvider clock) : IWorkerRegistry
{
    private const string Index = "workers";
    private static readonly TimeSpan Alive = TimeSpan.FromSeconds(15);
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task HeartbeatAsync(WorkerInfo info, CancellationToken ct)
    {
        var db = redis.GetDatabase();
        var now = clock.GetUtcNow();
        await db.SortedSetAddAsync(Index, info.WorkerId, now.ToUnixTimeSeconds());
        await db.StringSetAsync($"worker:{info.WorkerId}", JsonSerializer.Serialize(info, Json), TimeSpan.FromMinutes(2));
        await db.SortedSetRemoveRangeByScoreAsync(Index, double.NegativeInfinity, now.AddMinutes(-2).ToUnixTimeSeconds());
    }

    public async Task<IReadOnlyList<ActiveWorker>> GetActiveAsync(CancellationToken ct)
    {
        var db = redis.GetDatabase();
        var threshold = clock.GetUtcNow() - Alive;
        var entries = await db.SortedSetRangeByScoreWithScoresAsync(Index, threshold.ToUnixTimeSeconds(), double.PositiveInfinity);

        var workers = new List<ActiveWorker>(entries.Length);
        foreach (var entry in entries)
        {
            var json = await db.StringGetAsync($"worker:{entry.Element}");
            if (json.IsNullOrEmpty)
            {
                continue;
            }

            var info = JsonSerializer.Deserialize<WorkerInfo>(json.ToString(), Json);
            if (info is not null)
            {
                workers.Add(new ActiveWorker(
                    info.WorkerId, info.Host, info.Concurrency, info.JobsProcessed, info.StartedAt,
                    DateTimeOffset.FromUnixTimeSeconds((long)entry.Score)));
            }
        }

        return workers.OrderBy(w => w.StartedAt).ToList();
    }
}

public sealed class RedisDistributedLock(IConnectionMultiplexer redis) : IDistributedLock
{
    private const string ReleaseScript = "if redis.call('GET', KEYS[1]) == ARGV[1] then return redis.call('DEL', KEYS[1]) else return 0 end";

    public async Task<IAsyncDisposable?> TryAcquireAsync(string key, TimeSpan ttl, CancellationToken ct)
    {
        var db = redis.GetDatabase();
        var token = Guid.NewGuid().ToString("N");
        var acquired = await db.StringSetAsync($"lock:{key}", token, ttl, When.NotExists);
        return acquired ? new Handle(db, $"lock:{key}", token) : null;
    }

    private sealed class Handle(IDatabase db, string key, string token) : IAsyncDisposable
    {
        public async ValueTask DisposeAsync() =>
            await db.ScriptEvaluateAsync(ReleaseScript, [key], [token]);
    }
}
