using System.Text.RegularExpressions;
using AngleSharp;
using AngleSharp.Dom;
using AngleSharp.Html.Dom;
using AngleSharp.Html.Parser;
using Scraper.Application.Abstractions;
using Scraper.Application.Sites;
using Scraper.Domain.Crawling;
using Scraper.Domain.Documents;

namespace Scraper.Infrastructure.Crawling;

/// <summary>
/// Cleans HTML with a real HTML5 parser and CSS selectors (no regex over markup, no AI): strips scripts, styles,
/// navigation, footers and ads, then walks the content area emitting structural blocks (headings, paragraphs, lists,
/// tables, code, quotes). Links are collected from the whole page <em>before</em> cleaning, because navigation and
/// pagination links are exactly what the crawler needs.
/// </summary>
public sealed partial class AngleSharpDocumentParser : IDocumentParser
{
    private const int MaxLinkTextLength = 200;
    private const int MaxTableRows = 500;

    private static readonly string[] NoiseSelectors =
    [
        "script", "style", "noscript", "template", "iframe", "svg", "canvas", "form", "nav", "footer", "aside",
        "body > header", "[role=navigation]", "[role=banner]", "[role=contentinfo]", "[role=complementary]",
        "[aria-hidden=true]", "[hidden]",
        ".ad", ".ads", ".advert", ".advertisement", ".sponsored", "[class*=advert]", "[id*=advert]", "[class*=ad-slot]",
        "[class*=cookie]", "[id*=cookie]", ".breadcrumb", ".breadcrumbs", ".pagination"
    ];

    private static readonly string[] ContentFallbacks = ["main", "[role=main]", "article", "body"];

    private static readonly HashSet<string> Inline = new(StringComparer.Ordinal)
    {
        "a", "abbr", "b", "bdi", "bdo", "br", "cite", "code", "data", "dfn", "em", "i", "kbd", "mark", "q", "s", "samp",
        "small", "span", "strong", "sub", "sup", "time", "u", "var", "wbr", "label"
    };

    private static readonly IBrowsingContext Context = BrowsingContext.New(Configuration.Default);

    public ParsedDocument Parse(string html, Uri url, SiteDefinition site)
    {
        var parser = Context.GetService<IHtmlParser>() ?? throw new InvalidOperationException("No HTML parser available.");
        var dom = parser.ParseDocument(html);

        UseAbsoluteTimes(dom);
        var links = ExtractLinks(dom, url);
        var fields = ExtractFields(dom, site);

        foreach (var selector in NoiseSelectors.Concat(site.RemoveSelectors))
        {
            foreach (var node in dom.QuerySelectorAll(selector).ToList())
            {
                node.Remove();
            }
        }

        var root = FindRoot(dom, site);
        var title = Normalize(root.QuerySelector("h1")?.TextContent) is { Length: > 0 } h1
            ? h1
            : Normalize(dom.Title);

        var blocks = new List<ContentBlock>();
        Walk(root, blocks);

        return new ParsedDocument(url.ToString(), site.Key, title, blocks, fields, links);
    }

    private static IElement FindRoot(IDocument dom, SiteDefinition site)
    {
        if (!string.IsNullOrWhiteSpace(site.ContentSelector) && dom.QuerySelector(site.ContentSelector) is { } configured)
        {
            return configured;
        }

        foreach (var selector in ContentFallbacks)
        {
            if (dom.QuerySelector(selector) is { } found)
            {
                return found;
            }
        }

        return dom.DocumentElement;
    }

    // ---- blocks ------------------------------------------------------------------------------------------------

    private static void Walk(IElement container, List<ContentBlock> blocks)
    {
        var run = new System.Text.StringBuilder();

        void Flush()
        {
            var text = Normalize(run.ToString());
            run.Clear();
            if (text.Length > 0)
            {
                blocks.Add(ContentBlock.Paragraph(text));
            }
        }

        foreach (var node in container.ChildNodes)
        {
            if (node is IText text)
            {
                run.Append(text.Data).Append(' ');
                continue;
            }

            if (node is not IElement element)
            {
                continue;
            }

            var tag = element.LocalName;
            if (Inline.Contains(tag))
            {
                run.Append(element.TextContent).Append(' ');
                continue;
            }

            Flush();
            switch (tag)
            {
                case "h1" or "h2" or "h3" or "h4" or "h5" or "h6":
                    if (Normalize(element.TextContent) is { Length: > 0 } heading)
                    {
                        blocks.Add(ContentBlock.Heading(tag[1] - '0', heading));
                    }

                    break;
                case "p":
                    if (Normalize(element.TextContent) is { Length: > 0 } paragraph)
                    {
                        blocks.Add(ContentBlock.Paragraph(paragraph));
                    }

                    break;
                case "ul" or "ol":
                    var items = element.Children.Where(c => c.LocalName == "li")
                        .Select(li => Normalize(li.TextContent)).Where(t => t.Length > 0).ToList();
                    if (items.Count > 0)
                    {
                        blocks.Add(ContentBlock.List(tag == "ol", items));
                    }

                    break;
                case "dl":
                    var definitions = ReadDefinitionList(element);
                    if (definitions.Count > 0)
                    {
                        blocks.Add(ContentBlock.List(false, definitions));
                    }

                    break;
                case "table":
                    if (ReadTable(element) is { } table)
                    {
                        blocks.Add(table);
                    }

                    break;
                case "pre":
                    var code = element.TextContent.Trim('\r', '\n');
                    if (!string.IsNullOrWhiteSpace(code))
                    {
                        blocks.Add(ContentBlock.Code(code));
                    }

                    break;
                case "blockquote":
                    if (Normalize(element.TextContent) is { Length: > 0 } quote)
                    {
                        blocks.Add(ContentBlock.Quote(quote));
                    }

                    break;
                case "img" or "picture" or "video" or "audio" or "hr" or "button" or "input" or "select" or "textarea":
                    break;
                default:
                    Walk(element, blocks);
                    break;
            }
        }

        Flush();
    }

    private static List<string> ReadDefinitionList(IElement dl)
    {
        var result = new List<string>();
        string? term = null;
        foreach (var child in dl.Children)
        {
            var text = Normalize(child.TextContent);
            if (child.LocalName == "dt")
            {
                term = text;
            }
            else if (child.LocalName == "dd" && text.Length > 0)
            {
                result.Add(term is { Length: > 0 } ? $"{term}: {text}" : text);
            }
        }

        return result;
    }

    private static ContentBlock? ReadTable(IElement table)
    {
        var rows = table.QuerySelectorAll("tr").ToList();
        if (rows.Count == 0)
        {
            return null;
        }

        List<string> headers = [];
        var firstIsHeader = rows[0].Children.Any() && rows[0].Children.All(c => c.LocalName == "th");
        if (firstIsHeader)
        {
            headers = rows[0].Children.Select(c => Normalize(c.TextContent)).ToList();
            rows.RemoveAt(0);
        }

        var body = rows.Take(MaxTableRows)
            .Select(r => (IReadOnlyList<string>)r.Children.Where(c => c.LocalName is "td" or "th")
                .Select(c => Normalize(c.TextContent)).ToList())
            .Where(r => r.Any(c => c.Length > 0))
            .ToList();

        return headers.Count == 0 && body.Count == 0 ? null : ContentBlock.Table(headers, body);
    }

    // ---- fields and links ----------------------------------------------------------------------------------------

    /// <summary>
    /// Sites print "2 hours ago" next to a machine-readable date. Left as is, that text changes every hour and every page
    /// would get a new version on each crawl. The visible text becomes the absolute date, which only changes when the
    /// source date does.
    /// </summary>
    private static void UseAbsoluteTimes(IDocument dom)
    {
        foreach (var time in dom.QuerySelectorAll("time[datetime]"))
        {
            if (time.GetAttribute("datetime") is { Length: > 0 } absolute)
            {
                time.TextContent = absolute.Trim();
            }
        }
    }

    private static Dictionary<string, string> ExtractFields(IDocument dom, SiteDefinition site)
    {
        var fields = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (name, rule) in site.Fields)
        {
            if (string.IsNullOrWhiteSpace(rule.Selector) || dom.QuerySelector(rule.Selector) is not { } element)
            {
                continue;
            }

            var value = rule.Attribute is { Length: > 0 } attr ? element.GetAttribute(attr) : element.TextContent;
            value = Normalize(value);
            if (value.Length > 0)
            {
                fields[name] = value;
            }
        }

        return fields;
    }

    private static List<ExtractedLink> ExtractLinks(IDocument dom, Uri pageUrl)
    {
        var baseUri = dom.QuerySelector("base[href]")?.GetAttribute("href") is { } baseHref
                      && Uri.TryCreate(pageUrl, baseHref, out var resolvedBase)
            ? resolvedBase
            : pageUrl;

        var seen = new HashSet<(string, string)>();
        var links = new List<ExtractedLink>();

        void Add(string? href, string text)
        {
            if (UrlNormalizer.TryNormalize(href, baseUri, out var target) && seen.Add((target, text)))
            {
                links.Add(new ExtractedLink(target, text));
            }
        }

        foreach (var a in dom.QuerySelectorAll("a[href]"))
        {
            var text = Normalize(a.TextContent);
            if (text.Length == 0)
            {
                text = Normalize(a.QuerySelector("img")?.GetAttribute("alt") ?? a.GetAttribute("title"));
            }

            Add(a.GetAttribute("href"), Truncate(text, MaxLinkTextLength));
        }

        // <link rel="next|prev"> is how paginated listings announce their neighbours.
        foreach (var link in dom.QuerySelectorAll("link[rel~=next], link[rel~=prev]"))
        {
            Add(link.GetAttribute("href"), link.GetAttribute("rel") ?? "next");
        }

        return links;
    }

    /// <summary>Cuts to at most <paramref name="max"/> chars without splitting a surrogate pair (half an emoji cannot be stored as UTF-8).</summary>
    public static string Truncate(string text, int max)
    {
        if (text.Length <= max)
        {
            return text;
        }

        return char.IsHighSurrogate(text[max - 1]) ? text[..(max - 1)] : text[..max];
    }

    private static string Normalize(string? text) =>
        string.IsNullOrEmpty(text) ? string.Empty : Whitespace().Replace(text, " ").Trim();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();
}
