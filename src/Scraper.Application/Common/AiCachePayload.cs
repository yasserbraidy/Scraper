using System.Text.Json;

namespace Scraper.Application.Common;

/// <summary>
/// The cache column is jsonb, but a model reply is only usually JSON (a reply cut off at the token limit, or plain text, is not).
/// Text that is not valid JSON is stored as {"$raw": "..."} and unwrapped on the way out, so caching can never fail a job.
/// </summary>
public static class AiCachePayload
{
    private const string RawKey = "$raw";

    public static string Wrap(string text)
    {
        try
        {
            using var doc = JsonDocument.Parse(text);
            if (!(doc.RootElement.ValueKind == JsonValueKind.Object && doc.RootElement.TryGetProperty(RawKey, out _)))
            {
                return text;
            }
        }
        catch (JsonException)
        {
        }

        return JsonSerializer.Serialize(new Dictionary<string, string> { [RawKey] = text });
    }

    public static string Unwrap(string payload)
    {
        try
        {
            using var doc = JsonDocument.Parse(payload);
            var root = doc.RootElement;
            if (root.ValueKind == JsonValueKind.Object && root.EnumerateObject().Count() == 1 && root.TryGetProperty(RawKey, out var raw) && raw.ValueKind == JsonValueKind.String)
            {
                return raw.GetString() ?? string.Empty;
            }
        }
        catch (JsonException)
        {
        }

        return payload;
    }
}
