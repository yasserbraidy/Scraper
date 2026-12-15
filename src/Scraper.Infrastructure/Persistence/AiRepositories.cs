using Microsoft.EntityFrameworkCore;
using Scraper.Application.Abstractions;
using Scraper.Domain.Entities;
using Scraper.Domain.Enums;

namespace Scraper.Infrastructure.Persistence;

public sealed class AiCacheStore(AppDbContext db) : IAiCache
{
    public Task<AiCacheEntry?> GetAsync(string key, CancellationToken ct) =>
        db.AiCache.AsNoTracking().FirstOrDefaultAsync(c => c.Key == key, ct);

    public async Task<IReadOnlyDictionary<string, AiCacheEntry>> GetManyAsync(IReadOnlyCollection<string> keys, CancellationToken ct) =>
        keys.Count == 0
            ? new Dictionary<string, AiCacheEntry>()
            : await db.AiCache.AsNoTracking().Where(c => keys.Contains(c.Key)).ToDictionaryAsync(c => c.Key, ct);

    /// <summary>INSERT ... ON CONFLICT DO NOTHING, immediate and atomic: two workers caching the same content cannot collide.</summary>
    public async Task AddIfAbsentAsync(AiCacheEntry e, CancellationToken ct) =>
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"""
             INSERT INTO ai_cache (key, operation, model, payload, input_tokens, output_tokens, created_at)
             VALUES ({e.Key}, {e.Operation.ToString()}, {e.Model}, {e.Payload}::jsonb, {e.InputTokens}, {e.OutputTokens}, {e.CreatedAt})
             ON CONFLICT (key) DO NOTHING
             """, ct);
}

public sealed class AiUsageRecorder(AppDbContext db) : IAiUsageRecorder
{
    /// <summary>
    /// Written immediately with its own statement, not through the unit of work: a call that happened is recorded even if the
    /// job later fails, and recording never commits unrelated pending changes of the scoped context.
    /// </summary>
    public async Task RecordAsync(AiUsage u, CancellationToken ct) =>
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"""
             INSERT INTO ai_usage (id, at, operation, purpose, model, input_tokens, output_tokens, cost_usd, cache_hit, content_hash, job_id, latency_ms, error)
             VALUES ({u.Id}, {u.At}, {u.Operation.ToString()}, {u.Purpose.ToString()}, {u.Model}, {u.InputTokens}, {u.OutputTokens}, {u.CostUsd}, {u.CacheHit}, {u.ContentHash}, {u.JobId}, {u.LatencyMs}, {u.Error})
             """, ct);

    public async Task<decimal> GetSpendSinceAsync(DateTimeOffset since, CancellationToken ct) =>
        await db.AiUsages.Where(u => u.At >= since).SumAsync(u => (decimal?)u.CostUsd, ct) ?? 0m;
}

public sealed class AiDeadLetterRepository(AppDbContext db) : IAiDeadLetterRepository
{
    public Task<AiDeadLetter?> GetByKeyAsync(string jobKey, CancellationToken ct) =>
        db.AiDeadLetters.FirstOrDefaultAsync(d => d.JobKey == jobKey, ct);

    public async Task<IReadOnlySet<string>> GetDeadKeysAsync(IReadOnlyCollection<string> jobKeys, CancellationToken ct) =>
        jobKeys.Count == 0
            ? new HashSet<string>()
            : (await db.AiDeadLetters.AsNoTracking().Where(d => d.Status == AiDeadLetterStatus.Dead && jobKeys.Contains(d.JobKey)).Select(d => d.JobKey).ToListAsync(ct)).ToHashSet();

    public async Task AddAsync(AiDeadLetter job, CancellationToken ct) => await db.AiDeadLetters.AddAsync(job, ct);
}
