using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Scraper.Application.Abstractions;
using Scraper.Application.Common;
using Scraper.Application.Features.Ask;
using Scraper.Domain.Enums;

namespace Scraper.Application.Features.Search;

/// <summary>
/// Optional second stage: a model re-orders the top retrieved chunks by how well they answer the question, which the
/// fused ranking cannot judge. It only permutes the candidates it was given, so it can never introduce a chunk that was not
/// retrieved; a failed or malformed reply leaves the original order untouched.
/// </summary>
public sealed class Reranker(AiGateway gateway, ILogger<Reranker> logger)
{
    public async Task<IReadOnlyList<HybridHit>> RerankAsync(string question, IReadOnlyList<HybridHit> hits, int top, CancellationToken ct)
    {
        var n = Math.Min(top, hits.Count);
        if (n < 2)
        {
            return hits;
        }

        var sb = new StringBuilder().Append("Question: ").AppendLine(question).AppendLine();
        for (var i = 0; i < n; i++)
        {
            sb.Append('[').Append(i + 1).Append("] ").Append(hits[i].Chunk.HeadingPath).Append(" | ").AppendLine(Snippet.Make(hits[i].Chunk.Text, 400));
        }

        try
        {
            var reply = await gateway.CompleteAsync(
                new LlmRequest(PromptTemplates.Load(PromptTemplates.RerankVersion), sb.ToString(), JsonOutput: true, 150, PromptTemplates.RerankVersion),
                LlmRole.Chat, AiPurpose.Ask, null, ct);
            var order = ParseOrder(reply.Text, n);
            if (order is null)
            {
                return hits;
            }

            return [.. order.Select(i => hits[i]), .. hits.Skip(n)];
        }
        catch (Exception ex) when (ex is AiProviderException or JsonException)
        {
            logger.LogWarning("Re-ranking failed, keeping the fused order: {Message}", ex.Message);
            return hits;
        }
    }

    /// <summary>Zero-based indexes in the model's order. Unknown or repeated numbers are ignored and missing ones are appended in their old order; null when the reply has no usable order.</summary>
    public static List<int>? ParseOrder(string json, int n)
    {
        using var doc = JsonDocument.Parse(json.Trim());
        if (!doc.RootElement.TryGetProperty("order", out var list) || list.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        var order = new List<int>();
        foreach (var item in list.EnumerateArray())
        {
            if (item.ValueKind == JsonValueKind.Number && item.TryGetInt32(out var v) && v >= 1 && v <= n && !order.Contains(v - 1))
            {
                order.Add(v - 1);
            }
        }

        if (order.Count == 0)
        {
            return null;
        }

        order.AddRange(Enumerable.Range(0, n).Where(i => !order.Contains(i)));
        return order;
    }
}
