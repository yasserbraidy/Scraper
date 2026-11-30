using Scraper.Domain.Enums;

namespace Scraper.Domain.Documents;

/// <summary>
/// One structural block of a cleaned page. Kept flat (one record plus a discriminator) so it serialises to
/// compact JSON and is trivial to type on the client. Only the fields relevant to <see cref="Type"/> are set.
/// </summary>
public sealed record ContentBlock
{
    public ContentBlockType Type { get; init; }
    public int? Level { get; init; }
    public string? Text { get; init; }
    public bool? Ordered { get; init; }
    public IReadOnlyList<string>? Items { get; init; }
    public IReadOnlyList<string>? Headers { get; init; }
    public IReadOnlyList<IReadOnlyList<string>>? Rows { get; init; }

    public static ContentBlock Heading(int level, string text) =>
        new() { Type = ContentBlockType.Heading, Level = Math.Clamp(level, 1, 6), Text = text };

    public static ContentBlock Paragraph(string text) => new() { Type = ContentBlockType.Paragraph, Text = text };

    public static ContentBlock List(bool ordered, IReadOnlyList<string> items) =>
        new() { Type = ContentBlockType.List, Ordered = ordered, Items = items };

    public static ContentBlock Table(IReadOnlyList<string> headers, IReadOnlyList<IReadOnlyList<string>> rows) =>
        new() { Type = ContentBlockType.Table, Headers = headers, Rows = rows };

    public static ContentBlock Code(string text) => new() { Type = ContentBlockType.Code, Text = text };
    public static ContentBlock Quote(string text) => new() { Type = ContentBlockType.Quote, Text = text };

    /// <summary>Plain text of the block, used for the full-text index.</summary>
    public string ToPlainText() => Type switch
    {
        ContentBlockType.List => string.Join(". ", Items ?? []),
        ContentBlockType.Table => string.Join(
            ". ",
            (Rows ?? []).Select(r => string.Join(" ", r))
                .Prepend(string.Join(" ", Headers ?? []))
                .Where(s => s.Length > 0)),
        _ => Text ?? string.Empty
    };
}
