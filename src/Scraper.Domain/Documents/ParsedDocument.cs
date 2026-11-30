namespace Scraper.Domain.Documents;

public sealed record ExtractedLink(string TargetUrl, string Text);

/// <summary>The result of cleaning a fetched HTML page: structure, not a flat text blob.</summary>
public sealed record ParsedDocument(
    string Url,
    string Site,
    string Title,
    IReadOnlyList<ContentBlock> Blocks,
    IReadOnlyDictionary<string, string> Fields,
    IReadOnlyList<ExtractedLink> Links)
{
    public string PlainText => string.Join("\n", Blocks.Select(b => b.ToPlainText()).Where(t => t.Length > 0));
}
