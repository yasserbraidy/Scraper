using System.Diagnostics;
using System.Net;
using Scraper.Application.Abstractions;
using Scraper.Domain.Enums;

namespace Scraper.Infrastructure.Crawling;

/// <summary>Plain HTTP fetching for static pages: conditional GET, bounded body, failures classified for the retry policy.</summary>
public sealed class HttpPageFetcher(IHttpClientFactory httpFactory, TimeProvider clock) : IPageFetcher
{
    public const string HttpClientName = "crawler";
    private const int MaxBodyBytes = 5 * 1024 * 1024;

    public FetchMode Mode => FetchMode.Http;

    public async Task<FetchResult> FetchAsync(FetchRequest request, CancellationToken ct)
    {
        var started = Stopwatch.GetTimestamp();
        using var message = new HttpRequestMessage(HttpMethod.Get, request.Url);
        message.Headers.TryAddWithoutValidation("Accept", "text/html,application/xhtml+xml;q=0.9,*/*;q=0.5");
        if (request.ETag is not null)
        {
            message.Headers.TryAddWithoutValidation("If-None-Match", request.ETag);
        }

        if (request.LastModified is not null)
        {
            message.Headers.TryAddWithoutValidation("If-Modified-Since", request.LastModified);
        }

        try
        {
            using var response = await httpFactory.CreateClient(HttpClientName)
                .SendAsync(message, HttpCompletionOption.ResponseHeadersRead, ct);

            var status = (int)response.StatusCode;
            string? html = null;
            if (status is >= 200 and < 300)
            {
                html = await ReadBodyAsync(response, ct);
            }

            return new FetchResult(
                status,
                FetchFailure.None,
                html,
                response.Content.Headers.ContentType?.MediaType,
                response.Headers.ETag?.ToString(),
                response.Content.Headers.LastModified?.ToString("R"),
                ParseRetryAfter(response),
                ElapsedMs(started),
                response.RequestMessage?.RequestUri?.ToString(),
                status >= 400 ? $"HTTP {status} {response.ReasonPhrase}" : null);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return Failure(FetchFailure.Timeout, "request timed out", started);
        }
        catch (HttpRequestException ex)
        {
            return Failure(FetchFailure.Network, $"network error: {ex.Message}", started);
        }
    }

    private TimeSpan? ParseRetryAfter(HttpResponseMessage response)
    {
        var header = response.Headers.RetryAfter;
        if (header is null)
        {
            return null;
        }

        if (header.Delta is { } delta)
        {
            return delta;
        }

        return header.Date is { } date ? Max(date - clock.GetUtcNow(), TimeSpan.Zero) : null;
    }

    private static TimeSpan Max(TimeSpan a, TimeSpan b) => a > b ? a : b;

    private static async Task<string> ReadBodyAsync(HttpResponseMessage response, CancellationToken ct)
    {
        await using var stream = await response.Content.ReadAsStreamAsync(ct);
        using var buffer = new MemoryStream();
        var chunk = new byte[16 * 1024];
        int read;
        while ((read = await stream.ReadAsync(chunk, ct)) > 0)
        {
            buffer.Write(chunk, 0, read);
            if (buffer.Length > MaxBodyBytes)
            {
                break;
            }
        }

        var encoding = ResolveEncoding(response.Content.Headers.ContentType?.CharSet);
        return encoding.GetString(buffer.GetBuffer(), 0, (int)buffer.Length);
    }

    private static System.Text.Encoding ResolveEncoding(string? charset)
    {
        if (string.IsNullOrWhiteSpace(charset))
        {
            return System.Text.Encoding.UTF8;
        }

        try
        {
            return System.Text.Encoding.GetEncoding(charset.Trim('"'));
        }
        catch (ArgumentException)
        {
            return System.Text.Encoding.UTF8;
        }
    }

    private static int ElapsedMs(long started) => (int)Stopwatch.GetElapsedTime(started).TotalMilliseconds;

    private static FetchResult Failure(FetchFailure kind, string message, long started) =>
        new(0, kind, null, null, null, null, null, ElapsedMs(started), null, message);
}
