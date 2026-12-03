using Scraper.Application.Crawling;
using Scraper.Application.Sites;
using Scraper.Domain.Documents;
using Scraper.Domain.Enums;
using Scraper.Infrastructure.Crawling;

namespace Scraper.UnitTests;

public class HtmlCleaningTests
{
    private static readonly AngleSharpDocumentParser Parser = new();

    private static SiteDefinition Site => new()
    {
        Key = "bookhaven-static",
        ContentSelector = "main",
        RemoveSelectors = [".ad", ".cookie-banner", "nav", "aside", "footer", "script", "style"],
        Fields = new()
        {
            ["price"] = new() { Selector = ".price" },
            ["isbn"] = new() { Selector = "[data-field='isbn']" },
            ["author"] = new() { Selector = "[data-field='author']" },
            ["publisher"] = new() { Selector = "[data-field='publisher']" },
            ["pages"] = new() { Selector = "[data-field='pages']" },
            ["genre"] = new() { Selector = "[data-field='genre']" },
            ["rating"] = new() { Selector = "[data-field='rating']" }
        }
    };

    private static string Fixture(string name) => File.ReadAllText(Path.Combine("Fixtures", name));

    private static ParsedDocument Parse(string fixture) =>
        Parser.Parse(Fixture(fixture), new Uri("http://testsite:8080/a/book/the-crimson-witness-38"), Site);

    [Fact]
    public void Extracts_title_structure_and_site_fields()
    {
        var doc = Parse("a-book-detail.html");

        Assert.Equal("The Crimson Witness", doc.Title);
        Assert.Equal("$33.54", doc.Fields["price"]);
        Assert.Equal("9784236712968", doc.Fields["isbn"]);
        Assert.Equal("Jonas Hartley", doc.Fields["author"]);
        Assert.Contains(doc.Blocks, b => b.Type == ContentBlockType.Heading && b.Text == "Specifications");
        Assert.Contains(doc.Blocks, b => b.Type == ContentBlockType.Paragraph);
        Assert.Contains(doc.Blocks, b => b.Type == ContentBlockType.List);
    }

    [Fact]
    public void Keeps_tables_as_headers_and_rows()
    {
        var table = Assert.Single(Parse("a-book-detail.html").Blocks, b => b.Type == ContentBlockType.Table);
        Assert.NotEmpty(table.Rows!);
        Assert.Contains(table.Rows!, r => r.Contains("9784236712968"));
    }

    [Fact]
    public void Removes_scripts_styles_navigation_footers_and_ads()
    {
        var doc = Parser.Parse(Fixture("page-with-noise.html"), new Uri("http://testsite:8080/a/x"), Site);
        var text = doc.PlainText;

        Assert.DoesNotContain("<script", text);
        Assert.DoesNotContain("function", text);
        Assert.DoesNotContain("cookie", text, StringComparison.OrdinalIgnoreCase);
        Assert.NotEmpty(doc.Blocks);
    }

    [Fact]
    public void Collects_links_with_text_from_the_whole_page()
    {
        var doc = Parse("a-book-detail.html");
        Assert.Contains(doc.Links, l => l.TargetUrl.Contains("/a/author/jonas-hartley") && l.Text == "Jonas Hartley");
    }

    [Fact]
    public void Changed_page_produces_a_different_content_hash_only_when_content_changed()
    {
        var original = Parse("a-book-detail.html");
        var again = Parse("a-book-detail.html");
        var changed = Parse("a-book-detail-changed.html");

        static string Hash(ParsedDocument d) => ContentHasher.Compute(d.Title, d.Blocks, d.Fields);
        Assert.Equal(Hash(original), Hash(again));
        Assert.NotEqual(Hash(original), Hash(changed));
        Assert.Equal("$35.04", changed.Fields["price"]);
    }

    [Fact]
    public void Rendered_javascript_page_parses_like_a_static_one()
    {
        var site = Site;
        site.ContentSelector = "main.rendered";
        var doc = Parser.Parse(Fixture("b-book-detail-rendered.html"), new Uri("http://testsite:8080/b/book/x"), site);
        Assert.NotEmpty(doc.Title);
        Assert.NotEmpty(doc.Blocks);
    }

    [Fact]
    public void Javascript_shell_without_rendering_yields_no_valid_document()
    {
        var site = Site;
        site.ContentSelector = "main.rendered";
        var doc = Parser.Parse(Fixture("b-shell.html"), new Uri("http://testsite:8080/b/book/x"), site);
        Assert.NotEmpty(new DocumentSchemaValidator().Validate(doc, site));
    }

    [Fact]
    public void Schema_accepts_a_good_document_and_rejects_a_bad_one()
    {
        var validator = new DocumentSchemaValidator();
        Assert.Empty(validator.Validate(Parse("a-book-detail.html"), Site));

        var bad = new ParsedDocument("not-a-url", "", "", [], new Dictionary<string, string>(), []);
        var errors = validator.Validate(bad, Site);
        Assert.Contains(errors, e => e.Contains("url"));
        Assert.Contains(errors, e => e.Contains("title"));
        Assert.Contains(errors, e => e.Contains("content blocks"));
    }

    [Fact]
    public void Schema_enforces_required_site_fields()
    {
        var site = Site;
        site.Fields["sku"] = new() { Selector = ".sku", Required = true };
        Assert.Contains(new DocumentSchemaValidator().Validate(Parse("a-book-detail.html"), site), e => e.Contains("sku"));
    }

    [Fact]
    public void Truncate_does_not_split_a_surrogate_pair()
    {
        var text = new string('a', 199) + char.ConvertFromUtf32(0x1F3AF) + "tail";   // emoji occupies chars 199 and 200
        var cut = AngleSharpDocumentParser.Truncate(text, 200);
        Assert.Equal(199, cut.Length);
        Assert.DoesNotContain(cut.AsEnumerable(), char.IsSurrogate);
    }
}
