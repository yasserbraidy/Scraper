using Scraper.Domain.Documents;

namespace Scraper.UnitTests;

public class ChangeDetectionTests
{
    private static readonly IReadOnlyDictionary<string, string> Fields = new Dictionary<string, string> { ["salary"] = "$1", ["reference"] = "x" };
    private static readonly IReadOnlyList<ContentBlock> Blocks = [ContentBlock.Heading(2, "H"), ContentBlock.Paragraph("text")];

    [Fact]
    public void Same_content_gives_same_hash()
    {
        Assert.Equal(ContentHasher.Compute("T", Blocks, Fields), ContentHasher.Compute("T", [ContentBlock.Heading(2, "H"), ContentBlock.Paragraph("text")], new Dictionary<string, string>(Fields)));
    }

    [Fact]
    public void Field_order_does_not_matter()
    {
        var reordered = new Dictionary<string, string> { ["reference"] = "x", ["salary"] = "$1" };
        Assert.Equal(ContentHasher.Compute("T", Blocks, Fields), ContentHasher.Compute("T", Blocks, reordered));
    }

    [Fact]
    public void A_changed_field_title_or_block_changes_the_hash()
    {
        var baseline = ContentHasher.Compute("T", Blocks, Fields);
        Assert.NotEqual(baseline, ContentHasher.Compute("T", Blocks, new Dictionary<string, string> { ["salary"] = "$2", ["reference"] = "x" }));
        Assert.NotEqual(baseline, ContentHasher.Compute("T2", Blocks, Fields));
        Assert.NotEqual(baseline, ContentHasher.Compute("T", [ContentBlock.Heading(2, "H"), ContentBlock.Paragraph("other")], Fields));
    }

    [Fact]
    public void Url_hash_is_stable_and_hex()
    {
        var h = ContentHasher.HashUrl("http://h/a");
        Assert.Equal(h, ContentHasher.HashUrl("http://h/a"));
        Assert.Equal(64, h.Length);
    }
}
