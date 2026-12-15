using System.Text.RegularExpressions;
using Scraper.Domain.Enums;

namespace Scraper.Application.Sites;

/// <summary>How to read one value out of a page with a CSS selector (a site-specific field such as salary or company).</summary>
public sealed class FieldRule
{
    public string Selector { get; set; } = string.Empty;

    /// <summary>Read this attribute instead of the element's text (e.g. "content" for a meta tag).</summary>
    public string? Attribute { get; set; }

    public bool Required { get; set; }
}

/// <summary>Everything the crawler needs to know about one site. Loaded from config/sites.json.</summary>
public sealed class SiteDefinition
{
    private Regex[]? _include;
    private Regex[]? _exclude;
    private Regex[]? _aiIndex;

    public string Key { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string BaseUrl { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;

    /// <summary>"Http" for static pages, "Browser" (Playwright) for JavaScript-rendered pages.</summary>
    public FetchMode FetchMode { get; set; } = FetchMode.Http;

    public List<string> StartUrls { get; set; } = [];

    /// <summary>Hosts the crawl may visit. Defaults to the host of <see cref="BaseUrl"/>.</summary>
    public List<string> AllowedHosts { get; set; } = [];

    /// <summary>Shared by all workers: the site gets at most this many requests per second in total.</summary>
    public double RequestsPerSecond { get; set; } = 2;

    public int MaxDepth { get; set; } = 6;
    public int MaxPages { get; set; } = 1000;

    /// <summary>Regexes on the normalized URL. Empty include list means "everything on an allowed host".</summary>
    public List<string> IncludePatterns { get; set; } = [];
    public List<string> ExcludePatterns { get; set; } = [];

    /// <summary>
    /// Regexes on the normalized URL of the pages worth chunking and embedding (detail pages). Listing pages change on every
    /// crawl and only repeat what the detail pages say, so they are left out. Empty means every page is indexed.
    /// </summary>
    public List<string> AiIndexPatterns { get; set; } = [];

    /// <summary>CSS selector of the main content area (falls back to main, article, then body).</summary>
    public string? ContentSelector { get; set; }

    /// <summary>Extra CSS selectors to strip before extracting content (ads, cookie banners, widgets).</summary>
    public List<string> RemoveSelectors { get; set; } = [];

    public Dictionary<string, FieldRule> Fields { get; set; } = [];

    /// <summary>Browser mode only: wait until this selector exists before reading the DOM.</summary>
    public string? WaitForSelector { get; set; }

    public int RenderTimeoutMs { get; set; } = 15000;

    public IReadOnlyCollection<string> EffectiveHosts() =>
        AllowedHosts.Count > 0
            ? AllowedHosts
            : Uri.TryCreate(BaseUrl, UriKind.Absolute, out var u) ? [u.Host] : [];

    /// <summary>True when a normalized URL is within this site's crawl scope.</summary>
    public bool IsUrlAllowed(string normalizedUrl)
    {
        if (!Uri.TryCreate(normalizedUrl, UriKind.Absolute, out var uri))
        {
            return false;
        }

        if (!EffectiveHosts().Contains(uri.Host, StringComparer.OrdinalIgnoreCase))
        {
            return false;
        }

        _exclude ??= IncludeCompile(ExcludePatterns);
        _include ??= IncludeCompile(IncludePatterns);

        if (_exclude.Any(r => r.IsMatch(normalizedUrl)))
        {
            return false;
        }

        return _include.Length == 0 || _include.Any(r => r.IsMatch(normalizedUrl));
    }

    /// <summary>True when the page should be chunked and embedded (see <see cref="AiIndexPatterns"/>).</summary>
    public bool IsIndexedForAi(string normalizedUrl)
    {
        _aiIndex ??= IncludeCompile(AiIndexPatterns);
        return _aiIndex.Length == 0 || _aiIndex.Any(r => r.IsMatch(normalizedUrl));
    }

    private static Regex[] IncludeCompile(IEnumerable<string> patterns) =>
        patterns.Select(p => new Regex(p, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(200))).ToArray();
}

public interface ISiteCatalog
{
    IReadOnlyList<SiteDefinition> All { get; }
    SiteDefinition? Find(string key);
}
