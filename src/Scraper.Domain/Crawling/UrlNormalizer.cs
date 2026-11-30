using System.Text;

namespace Scraper.Domain.Crawling;

/// <summary>
/// Canonical form of a URL, so that the same page reached through different spellings is crawled once
/// (the shared "seen" set and the page identity both key on the normalized URL).
/// Rules: http(s) only; lower-case scheme and host; default port dropped; fragment, user-info and tracking
/// parameters removed; dot segments resolved; percent-encoding canonicalised; query parameters sorted.
/// </summary>
public static class UrlNormalizer
{
    private static readonly string[] TrackingPrefixes = ["utm_"];
    private static readonly HashSet<string> TrackingParameters = new(StringComparer.OrdinalIgnoreCase)
    {
        "fbclid", "gclid", "msclkid", "mc_cid", "mc_eid", "ref_src", "_ga", "sessionid", "phpsessid"
    };

    private static readonly (string Encoded, string Decoded)[] PathSafe =
    [
        ("%3A", ":"), ("%40", "@"), ("%2B", "+"), ("%2C", ","), ("%3B", ";"), ("%3D", "="),
        ("%24", "$"), ("%26", "&"), ("%21", "!"), ("%27", "'"), ("%28", "("), ("%29", ")"), ("%2A", "*")
    ];

    public static bool TryNormalize(string? raw, Uri? baseUri, out string normalized)
    {
        normalized = string.Empty;
        if (string.IsNullOrWhiteSpace(raw))
        {
            return false;
        }

        raw = raw.Trim();
        Uri? uri;
        if (baseUri is not null)
        {
            if (!Uri.TryCreate(baseUri, raw, out uri))
            {
                return false;
            }
        }
        else if (!Uri.TryCreate(raw, UriKind.Absolute, out uri))
        {
            return false;
        }

        if (uri.Scheme is not ("http" or "https") || string.IsNullOrEmpty(uri.Host))
        {
            return false;
        }

        var sb = new StringBuilder();
        sb.Append(uri.Scheme).Append("://").Append(uri.IdnHost.ToLowerInvariant());
        if (!uri.IsDefaultPort)
        {
            sb.Append(':').Append(uri.Port);
        }

        sb.Append(NormalizePath(uri.AbsolutePath));
        var query = NormalizeQuery(uri.Query);
        if (query.Length > 0)
        {
            sb.Append('?').Append(query);
        }

        normalized = sb.ToString();
        return true;
    }

    public static string Normalize(string absoluteUrl) =>
        TryNormalize(absoluteUrl, null, out var normalized)
            ? normalized
            : throw new ArgumentException($"Not a valid absolute http(s) URL: '{absoluteUrl}'.", nameof(absoluteUrl));

    private static string NormalizePath(string path)
    {
        if (string.IsNullOrEmpty(path))
        {
            return "/";
        }

        var segments = path.Split('/');
        for (var i = 0; i < segments.Length; i++)
        {
            if (segments[i].Length == 0)
            {
                continue;
            }

            var escaped = Uri.EscapeDataString(Uri.UnescapeDataString(segments[i]));
            foreach (var (encoded, decoded) in PathSafe)
            {
                escaped = escaped.Replace(encoded, decoded, StringComparison.Ordinal);
            }

            segments[i] = escaped;
        }

        return string.Join('/', segments);
    }

    private static string NormalizeQuery(string query)
    {
        if (query.Length <= 1)
        {
            return string.Empty;
        }

        var pairs = new List<(string Key, string Value)>();
        foreach (var part in query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var idx = part.IndexOf('=');
            var key = Decode(idx < 0 ? part : part[..idx]);
            var value = idx < 0 ? string.Empty : Decode(part[(idx + 1)..]);
            if (TrackingParameters.Contains(key) || TrackingPrefixes.Any(p => key.StartsWith(p, StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }

            pairs.Add((key, value));
        }

        return string.Join(
            '&',
            pairs.OrderBy(p => p.Key, StringComparer.Ordinal)
                .ThenBy(p => p.Value, StringComparer.Ordinal)
                .Select(p => $"{Uri.EscapeDataString(p.Key)}={Uri.EscapeDataString(p.Value)}"));
    }

    private static string Decode(string s) => Uri.UnescapeDataString(s.Replace('+', ' '));
}
