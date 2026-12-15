using Scraper.Domain.Documents;

namespace Scraper.UnitTests;

public class ChunkerTests
{
    private static readonly IReadOnlyDictionary<string, string> NoFields = new Dictionary<string, string>();
    private static readonly ChunkingSettings Structure = new("structure", ChunkMode.Structure, 60, 0);
    private static readonly ChunkingSettings Window = new("window", ChunkMode.SentenceWindow, 30, 12);

    private static IReadOnlyList<ChunkDraft> Run(ChunkingSettings s, params ContentBlock[] blocks) => Chunker.Chunk("Senior Rust Engineer", blocks, NoFields, s);

    /// <summary>A new chunk starts at every heading and records the title and the headings above it as its path.</summary>
    [Fact]
    public void Structure_chunks_start_at_headings_and_keep_the_heading_path()
    {
        var chunks = Run(
            Structure,
            ContentBlock.Heading(2, "About the role"), ContentBlock.Paragraph("Build services in Rust."),
            ContentBlock.Heading(2, "Requirements"), ContentBlock.Heading(3, "Must have"), ContentBlock.Paragraph("Five years of Rust."));

        Assert.Equal(["Senior Rust Engineer > About the role", "Senior Rust Engineer > Requirements > Must have"], chunks.Select(c => c.HeadingPath));
        Assert.Equal([0, 1], chunks.Select(c => c.Index));
        Assert.Contains("Rust", chunks[0].ForEmbedding);
        Assert.StartsWith("Senior Rust Engineer > About the role\n", chunks[0].ForEmbedding);
    }

    /// <summary>A sibling heading replaces the previous heading of the same level in the path instead of nesting under it.</summary>
    [Fact]
    public void A_sibling_heading_replaces_the_previous_one_in_the_path()
    {
        var chunks = Run(
            Structure,
            ContentBlock.Heading(2, "A"), ContentBlock.Heading(3, "A1"), ContentBlock.Paragraph("one."),
            ContentBlock.Heading(2, "B"), ContentBlock.Paragraph("two."));

        Assert.Equal("Senior Rust Engineer > B", chunks[^1].HeadingPath);
    }

    /// <summary>A table is never cut mid-row: every row lands whole in one chunk, written with its column names.</summary>
    [Fact]
    public void A_table_is_split_between_rows_never_inside_one()
    {
        var rows = Enumerable.Range(1, 8).Select(i => (IReadOnlyList<string>)[$"Skill{i}", $"level {i} with a long description of the requirement"]).ToList();
        var table = ContentBlock.Table(["Skill", "Level"], rows);

        var chunks = Run(Structure with { MaxTokens = 40 }, table);

        Assert.True(chunks.Count > 1);
        for (var i = 1; i <= 8; i++)
        {
            var row = $"Skill: Skill{i}; Level: level {i} with a long description of the requirement";
            Assert.Single(chunks, c => c.Text.Contains(row));
        }
    }

    /// <summary>The fields extracted by Phase 1 selectors become a chunk of their own under "Details".</summary>
    [Fact]
    public void Extracted_fields_become_their_own_details_chunk()
    {
        var fields = new Dictionary<string, string> { ["region"] = "Europe", ["company"] = "Acme" };

        var chunks = Chunker.Chunk("Rust dev", [ContentBlock.Paragraph("Write code.")], fields, Structure);

        Assert.Equal("Rust dev > Details", chunks[0].HeadingPath);
        Assert.Equal("company: Acme\nregion: Europe", chunks[0].Text);
        Assert.Equal("Write code.", chunks[1].Text);
    }

    /// <summary>A long paragraph is cut at sentence ends and each chunk stays within the limit.</summary>
    [Fact]
    public void A_long_paragraph_is_split_on_sentence_boundaries_within_the_limit()
    {
        var text = string.Join(" ", Enumerable.Range(1, 12).Select(i => $"This is sentence number {i} of the posting."));

        var chunks = Run(Structure with { MaxTokens = 30 }, ContentBlock.Paragraph(text));

        Assert.True(chunks.Count > 1);
        Assert.All(chunks, c => Assert.True(c.TokenCount <= 36, $"chunk too long: {c.TokenCount}"));
        Assert.All(chunks, c => Assert.EndsWith(".", c.Text));
        Assert.Equal(12, chunks.Sum(c => c.Text.Split('\n').Length));
    }

    /// <summary>List items stay whole and keep their bullet or number.</summary>
    [Fact]
    public void List_items_stay_whole()
    {
        var chunks = Run(Structure, ContentBlock.List(true, ["First step", "Second step"]), ContentBlock.List(false, ["Remote"]));

        Assert.Equal("1. First step\n2. Second step\n- Remote", chunks[0].Text);
    }

    /// <summary>Sentence windows overlap their neighbour, always move forward, and cover every sentence.</summary>
    [Fact]
    public void Sentence_windows_overlap_and_cover_everything()
    {
        var sentences = Enumerable.Range(1, 10).Select(i => $"Sentence number {i} is here.").ToList();

        var chunks = Run(Window, ContentBlock.Paragraph(string.Join(" ", sentences)));

        Assert.True(chunks.Count >= 3);
        for (var i = 1; i < chunks.Count; i++)
        {
            var previous = chunks[i - 1].Text.Split('\n');
            Assert.Contains(chunks[i].Text.Split('\n')[0], previous);
        }

        Assert.All(sentences, s => Assert.Contains(chunks, c => c.Text.Contains(s)));
    }

    /// <summary>Chunking is deterministic: the same page and setting give identical chunks, which the cache and re-indexing rely on.</summary>
    [Fact]
    public void Chunking_is_deterministic()
    {
        ContentBlock[] blocks = [ContentBlock.Heading(2, "A"), ContentBlock.Paragraph("One. Two. Three.")];

        Assert.Equal(Run(Structure, blocks), Run(Structure, blocks));
        Assert.Equal(Run(Window, blocks), Run(Window, blocks));
    }

    /// <summary>A page with no content gives no chunks.</summary>
    [Fact]
    public void An_empty_page_has_no_chunks()
    {
        Assert.Empty(Run(Structure));
        Assert.Empty(Run(Window, ContentBlock.Heading(2, "Only a heading")));
    }

    /// <summary>Decimals, domains and abbreviations are not sentence ends.</summary>
    [Fact]
    public void Sentence_splitting_ignores_decimals_domains_and_abbreviations()
    {
        Assert.Equal(["We need 3.5 years of Node.js, e.g. python is fine.", "Apply now!"], Chunker.SplitSentences("We need 3.5 years of Node.js, e.g. python is fine. Apply now!"));
    }

    /// <summary>The token estimate is characters over four, rounded up.</summary>
    [Fact]
    public void Tokens_are_estimated_from_length()
    {
        Assert.Equal(0, Chunker.EstimateTokens(""));
        Assert.Equal(1, Chunker.EstimateTokens("abcd"));
        Assert.Equal(2, Chunker.EstimateTokens("abcde"));
    }
}
