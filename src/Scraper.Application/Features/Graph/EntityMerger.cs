using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Scraper.Application.Abstractions;
using Scraper.Application.Common;
using Scraper.Application.Features.Ask;
using Scraper.Domain.Enums;
using Scraper.Domain.Graph;

namespace Scraper.Application.Features.Graph;

/// <summary>
/// Last-resort, conservative entity resolution. Only a name that no rule merged, and that has similar-looking existing nodes of
/// the same type, is shown to a model; it is merged only on a confident "same" naming one candidate. Any doubt, any invalid
/// reply and any model failure keep the entities apart. The merge is recorded in kg_merge_log with rule "llm".
/// </summary>
public sealed class EntityMerger(IGraphRepository graph, AiGateway gateway, IOptions<AiOptions> options, ILogger<EntityMerger> logger)
{
    private const int MaxCandidates = 3;

    public async Task<ResolvedEntity> ResolveAsync(ResolvedEntity entity, Guid? jobId, CancellationToken ct)
    {
        if (!options.Value.EntityMergeLlm || entity.Type == NodeTypes.Job || entity.Rule is not (EntityResolver.RuleExact or EntityResolver.RuleAccent) || entity.Key.Length < 3)
        {
            return entity;
        }

        var nodes = await graph.FindMergeCandidatesAsync(entity.Type, entity.Key, 10, ct);
        if (nodes.Any(n => n.Key == entity.Key))
        {
            return entity; // already a node: nothing to decide
        }

        var candidates = nodes.Where(n => EntityResolver.IsMergeCandidate(entity.Key, n.Key)).Take(MaxCandidates).ToList();
        if (candidates.Count == 0)
        {
            return entity;
        }

        var user = $"Entity type: {entity.Type}\nNew name: {entity.Display}\nCandidates:\n" + string.Join('\n', candidates.Select((c, i) => $"{i + 1}. {c.Name}"));
        try
        {
            var reply = await gateway.CompleteAsync(
                new LlmRequest(PromptTemplates.Load(PromptTemplates.MergeVersion), user, JsonOutput: true, 120, PromptTemplates.MergeVersion),
                LlmRole.Judge, AiPurpose.Judge, jobId, ct);
            var chosen = Parse(reply.Text, candidates.Count);
            if (chosen is null)
            {
                return entity;
            }

            var target = candidates[chosen.Value];
            logger.LogInformation("Merged {Type} '{Name}' into '{Node}' (model decision)", entity.Type, entity.Display, target.Name);
            return new ResolvedEntity(entity.Type, target.Key, entity.Display, EntityResolver.RuleLlm);
        }
        catch (Exception ex) when (ex is AiProviderException or JsonException)
        {
            logger.LogWarning("Entity merge check failed, keeping '{Name}' separate: {Message}", entity.Display, ex.Message);
            return entity;
        }
    }

    /// <summary>Zero-based candidate index when the reply says "same": true with a valid candidate number; null for anything else.</summary>
    public static int? Parse(string json, int candidateCount)
    {
        using var doc = JsonDocument.Parse(json.Trim());
        var root = doc.RootElement;
        if (root.ValueKind != JsonValueKind.Object
            || !root.TryGetProperty("same", out var same) || same.ValueKind != JsonValueKind.True
            || !root.TryGetProperty("candidate", out var c) || c.ValueKind != JsonValueKind.Number || !c.TryGetInt32(out var n)
            || n < 1 || n > candidateCount)
        {
            return null;
        }

        return n - 1;
    }
}
