using System.Text;
using Scraper.Domain.Enums;

namespace Scraper.Domain.Documents;

public enum ChunkMode
{
    /// <summary>A new chunk starts at every heading; blocks are packed up to the size limit, never across a heading.</summary>
    Structure,

    /// <summary>Sentence-aware windows of a target size that overlap their neighbour, ignoring heading boundaries.</summary>
    SentenceWindow
}

/// <summary>One named chunking setting. Two of them are compared on the evaluation questions.</summary>
public sealed record ChunkingSettings(string Name, ChunkMode Mode, int MaxTokens, int OverlapTokens);

/// <param name="HeadingPath">Page title and the headings above the chunk, joined with " &gt; ".</param>
public sealed record ChunkDraft(int Index, string HeadingPath, string Text, int TokenCount)
{
    /// <summary>The text that is embedded and searched: the heading path gives the chunk its context.</summary>
    public string ForEmbedding => $"{HeadingPath}\n{Text}";
}

/// <summary>
/// Structure-aware chunking of a cleaned page. Works on the Phase 1 content blocks, so it never cuts a table row, a list
/// item, a code block or (when it can be avoided) a sentence in half. Pure and deterministic: the same page and setting
/// always give the same chunks, which is what makes re-indexing and the content-hash cache work.
/// Tokens are estimated as characters / 4, the usual rule of thumb for English; only relative sizes matter here.
/// </summary>
public static class Chunker
{
    private const string PathSeparator = " > ";

    /// <summary>Rough token count (characters / 4, rounded up).</summary>
    public static int EstimateTokens(string text) => (text.Length + 3) / 4;

    private sealed record Unit(int Section, string Path, string Text, int Tokens);

    public static IReadOnlyList<ChunkDraft> Chunk(
        string title,
        IReadOnlyList<ContentBlock> blocks,
        IReadOnlyDictionary<string, string> fields,
        ChunkingSettings settings)
    {
        var units = BuildUnits(title.Trim(), blocks, fields);
        return settings.Mode == ChunkMode.Structure ? PackStructure(units, settings) : PackWindows(units, settings);
    }

    private static List<Unit> BuildUnits(string title, IReadOnlyList<ContentBlock> blocks, IReadOnlyDictionary<string, string> fields)
    {
        var units = new List<Unit>();
        var headings = new List<(int Level, string Text)>();
        var section = 0;

        string Path() => string.Join(PathSeparator, new[] { title }.Concat(headings.Select(h => h.Text)).Where(s => s.Length > 0));

        void Add(string text)
        {
            text = text.Trim();
            if (text.Length > 0)
            {
                units.Add(new Unit(section, Path(), text, EstimateTokens(text)));
            }
        }

        // The selector-extracted fields (company, category, region...) are a chunk of their own: they answer "who posts X?"
        // and "where is Y?" questions that the prose may not repeat.
        if (fields.Count > 0)
        {
            headings.Add((1, "Details"));
            Add(string.Join("\n", fields.OrderBy(f => f.Key, StringComparer.Ordinal).Where(f => f.Value.Length > 0).Select(f => $"{f.Key}: {f.Value}")));
            headings.Clear();
            section++;
        }

        foreach (var block in blocks)
        {
            switch (block.Type)
            {
                case ContentBlockType.Heading:
                    var level = block.Level ?? 1;
                    headings.RemoveAll(h => h.Level >= level);
                    headings.Add((level, (block.Text ?? string.Empty).Trim()));
                    section++;
                    break;
                case ContentBlockType.Paragraph or ContentBlockType.Quote:
                    foreach (var sentence in SplitSentences(block.Text ?? string.Empty))
                    {
                        Add(sentence);
                    }

                    break;
                case ContentBlockType.Code:
                    Add(block.Text ?? string.Empty);
                    break;
                case ContentBlockType.List:
                    var n = 0;
                    foreach (var item in block.Items ?? [])
                    {
                        n++;
                        Add(block.Ordered == true ? $"{n}. {item}" : $"- {item}");
                    }

                    break;
                case ContentBlockType.Table:
                    foreach (var row in block.Rows ?? [])
                    {
                        Add(RenderRow(block.Headers ?? [], row));
                    }

                    break;
            }
        }

        return units;
    }

    /// <summary>A table row is always one unit, written with its column names so it stays meaningful when read alone.</summary>
    private static string RenderRow(IReadOnlyList<string> headers, IReadOnlyList<string> row) =>
        headers.Count == row.Count && headers.Count > 0
            ? string.Join("; ", headers.Zip(row, (h, v) => $"{h}: {v}"))
            : string.Join(" | ", row);

    private static List<ChunkDraft> PackStructure(List<Unit> units, ChunkingSettings settings)
    {
        var chunks = new List<ChunkDraft>();
        var buffer = new List<Unit>();
        var tokens = 0;

        void Flush()
        {
            if (buffer.Count > 0)
            {
                chunks.Add(Draft(chunks.Count, buffer[0].Path, buffer));
                buffer.Clear();
                tokens = 0;
            }
        }

        foreach (var unit in units)
        {
            if (buffer.Count > 0 && (buffer[0].Section != unit.Section || tokens + unit.Tokens > settings.MaxTokens))
            {
                Flush();
            }

            buffer.Add(unit);
            tokens += unit.Tokens;
        }

        Flush();
        return chunks;
    }

    private static List<ChunkDraft> PackWindows(List<Unit> units, ChunkingSettings settings)
    {
        var chunks = new List<ChunkDraft>();
        var start = 0;
        while (start < units.Count)
        {
            var end = start;
            var tokens = 0;
            while (end < units.Count && (end == start || tokens + units[end].Tokens <= settings.MaxTokens))
            {
                tokens += units[end].Tokens;
                end++;
            }

            chunks.Add(Draft(chunks.Count, units[start].Path, units.GetRange(start, end - start)));
            if (end >= units.Count)
            {
                break;
            }

            // The next window starts far enough back to repeat about OverlapTokens of this one, but always moves forward.
            var next = end;
            var overlap = 0;
            while (next - 1 > start && overlap + units[next - 1].Tokens <= settings.OverlapTokens)
            {
                next--;
                overlap += units[next].Tokens;
            }

            start = next;
        }

        return chunks;
    }

    private static ChunkDraft Draft(int index, string path, List<Unit> units)
    {
        var text = string.Join("\n", units.Select(u => u.Text));
        return new ChunkDraft(index, path, text, EstimateTokens(text));
    }

    /// <summary>
    /// Splits prose at sentence ends: a '.', '!' or '?' followed by whitespace and then an upper-case letter, digit or quote.
    /// "3.5 years", "e.g. python" and "Node.js" stay whole.
    /// </summary>
    public static IReadOnlyList<string> SplitSentences(string text)
    {
        var sentences = new List<string>();
        var current = new StringBuilder();
        for (var i = 0; i < text.Length; i++)
        {
            current.Append(text[i]);
            if (text[i] is '.' or '!' or '?' && i + 1 < text.Length && char.IsWhiteSpace(text[i + 1]))
            {
                var next = i + 1;
                while (next < text.Length && char.IsWhiteSpace(text[next]))
                {
                    next++;
                }

                if (next < text.Length && (char.IsUpper(text[next]) || char.IsDigit(text[next]) || text[next] is '"' or '\''))
                {
                    sentences.Add(current.ToString().Trim());
                    current.Clear();
                    i = next - 1;
                }
            }
        }

        if (current.ToString().Trim() is { Length: > 0 } rest)
        {
            sentences.Add(rest);
        }

        return sentences;
    }
}
