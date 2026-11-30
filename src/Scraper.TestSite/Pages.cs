using System.Net;
using System.Text;

namespace Scraper.TestSite;

/// <summary>Server-rendered HTML for sites A and C and the chaos area, with deliberate noise for the cleaner.</summary>
public static class Pages
{
    public static string E(string? s) => WebUtility.HtmlEncode(s ?? string.Empty);
    public static string Money(decimal p) => "$" + p.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);

    private static string Noise(string prefix) => $$"""
        <div class="cookie-banner" role="dialog">We use cookies to improve your experience. <button type="button">Accept</button></div>
        <div class="ad" data-ad="banner"><p>Sponsored: buy three books, get the fourth free! <a href="https://ads.example.com/click?utm_source=bookhaven">Shop now</a></p></div>
        <script>window.dataLayer = window.dataLayer || []; dataLayer.push({site: '{{prefix}}'});</script>
        <style>.ad { border: 1px dashed #999; } .cookie-banner { position: fixed; bottom: 0; }</style>
        """;

    public static string Layout(string prefix, string siteName, string title, string nav, string main) => $"""
        <!DOCTYPE html>
        <html lang="en">
        <head>
        <meta charset="utf-8">
        <title>{E(title)} | {E(siteName)}</title>
        <meta name="viewport" content="width=device-width, initial-scale=1">
        </head>
        <body>
        {Noise(prefix)}
        <header><nav class="site-nav" aria-label="Main">{nav}</nav></header>
        <main>
        {main}
        </main>
        <aside class="ad" data-ad="sidebar"><p>Advertisement: premium reading lamps</p></aside>
        <footer><p>&copy; BookHaven test sites. All books are fictional.</p><p><a href="/{prefix}/secret/">Staff area</a> | <a href="/private/notes">Internal notes</a></p></footer>
        </body>
        </html>
        """;

    // ---------- Site A (static) ----------

    private static string NavA(SiteData d) =>
        "<a href=\"/a/\">Home</a> " + string.Join(" ", CatalogStore.Genres.Select(g => $"<a href=\"/a/genre/{Text.Slugify(g)}\">{E(g)}</a>"));

    public static string AHome(SiteData d)
    {
        var authors = d.Live.Select(b => b.Author).Distinct().Order().Take(15);
        var main = $"""
            <h1>BookHaven Static</h1>
            <p>A small, classic, server-rendered catalog of fictional books.</p>
            <h2>Genres</h2>
            <ul class="genres">{string.Join("", CatalogStore.Genres.Select(g => $"<li><a href=\"/a/genre/{Text.Slugify(g)}\">{E(g)}</a></li>"))}</ul>
            <h2>Featured authors</h2>
            <ul class="authors">{string.Join("", authors.Select(a => $"<li><a href=\"/a/author/{Text.Slugify(a)}\">{E(a)}</a></li>"))}</ul>
            <p>Looking for more? Browse every genre above.</p>
            """;
        return Layout("a", "BookHaven Static", "Home", NavA(d), main);
    }

    public static string AGenre(SiteData d, string genreSlug, string genre)
    {
        var books = d.Live.Where(b => b.GenreSlug == genreSlug).OrderBy(b => b.Title).ToArray();
        var rows = string.Join("", books.Select(b =>
            $"<tr><td><a href=\"/a/book/{b.Slug}\">{E(b.Title)}</a></td><td><a href=\"/a/author/{b.AuthorSlug}\">{E(b.Author)}</a></td><td class=\"list-price\">{Money(b.Price)}</td></tr>"));
        var main = $"""
            <h1>{E(genre)} books</h1>
            <p>{books.Length} titles in this genre.</p>
            <table class="listing"><thead><tr><th>Title</th><th>Author</th><th>Price</th></tr></thead><tbody>{rows}</tbody></table>
            """;
        return Layout("a", "BookHaven Static", genre, NavA(d), main);
    }

    public static string AAuthor(SiteData d, string authorSlug)
    {
        var books = d.Live.Where(b => b.AuthorSlug == authorSlug).OrderBy(b => b.Title).ToArray();
        var name = books[0].Author;
        var main = $"""
            <h1>{E(name)}</h1>
            <p>{E(name)} has {books.Length} book(s) in the BookHaven catalog.</p>
            <ul class="author-books">{string.Join("", books.Select(b => $"<li><a href=\"/a/book/{b.Slug}\">{E(b.Title)}</a> ({E(b.Genre)})</li>"))}</ul>
            """;
        return Layout("a", "BookHaven Static", name, NavA(d), main);
    }

    public static string ABook(SiteData d, Book b)
    {
        var related = d.Live.Where(x => x.GenreSlug == b.GenreSlug && x.Slug != b.Slug).OrderBy(x => (x.Id * 7919) % 101).Take(3);
        var main = $"""
            <article class="book">
            <h1 class="book-title">{E(b.Title)}</h1>
            <p class="byline">by <a class="author" href="/a/author/{b.AuthorSlug}" data-field="author">{E(b.Author)}</a> in <a href="/a/genre/{b.GenreSlug}" data-field="genre">{E(b.Genre)}</a></p>
            <p>Price: <span class="price">{Money(b.Price)}</span></p>
            <p>Rating: <span data-field="rating">{b.Rating:0.0}</span> / 5</p>
            <h2>Description</h2>
            {string.Join("\n", b.Description.Select(p => $"<p>{E(p)}</p>"))}
            <h2>Specifications</h2>
            <table class="specs"><thead><tr><th>Attribute</th><th>Value</th></tr></thead><tbody>
            <tr><th scope="row">ISBN</th><td data-field="isbn">{b.Isbn}</td></tr>
            <tr><th scope="row">Pages</th><td data-field="pages">{b.Pages}</td></tr>
            <tr><th scope="row">Publisher</th><td data-field="publisher">{E(b.Publisher)}</td></tr>
            <tr><th scope="row">Format</th><td data-field="format">{b.Format}</td></tr>
            </tbody></table>
            <h2>Themes</h2>
            <ul class="themes">{string.Join("", b.Themes.Select(t => $"<li>{E(t)}</li>"))}</ul>
            <h2>Related books</h2>
            <ul class="related">{string.Join("", related.Select(r => $"<li><a href=\"/a/book/{r.Slug}\">{E(r.Title)}</a></li>"))}</ul>
            </article>
            """;
        return Layout("a", "BookHaven Static", b.Title, NavA(d), main);
    }

    public static string Secret(string prefix) =>
        Layout(prefix, "BookHaven", "Staff area", "<a href=\"/\">Home</a>", "<h1>Staff area</h1><p>Not for crawlers: disallowed by robots.txt.</p>");

    // ---------- Site C (paginated marketplace) ----------

    public const int PageSize = 20;

    private const string NavC = "<a href=\"/c/\">Marketplace</a> <a href=\"/c/catalog?page=1\">Catalog</a>";

    public static string CHome() => Layout("c", "BookHaven Marketplace", "Marketplace", NavC, """
        <h1>BookHaven Marketplace</h1>
        <p>Thousands of fictional listings, twenty to a page.</p>
        <p><a href="/c/catalog?page=1">Browse the full catalog</a></p>
        """);

    public static (string Html, bool Found) CCatalog(SiteData d, int page)
    {
        var total = d.Live.Length;
        var pages = (int)Math.Ceiling(total / (double)PageSize);
        if (page < 1 || page > pages) return (string.Empty, false);

        var items = d.Live.Skip((page - 1) * PageSize).Take(PageSize).ToArray();
        var rows = string.Join("", items.Select(b =>
            $"<tr><td><a href=\"/c/item/{b.Slug}\">{E(b.Title)}</a></td><td>{E(b.Author)}</td><td>{E(b.Genre)}</td><td class=\"list-price\">{Money(b.Price)}</td></tr>"));

        var links = new StringBuilder();
        if (page > 1) links.Append($"<a rel=\"prev\" href=\"/c/catalog?page={page - 1}\">Previous</a> ");
        links.Append(page == 1 ? "<span class=\"current\">1</span> " : "<a href=\"/c/catalog?page=1\">1</a> ");
        if (page - 2 > 2) links.Append("<span>&hellip;</span> ");
        for (var p = Math.Max(2, page - 2); p <= Math.Min(pages - 1, page + 2); p++)
        {
            links.Append(p == page ? $"<span class=\"current\">{p}</span> " : $"<a href=\"/c/catalog?page={p}\">{p}</a> ");
        }

        if (page + 2 < pages - 1) links.Append("<span>&hellip;</span> ");
        if (pages > 1) links.Append(page == pages ? $"<span class=\"current\">{pages}</span> " : $"<a href=\"/c/catalog?page={pages}\">{pages}</a> ");
        if (page < pages) links.Append($"<a rel=\"next\" href=\"/c/catalog?page={page + 1}\">Next</a>");

        var main = $"""
            <h1>Catalog, page {page} of {pages}</h1>
            <p>Showing {items.Length} of {total} listings.</p>
            <table class="listing"><thead><tr><th>Title</th><th>Author</th><th>Genre</th><th>Price</th></tr></thead><tbody>{rows}</tbody></table>
            <nav class="pagination" aria-label="Pagination">{links}</nav>
            """;
        return (Layout("c", "BookHaven Marketplace", $"Catalog page {page}", NavC, main), true);
    }

    public static string CItem(SiteData d, Book b)
    {
        var idx = Array.IndexOf(d.Live, b);
        var neighbours = new[] { idx - 1, idx + 1 }.Where(i => i >= 0 && i < d.Live.Length).Select(i => d.Live[i]);
        var page = Math.Max(1, idx / PageSize + 1);
        var main = $"""
            <article class="item">
            <h1 class="item-title">{E(b.Title)}</h1>
            <p>Seller listing for {E(b.Author)}. Price: <span class="item-price">{Money(b.Price)}</span></p>
            {string.Join("\n", b.Description.Select(p => $"<p>{E(p)}</p>"))}
            <h2>Item facts</h2>
            <table class="facts"><thead><tr><th>Fact</th><th>Value</th></tr></thead><tbody>
            <tr><th scope="row">Author</th><td data-field="author">{E(b.Author)}</td></tr>
            <tr><th scope="row">Genre</th><td data-field="genre">{E(b.Genre)}</td></tr>
            <tr><th scope="row">ISBN</th><td data-field="isbn">{b.Isbn}</td></tr>
            <tr><th scope="row">Pages</th><td data-field="pages">{b.Pages}</td></tr>
            <tr><th scope="row">Publisher</th><td data-field="publisher">{E(b.Publisher)}</td></tr>
            <tr><th scope="row">Rating</th><td data-field="rating">{b.Rating:0.0}</td></tr>
            </tbody></table>
            <h2>Themes</h2>
            <ul class="themes">{string.Join("", b.Themes.Select(t => $"<li>{E(t)}</li>"))}</ul>
            <p><a href="/c/catalog?page={page}">Back to catalog</a></p>
            <ul class="neighbours">{string.Join("", neighbours.Select(r => $"<li><a href=\"/c/item/{r.Slug}\">{E(r.Title)}</a></li>"))}</ul>
            </article>
            """;
        return Layout("c", "BookHaven Marketplace", b.Title, NavC, main);
    }

    // ---------- Chaos ----------

    public static string Simple(string title, string body) => $"""
        <!DOCTYPE html>
        <html lang="en"><head><meta charset="utf-8"><title>{E(title)}</title></head>
        <body><nav><a href="/chaos/">Chaos index</a></nav><main><h1>{E(title)}</h1>{body}</main><footer><p>Chaos lab footer</p></footer></body></html>
        """;

    public static string ChaosIndex() => Simple("Chaos lab", """
        <p>Endpoints that misbehave on demand, for failure demos.</p>
        <ul>
        <li><a href="/chaos/ok">Always OK</a></li>
        <li><a href="/chaos/slow?ms=20000">Slow (20 s, longer than the crawler timeout)</a></li>
        <li><a href="/chaos/flaky?key=demo&amp;fail=2">Flaky (500 twice, then OK)</a></li>
        <li><a href="/chaos/throttle?key=demo&amp;n=3&amp;retryAfter=3">Throttled (429 with Retry-After three times, then OK)</a></li>
        <li><a href="/chaos/always-fail">Always fails (500)</a></li>
        <li><a href="/chaos/not-found-gone">Gone (410)</a></li>
        </ul>
        """);
}
