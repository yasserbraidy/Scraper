using Scraper.Application.Abstractions;
using Scraper.Domain.Documents;

namespace Scraper.Application.Common;

/// <summary>Price of one model in US dollars per million tokens.</summary>
public sealed class ModelPrice
{
    public decimal InputPerMillion { get; set; }
    public decimal OutputPerMillion { get; set; }
}

/// <summary>
/// Model work settings, bound from configuration section "Ai". Model names, dimensions and prices are configuration, not
/// code, so the model can be swapped without a rebuild. The API key is never here: it is read from the OPENAI_API_KEY
/// environment variable only.
/// </summary>
/// <summary>One chunking setting as configured: mode (Structure or SentenceWindow) and sizes in estimated tokens.</summary>
public sealed class ChunkingSettingOptions
{
    public ChunkMode Mode { get; set; } = ChunkMode.Structure;
    public int MaxTokens { get; set; } = 350;
    public int OverlapTokens { get; set; }
}

public sealed class AiOptions
{
    public const string SectionName = "Ai";

    public string Provider { get; set; } = string.Empty;
    public string BaseUrl { get; set; } = string.Empty;
    public string EmbeddingModel { get; set; } = string.Empty;

    /// <summary>Vector length stored in PostgreSQL and requested from the model. Changing it needs a migration.</summary>
    public int EmbeddingDimensions { get; set; }

    public string ChatModel { get; set; } = string.Empty;
    public string ExtractionModel { get; set; } = string.Empty;
    public string JudgeModel { get; set; } = string.Empty;

    /// <summary>Price per model name.</summary>
    public Dictionary<string, ModelPrice> Prices { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Total attempts (first try included) before an AI job is dead-lettered.</summary>
    public int MaxAttempts { get; set; } = 3;

    public double BackoffBaseSeconds { get; set; } = 4;
    public double BackoffMaxSeconds { get; set; } = 300;

    /// <summary>Jobs a worker holds at once.</summary>
    public ushort Prefetch { get; set; } = 4;

    /// <summary>Provider request budget shared by all workers (Redis token bucket). 0 disables the limit.</summary>
    public double RequestsPerMinute { get; set; }

    public int RequestTimeoutSeconds { get; set; } = 120;

    /// <summary>Calls that would push this month's spend past the budget are refused. 0 disables the guard.</summary>
    public decimal MonthlyBudgetUsd { get; set; }

    /// <summary>Sites whose content is never sent to a model (for example a site that reserves AI use).</summary>
    public List<string> ExcludedSites { get; set; } = [];

    public int EmbeddingBatchSize { get; set; } = 64;

    /// <summary>
    /// RAG answers are refused (no model call) when the closest chunk is farther than this cosine distance (0 = identical, 2 = opposite)
    /// from the question. 0 disables the check. A starting point to tune with the evaluation, not a measured value.
    /// </summary>
    public double AskMaxDistance { get; set; }

    /// <summary>Upper bound on the length of one answer (JSON with the citation snippets). A listing question needs more room than a single fact; an answer cut off at this limit is reported, not cached.</summary>
    public int AskMaxOutputTokens { get; set; } = 1500;

    /// <summary>Retrieved chunks the answer model sees are first re-ordered by a model (bonus). The number of top candidates to re-rank; 0 disables it.</summary>
    public int RerankTop { get; set; }

    /// <summary>Last-resort entity resolution: when no rule merged a new name but an existing node of the same type has a similar name, a model is asked whether they are the same entity. It merges only on a confident "same". Off = rules only.</summary>
    public bool EntityMergeLlm { get; set; } = true;

    /// <summary>Build LINKS_TO edges from the crawler's link table (bonus). Turn off and re-index to compare retrieval without them.</summary>
    public bool GraphLinkEdges { get; set; } = true;

    /// <summary>When no node name occurs in a graph question, nodes whose embedding is within this cosine distance are used. 0 disables.</summary>
    public double GraphLinkMaxDistance { get; set; }

    /// <summary>Hops walked from the entities a question mentions in graph mode (at least 2 for multi-hop questions).</summary>
    public int GraphMaxDepth { get; set; } = 2;

    /// <summary>Most facts (edges) given to the model in graph mode.</summary>
    public int GraphMaxFacts { get; set; } = 30;

    /// <summary>Name of the chunking setting used for indexing (a key of <see cref="ChunkingSettings"/>).</summary>
    public string ChunkSetting { get; set; } = "structure";

    /// <summary>All known chunking settings, so the evaluation can compare them.</summary>
    public Dictionary<string, ChunkingSettingOptions> ChunkingSettings { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Resolves the active setting; a misconfigured name is an error, not a silent default.</summary>
    public Scraper.Domain.Documents.ChunkingSettings ActiveChunking()
    {
        if (!ChunkingSettings.TryGetValue(ChunkSetting, out var c))
        {
            throw new InvalidOperationException($"Ai:ChunkSetting '{ChunkSetting}' is not defined in Ai:ChunkingSettings.");
        }

        return new Scraper.Domain.Documents.ChunkingSettings(ChunkSetting, c.Mode, c.MaxTokens, c.OverlapTokens);
    }

    public string ModelFor(LlmRole role) => role switch
    {
        LlmRole.Extraction => ExtractionModel,
        LlmRole.Judge => JudgeModel,
        _ => ChatModel
    };

    public bool IsExcluded(string siteKey) => ExcludedSites.Contains(siteKey, StringComparer.OrdinalIgnoreCase);
}
