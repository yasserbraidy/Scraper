namespace Scraper.Domain.Crawling;

/// <summary>
/// Exponential backoff with "equal jitter": the delay is half deterministic, half random, so a burst of
/// failures does not retry in lock-step. A server's Retry-After is a floor, never ignored.
/// </summary>
public sealed record BackoffPolicy(TimeSpan BaseDelay, TimeSpan MaxDelay, TimeSpan MaxRetryAfter)
{
    public static BackoffPolicy Default { get; } = new(TimeSpan.FromSeconds(2), TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(10));

    /// <param name="attempt">Number of the attempt that just failed, starting at 1.</param>
    /// <param name="retryAfter">Server-provided Retry-After, if any.</param>
    /// <param name="nextRandom">Returns a value in [0, 1); injectable so tests are deterministic.</param>
    public TimeSpan Compute(int attempt, TimeSpan? retryAfter, Func<double>? nextRandom = null)
    {
        var random = nextRandom ?? Random.Shared.NextDouble;
        var exponent = Math.Clamp(attempt - 1, 0, 20);
        var exponential = TimeSpan.FromTicks(Math.Min(BaseDelay.Ticks * (1L << exponent), MaxDelay.Ticks));
        var jittered = TimeSpan.FromTicks((long)(exponential.Ticks / 2 + exponential.Ticks / 2 * random()));

        if (retryAfter is { } serverDelay && serverDelay > TimeSpan.Zero)
        {
            var honoured = serverDelay > MaxRetryAfter ? MaxRetryAfter : serverDelay;
            return honoured > jittered ? honoured : jittered;
        }

        return jittered;
    }
}
