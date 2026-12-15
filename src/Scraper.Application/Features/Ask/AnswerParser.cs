using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Scraper.Application.Features.Search;
using Scraper.Domain.Documents;

namespace Scraper.Application.Features.Ask;

/// <summary>A retrieved chunk as the model sees it: a label (S1, S2, ...) and its provenance.</summary>
public sealed record AnswerSource(string Id, Guid ChunkId, string SiteKey, string Url, string HeadingPath, string Text);

public sealed record CitationDto(int Number, string Url, string Site, string Snippet, string HeadingPath, string SourceId);

/// <param name="RemovedCitations">Citations dropped because they named a chunk that was not retrieved, or had no support.</param>
/// <param name="RemovedClaims">Sentences dropped because they carried no valid citation.</param>
public sealed record ParsedAnswer(bool Answered, string Answer, IReadOnlyList<CitationDto> Citations, int RemovedCitations, int RemovedClaims);

/// <summary>
/// Turns the model's JSON into a trustworthy answer. The model is not trusted: every citation must name a chunk that was
/// really retrieved; a sentence without a valid citation is removed; a snippet that is not in the chunk is replaced by the
/// chunk's own text; an answer left with no cited sentence becomes a refusal. Markers are renumbered [1], [2]... in order of first use.
/// </summary>
public static partial class AnswerParser
{
    public const int MaxSnippet = 240;

    [GeneratedRegex(@"\[(S\d+)\]")]
    private static partial Regex Marker();

    /// <exception cref="JsonException">The model did not return the JSON object that was asked for.</exception>
    public static ParsedAnswer Parse(string modelJson, IReadOnlyList<AnswerSource> sources)
    {
        using var doc = JsonDocument.Parse(StripFence(modelJson));
        var root = doc.RootElement;
        var byId = sources.ToDictionary(s => s.Id, StringComparer.OrdinalIgnoreCase);

        var answerable = root.TryGetProperty("answerable", out var a) && a.ValueKind == JsonValueKind.True;
        var answer = root.TryGetProperty("answer", out var t) && t.ValueKind == JsonValueKind.String ? t.GetString() ?? string.Empty : string.Empty;

        var removedCitations = 0;
        var snippets = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (root.TryGetProperty("citations", out var list) && list.ValueKind == JsonValueKind.Array)
        {
            foreach (var c in list.EnumerateArray())
            {
                var id = c.TryGetProperty("id", out var i) && i.ValueKind == JsonValueKind.String ? i.GetString() ?? string.Empty : string.Empty;
                if (!byId.TryGetValue(id, out var source))
                {
                    removedCitations++;
                    continue;
                }

                var quote = c.TryGetProperty("snippet", out var s) && s.ValueKind == JsonValueKind.String ? s.GetString() ?? string.Empty : string.Empty;
                snippets.TryAdd(source.Id, quote);
            }
        }

        if (!answerable || string.IsNullOrWhiteSpace(answer))
        {
            return new ParsedAnswer(false, string.Empty, [], removedCitations, 0);
        }

        // Keep only sentences that carry at least one marker naming a retrieved chunk; strip markers that name anything else.
        var kept = new List<string>();
        var removedClaims = 0;
        var order = new List<string>();
        foreach (var line in answer.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var sentences = Chunker.SplitSentences(line);
            var pieces = new List<string>();
            foreach (var sentence in sentences)
            {
                var valid = Marker().Matches(sentence).Select(m => m.Groups[1].Value).Where(byId.ContainsKey).ToList();
                removedCitations += Marker().Matches(sentence).Count - valid.Count;
                if (valid.Count == 0)
                {
                    removedClaims++;
                    continue;
                }

                foreach (var id in valid.Select(v => byId[v].Id).Where(id => !order.Contains(id, StringComparer.OrdinalIgnoreCase)))
                {
                    order.Add(id);
                }

                pieces.Add(Marker().Replace(sentence, m =>
                    byId.ContainsKey(m.Groups[1].Value) ? $"[{order.FindIndex(o => o.Equals(byId[m.Groups[1].Value].Id, StringComparison.OrdinalIgnoreCase)) + 1}]" : string.Empty).Trim());
            }

            if (pieces.Count > 0)
            {
                kept.Add(string.Join(' ', pieces));
            }
        }

        if (kept.Count == 0)
        {
            return new ParsedAnswer(false, string.Empty, [], removedCitations, removedClaims);
        }

        var citations = order.Select((id, index) =>
        {
            var source = byId[id];
            return new CitationDto(index + 1, source.Url, source.SiteKey, SnippetFor(snippets.GetValueOrDefault(id), source.Text), source.HeadingPath, source.Id);
        }).ToList();

        return new ParsedAnswer(true, string.Join('\n', kept), citations, removedCitations, removedClaims);
    }

    /// <summary>The model's quote when it really occurs in the chunk (ignoring case and spacing); otherwise the chunk's own first text.</summary>
    public static string SnippetFor(string? quote, string chunkText)
    {
        if (!string.IsNullOrWhiteSpace(quote))
        {
            var normalizedChunk = Normalize(chunkText);
            var normalizedQuote = Normalize(quote);
            if (normalizedQuote.Length > 0 && normalizedChunk.Contains(normalizedQuote, StringComparison.Ordinal))
            {
                return Snippet.Make(quote.Trim(), MaxSnippet);
            }
        }

        return Snippet.Make(chunkText, MaxSnippet);
    }

    private static string Normalize(string text)
    {
        var sb = new StringBuilder(text.Length);
        var space = false;
        foreach (var c in text)
        {
            if (char.IsWhiteSpace(c))
            {
                space = sb.Length > 0;
                continue;
            }

            if (space)
            {
                sb.Append(' ');
                space = false;
            }

            sb.Append(char.ToLowerInvariant(c));
        }

        return sb.ToString();
    }

    private static string StripFence(string text)
    {
        var t = text.Trim();
        if (t.StartsWith("```", StringComparison.Ordinal))
        {
            var first = t.IndexOf('\n');
            var last = t.LastIndexOf("```", StringComparison.Ordinal);
            if (first >= 0 && last > first)
            {
                t = t[(first + 1)..last].Trim();
            }
        }

        return t;
    }
}
