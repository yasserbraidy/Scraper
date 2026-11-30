using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Scraper.Application.Abstractions;
using Scraper.Application.Common;
using Scraper.Domain.Common;
using Scraper.Domain.Crawling;
using StackExchange.Redis;

namespace Scraper.Infrastructure.Crawling;

/// <summary>
/// Fetches, caches (in Redis, shared by all workers) and applies robots.txt per RFC 9309: a missing file (4xx) allows
/// everything; an unreachable one (5xx, network) is an error, so the caller retries instead of crawling blind.
/// </summary>
public sealed class RobotsService(
    IHttpClientFactory httpFactory,
    IConnectionMultiplexer redis,
    IOptions<CrawlerOptions> options,
    ILogger<RobotsService> logger) : IRobotsService
{
    public const string HttpClientName = "robots";
    private const string AllowAllMarker = "ALLOW_ALL";
    private static readonly TimeSpan CacheTtl = TimeSpan.FromMinutes(15);
    private const int MaxBytes = 512 * 1024;

    public async Task<Result<RobotsDecision>> CheckAsync(Uri url, CancellationToken ct)
    {
        var robots = await LoadAsync(url, ct);
        if (robots is null)
        {
            return Errors.Robots.Unavailable;
        }

        var token = options.Value.UserAgentToken;
        return new RobotsDecision(robots.IsAllowed(token, url.PathAndQuery), robots.GetCrawlDelaySeconds(token));
    }

    private async Task<RobotsTxt?> LoadAsync(Uri url, CancellationToken ct)
    {
        var origin = $"{url.Scheme}://{url.Authority}";
        var db = redis.GetDatabase();
        var cacheKey = $"robots:{origin}";

        var cached = await db.StringGetAsync(cacheKey);
        if (cached.HasValue)
        {
            return cached == AllowAllMarker ? RobotsTxt.AllowAll : RobotsTxt.Parse(cached.ToString());
        }

        try
        {
            using var response = await httpFactory.CreateClient(HttpClientName).GetAsync($"{origin}/robots.txt", ct);
            var status = (int)response.StatusCode;

            if (status is >= 200 and < 300)
            {
                var text = await ReadCappedAsync(response, ct);
                await db.StringSetAsync(cacheKey, text, CacheTtl);
                return RobotsTxt.Parse(text);
            }

            if (status is >= 400 and < 500)
            {
                await db.StringSetAsync(cacheKey, AllowAllMarker, CacheTtl);
                return RobotsTxt.AllowAll;
            }

            logger.LogWarning("robots.txt of {Origin} answered {Status}; treating the site as unavailable", origin, status);
            return null;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
        {
            logger.LogWarning("robots.txt of {Origin} could not be fetched: {Message}", origin, ex.Message);
            return null;
        }
    }

    private static async Task<string> ReadCappedAsync(HttpResponseMessage response, CancellationToken ct)
    {
        await using var stream = await response.Content.ReadAsStreamAsync(ct);
        var buffer = new byte[MaxBytes];
        var read = 0;
        int n;
        while (read < buffer.Length && (n = await stream.ReadAsync(buffer.AsMemory(read), ct)) > 0)
        {
            read += n;
        }

        return System.Text.Encoding.UTF8.GetString(buffer, 0, read);
    }
}
