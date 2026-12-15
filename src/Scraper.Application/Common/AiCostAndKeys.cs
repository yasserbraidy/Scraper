using System.Security.Cryptography;
using System.Text;

namespace Scraper.Application.Common;

/// <summary>Cache keys: SHA-256 of everything that determines a model's answer, so equal input never costs twice.</summary>
public static class AiCacheKey
{
    public static string ForEmbedding(string model, int? dimensions, string text) =>
        Hash("embed", model, dimensions?.ToString() ?? "-", text);

    public static string ForCompletion(string model, string promptVersion, string system, string user, bool jsonOutput) =>
        Hash("chat", model, promptVersion, jsonOutput ? "json" : "text", system, user);

    /// <summary>SHA-256 hex of the parts, separated so ("ab","c") and ("a","bc") differ.</summary>
    public static string Hash(params string[] parts) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\u001f', parts))));
}

/// <summary>Cost of a call from the configured per-million-token prices.</summary>
public static class AiCost
{
    /// <returns>The cost in US dollars, or null when the model has no configured price (the caller reports it).</returns>
    public static decimal? TryCompute(AiOptions options, string model, int inputTokens, int outputTokens)
    {
        if (!options.Prices.TryGetValue(model, out var price))
        {
            return null;
        }

        return (inputTokens * price.InputPerMillion + outputTokens * price.OutputPerMillion) / 1_000_000m;
    }
}
