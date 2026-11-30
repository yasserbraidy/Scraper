using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Scraper.Domain.Documents;

/// <summary>
/// Change detection fingerprint. Hashes the cleaned content (title, blocks, extracted fields), not the raw
/// HTML, so rotating nonces, timestamps or ads in the markup never create a false new version.
/// </summary>
public static class ContentHasher
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter() }
    };

    public static string Compute(string title, IReadOnlyList<ContentBlock> blocks, IReadOnlyDictionary<string, string> fields)
    {
        var canonical = JsonSerializer.Serialize(
            new { title, blocks, fields = fields.OrderBy(f => f.Key, StringComparer.Ordinal).Select(f => new[] { f.Key, f.Value }).ToArray() },
            Options);
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(canonical)));
    }

    public static string HashUrl(string normalizedUrl) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(normalizedUrl)));
}
