using System.Diagnostics;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.Playwright;
using Scraper.Application.Abstractions;
using Scraper.Application.Common;
using Scraper.Domain.Enums;

namespace Scraper.Infrastructure.Crawling;

/// <summary>Owns one headless Chromium per process, started on first use (static sites never pay for it).</summary>
public sealed class PlaywrightHost(IOptions<CrawlerOptions> options, ILogger<PlaywrightHost> logger) : IAsyncDisposable
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private IPlaywright? _playwright;
    private IBrowser? _browser;

    public async Task<IBrowserContext> NewContextAsync(CancellationToken ct)
    {
        var browser = await GetBrowserAsync(ct);
        return await browser.NewContextAsync(new BrowserNewContextOptions { UserAgent = options.Value.UserAgent });
    }

    private async Task<IBrowser> GetBrowserAsync(CancellationToken ct)
    {
        if (_browser is { IsConnected: true } ready)
        {
            return ready;
        }

        await _gate.WaitAsync(ct);
        try
        {
            if (_browser is { IsConnected: true } current)
            {
                return current;
            }

            logger.LogInformation("Starting headless Chromium");
            _playwright ??= await Playwright.CreateAsync();
            _browser = await _playwright.Chromium.LaunchAsync(new BrowserTypeLaunchOptions
            {
                Headless = true,
                Args = LaunchArgs()
            });
            return _browser;
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>
    /// Chromium ignores SSL_CERT_FILE. Behind a TLS-inspecting proxy, CHROMIUM_TRUSTED_SPKI (base64 SHA-256 of the proxy
    /// root's public key) trusts only certificates chained to that key; every other certificate is still verified.
    /// </summary>
    private static string[] LaunchArgs()
    {
        var args = new List<string> { "--disable-dev-shm-usage", "--disable-gpu" };
        if (Environment.GetEnvironmentVariable("PLAYWRIGHT_NO_SANDBOX") == "1")
        {
            args.Add("--no-sandbox");
        }

        if (Environment.GetEnvironmentVariable("CHROMIUM_TRUSTED_SPKI") is { Length: > 0 } spki)
        {
            args.Add($"--ignore-certificate-errors-spki-list={spki}");
        }

        return [.. args];
    }

    public async ValueTask DisposeAsync()
    {
        if (_browser is not null)
        {
            await _browser.DisposeAsync();
        }

        _playwright?.Dispose();
        _gate.Dispose();
    }
}

/// <summary>Renders a page in headless Chromium so JavaScript-built content is present in the DOM we parse.</summary>
public sealed class BrowserPageFetcher(PlaywrightHost host, ILogger<BrowserPageFetcher> logger) : IPageFetcher
{
    public FetchMode Mode => FetchMode.Browser;

    public async Task<FetchResult> FetchAsync(FetchRequest request, CancellationToken ct)
    {
        var started = Stopwatch.GetTimestamp();
        var timeout = request.Site.RenderTimeoutMs;
        IBrowserContext? context = null;
        try
        {
            context = await host.NewContextAsync(ct);
            var page = await context.NewPageAsync();

            var response = await page.GotoAsync(
                request.Url.ToString(),
                new PageGotoOptions { WaitUntil = WaitUntilState.DOMContentLoaded, Timeout = timeout });
            if (response is null)
            {
                return Failure(FetchFailure.Network, "navigation produced no response", started);
            }

            var status = response.Status;
            if (status is >= 200 and < 300)
            {
                if (!string.IsNullOrWhiteSpace(request.Site.WaitForSelector))
                {
                    await page.WaitForSelectorAsync(
                        request.Site.WaitForSelector,
                        new PageWaitForSelectorOptions { State = WaitForSelectorState.Attached, Timeout = timeout });
                }
                else
                {
                    await page.WaitForLoadStateAsync(LoadState.NetworkIdle, new PageWaitForLoadStateOptions { Timeout = timeout });
                }
            }

            var html = status is >= 200 and < 300 ? await page.ContentAsync() : null;
            var headers = response.Headers;
            headers.TryGetValue("retry-after", out var retryAfter);

            return new FetchResult(
                status,
                FetchFailure.None,
                html,
                headers.TryGetValue("content-type", out var type) ? type.Split(';')[0].Trim() : "text/html",
                headers.GetValueOrDefault("etag"),
                headers.GetValueOrDefault("last-modified"),
                int.TryParse(retryAfter, out var seconds) ? TimeSpan.FromSeconds(seconds) : null,
                ElapsedMs(started),
                page.Url,
                status >= 400 ? $"HTTP {status}" : null);
        }
        catch (TimeoutException ex)
        {
            return Failure(FetchFailure.Timeout, $"render timed out: {ex.Message}", started);
        }
        catch (PlaywrightException ex)
        {
            logger.LogWarning("Browser fetch of {Url} failed: {Message}", request.Url, ex.Message);
            return Failure(FetchFailure.Network, $"browser error: {ex.Message}", started);
        }
        finally
        {
            if (context is not null)
            {
                await context.CloseAsync();
            }
        }
    }

    private static int ElapsedMs(long started) => (int)Stopwatch.GetElapsedTime(started).TotalMilliseconds;

    private static FetchResult Failure(FetchFailure kind, string message, long started) =>
        new(0, kind, null, null, null, null, null, ElapsedMs(started), null, message);
}

public sealed class PageFetcherResolver(IEnumerable<IPageFetcher> fetchers) : IPageFetcherResolver
{
    private readonly Dictionary<FetchMode, IPageFetcher> _byMode = fetchers.ToDictionary(f => f.Mode);

    public IPageFetcher For(FetchMode mode) =>
        _byMode.TryGetValue(mode, out var fetcher)
            ? fetcher
            : throw new InvalidOperationException($"No fetcher is registered for mode {mode}.");
}
