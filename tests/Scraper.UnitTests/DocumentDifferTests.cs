using Scraper.Application.Features.Tracking;
using Scraper.Domain.Documents;

namespace Scraper.UnitTests;

public class DocumentDifferTests
{
    private static ContentBlock[] Blocks(params string[] paragraphs) => paragraphs.Select(ContentBlock.Paragraph).ToArray();

    [Fact]
    public void Identical_documents_have_no_changes()
    {
        var (diff, added, removed) = DocumentDiffer.DiffBlocks(Blocks("a", "b"), Blocks("a", "b"));
        Assert.Equal(0, added);
        Assert.Equal(0, removed);
        Assert.All(diff, d => Assert.Equal(DiffKind.Same, d.Kind));
    }

    [Fact]
    public void Reports_added_and_removed_blocks_in_order()
    {
        var (diff, added, removed) = DocumentDiffer.DiffBlocks(Blocks("a", "b", "c"), Blocks("a", "x", "c", "d"));

        Assert.Equal(2, added);
        Assert.Equal(1, removed);
        Assert.Equal(
            ["Same:a", "Removed:b", "Added:x", "Same:c", "Added:d"],
            diff.Select(d => $"{d.Kind}:{d.Text}"));
    }

    [Fact]
    public void A_changed_block_type_counts_as_a_change()
    {
        var (_, added, removed) = DocumentDiffer.DiffBlocks([ContentBlock.Paragraph("Title")], [ContentBlock.Heading(2, "Title")]);
        Assert.Equal(1, added);
        Assert.Equal(1, removed);
    }

    [Fact]
    public void Field_diff_lists_only_changed_added_and_removed_fields()
    {
        var before = new Dictionary<string, string> { ["salary"] = "$1", ["reference"] = "x", ["gone"] = "y" };
        var after = new Dictionary<string, string> { ["salary"] = "$2", ["reference"] = "x", ["new"] = "z" };

        var fields = DocumentDiffer.DiffFields(before, after);

        Assert.Equal(["gone", "new", "salary"], fields.Select(f => f.Name));
        Assert.Equal(("$1", "$2"), (fields.Single(f => f.Name == "salary").Before, fields.Single(f => f.Name == "salary").After));
        Assert.Null(fields.Single(f => f.Name == "gone").After);
        Assert.Null(fields.Single(f => f.Name == "new").Before);
    }
}
