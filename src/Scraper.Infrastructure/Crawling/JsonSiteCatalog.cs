using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Options;
using Scraper.Application.Sites;
using Scraper.Domain.Crawling;

namespace Scraper.Infrastructure.Crawling;

/// <summary>
/// Loads the sites from a JSON file. Supports <c>${NAME}</c> and <c>${NAME:-default}</c> environment placeholders, so one
/// file works in Docker (hosts are container names) and on a developer machine (localhost).
/// </summary>
public sealed partial class JsonSiteCatalog : ISiteCatalog
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };

    private readonly Dictionary<string, SiteDefinition> _sites;

    public JsonSiteCatalog(IOptions<SitesOptions> options)
    {
        var sites = new List<SiteDefinition>(Load(options.Value.ConfigPath, required: true));
        if (!string.IsNullOrWhiteSpace(options.Value.ExtraConfigPath))
        {
            sites.AddRange(Load(options.Value.ExtraConfigPath, required: true));
        }

        if (sites.GroupBy(s => s.Key, StringComparer.OrdinalIgnoreCase).Any(g => g.Count() > 1))
        {
            throw new InvalidOperationException("Invalid sites configuration: site keys must be unique");
        }

        All = sites;
        _sites = All.ToDictionary(s => s.Key, StringComparer.OrdinalIgnoreCase);
    }

    private static IReadOnlyList<SiteDefinition> Load(string configPath, bool required)
    {
        var path = Path.IsPathRooted(configPath) ? configPath : Path.Combine(AppContext.BaseDirectory, configPath);
        if (!File.Exists(path))
        {
            return required
                ? throw new FileNotFoundException($"Sites configuration not found at '{path}'. Set Sites__ConfigPath / Sites__ExtraConfigPath.", path)
                : [];
        }

        return Parse(File.ReadAllText(path));
    }

    public IReadOnlyList<SiteDefinition> All { get; }

    public SiteDefinition? Find(string key) => _sites.GetValueOrDefault(key);

    public static IReadOnlyList<SiteDefinition> Parse(string json)
    {
        var expanded = Placeholder().Replace(json, m =>
            Environment.GetEnvironmentVariable(m.Groups["name"].Value) is { Length: > 0 } value
                ? value
                : m.Groups["default"].Success ? m.Groups["default"].Value : m.Value);

        var file = JsonSerializer.Deserialize<SitesFile>(expanded, Json)
                   ?? throw new InvalidOperationException("The sites file is empty.");

        var errors = new List<string>();
        foreach (var site in file.Sites)
        {
            if (string.IsNullOrWhiteSpace(site.Key))
            {
                errors.Add("a site has no key");
            }

            if (!UrlNormalizer.TryNormalize(site.BaseUrl, null, out _))
            {
                errors.Add($"site '{site.Key}': baseUrl '{site.BaseUrl}' is not a valid http(s) URL");
            }

            if (site.StartUrls.Count == 0)
            {
                site.StartUrls.Add(site.BaseUrl);
            }

            if (site.RequestsPerSecond <= 0)
            {
                errors.Add($"site '{site.Key}': requestsPerSecond must be positive");
            }
        }

        if (file.Sites.GroupBy(s => s.Key, StringComparer.OrdinalIgnoreCase).Any(g => g.Count() > 1))
        {
            errors.Add("site keys must be unique");
        }

        return errors.Count > 0
            ? throw new InvalidOperationException("Invalid sites configuration: " + string.Join("; ", errors))
            : file.Sites;
    }

    [GeneratedRegex(@"\$\{(?<name>[A-Za-z_][A-Za-z0-9_]*)(?::-(?<default>[^}]*))?\}")]
    private static partial Regex Placeholder();

    private sealed class SitesFile
    {
        public List<SiteDefinition> Sites { get; set; } = [];
    }
}
