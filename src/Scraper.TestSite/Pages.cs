using System.Net;
using System.Text;

namespace Scraper.TestSite;

/// <summary>Server-rendered HTML for sites A and C and the chaos area, with deliberate noise for the cleaner.</summary>
public static class Pages
{
    public static string E(string? s) => WebUtility.HtmlEncode(s ?? string.Empty);
    public static string Money(decimal p) => "$" + p.ToString("N0", System.Globalization.CultureInfo.InvariantCulture);

    private static string Noise(string prefix) => $$"""
        <div class="cookie-banner" role="dialog">We use cookies to improve your experience. <button type="button">Accept</button></div>
        <div class="ad" data-ad="banner"><p>Sponsored: post three jobs, get the fourth free! <a href="https://ads.example.com/click?utm_source=demojobs">Shop now</a></p></div>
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
        <aside class="ad" data-ad="sidebar"><p>Advertisement: premium recruiting tools</p></aside>
        <footer><p>&copy; Demo Jobs test sites. All jobs are fictional.</p><p><a href="/{prefix}/secret/">Staff area</a> | <a href="/private/notes">Internal notes</a></p></footer>
        </body>
        </html>
        """;

    // ---------- Site A (static) ----------

    private static string NavA(SiteData d) =>
        "<a href=\"/a/\">Home</a> " + string.Join(" ", CatalogStore.Categories.Select(g => $"<a href=\"/a/category/{Text.Slugify(g)}\">{E(g)}</a>"));

    public static string AHome(SiteData d)
    {
        var companies = d.Live.Select(b => b.Company).Distinct().Order().Take(15);
        var main = $"""
            <h1>Demo Jobs Static</h1>
            <p>A small, classic, server-rendered catalog of fictional remote jobs.</p>
            <h2>Categories</h2>
            <ul class="categories">{string.Join("", CatalogStore.Categories.Select(g => $"<li><a href=\"/a/category/{Text.Slugify(g)}\">{E(g)}</a></li>"))}</ul>
            <h2>Featured companies</h2>
            <ul class="companies">{string.Join("", companies.Select(a => $"<li><a href=\"/a/company/{Text.Slugify(a)}\">{E(a)}</a></li>"))}</ul>
            <p>Looking for more? Browse every category above.</p>
            """;
        return Layout("a", "Demo Jobs Static", "Home", NavA(d), main);
    }

    public static string ACategory(SiteData d, string categorySlug, string category)
    {
        var jobs = d.Live.Where(b => b.CategorySlug == categorySlug).OrderBy(b => b.Title).ToArray();
        var rows = string.Join("", jobs.Select(b =>
            $"<tr><td><a href=\"/a/job/{b.Slug}\">{E(b.Title)}</a></td><td><a href=\"/a/company/{b.CompanySlug}\">{E(b.Company)}</a></td><td class=\"list-salary\">{Money(b.Salary)}</td></tr>"));
        var main = $"""
            <h1>{E(category)} jobs</h1>
            <p>{jobs.Length} jobs in this category.</p>
            <table class="listing"><thead><tr><th>Title</th><th>Company</th><th>Salary</th></tr></thead><tbody>{rows}</tbody></table>
            """;
        return Layout("a", "Demo Jobs Static", category, NavA(d), main);
    }

    public static string ACompany(SiteData d, string companySlug)
    {
        var jobs = d.Live.Where(b => b.CompanySlug == companySlug).OrderBy(b => b.Title).ToArray();
        var name = jobs[0].Company;
        var main = $"""
            <h1>{E(name)}</h1>
            <p>{E(name)} has {jobs.Length} open job(s) in the Demo Jobs catalog.</p>
            <ul class="company-jobs">{string.Join("", jobs.Select(b => $"<li><a href=\"/a/job/{b.Slug}\">{E(b.Title)}</a> ({E(b.Category)})</li>"))}</ul>
            """;
        return Layout("a", "Demo Jobs Static", name, NavA(d), main);
    }

    public static string AJob(SiteData d, Job b)
    {
        var related = d.Live.Where(x => x.CategorySlug == b.CategorySlug && x.Slug != b.Slug).OrderBy(x => (x.Id * 7919) % 101).Take(3);
        var main = $"""
            <article class="job">
            <h1 class="job-title">{E(b.Title)}</h1>
            <p class="byline">at <a class="company" href="/a/company/{b.CompanySlug}" data-field="company">{E(b.Company)}</a> in <a href="/a/category/{b.CategorySlug}" data-field="category">{E(b.Category)}</a></p>
            <p>Salary: <span class="salary">{Money(b.Salary)}</span> per year</p>
            <p>Company rating: <span data-field="rating">{b.Rating:0.0}</span> / 5</p>
            <h2>Description</h2>
            {string.Join("\n", b.Description.Select(p => $"<p>{E(p)}</p>"))}
            <h2>Job details</h2>
            <table class="specs"><thead><tr><th>Attribute</th><th>Value</th></tr></thead><tbody>
            <tr><th scope="row">Reference</th><td data-field="reference">{b.Reference}</td></tr>
            <tr><th scope="row">Openings</th><td data-field="openings">{b.Openings}</td></tr>
            <tr><th scope="row">Location</th><td data-field="location">{E(b.Location)}</td></tr>
            <tr><th scope="row">Job type</th><td data-field="jobType">{b.JobType}</td></tr>
            </tbody></table>
            <h2>Skills</h2>
            <ul class="skills">{string.Join("", b.Skills.Select(t => $"<li>{E(t)}</li>"))}</ul>
            <h2>Related jobs</h2>
            <ul class="related">{string.Join("", related.Select(r => $"<li><a href=\"/a/job/{r.Slug}\">{E(r.Title)}</a></li>"))}</ul>
            </article>
            """;
        return Layout("a", "Demo Jobs Static", b.Title, NavA(d), main);
    }

    public static string Secret(string prefix) =>
        Layout(prefix, "Demo Jobs", "Staff area", "<a href=\"/\">Home</a>", "<h1>Staff area</h1><p>Not for crawlers: disallowed by robots.txt.</p>");

    // ---------- Site C (paginated marketplace) ----------

    public const int PageSize = 20;

    private const string NavC = "<a href=\"/c/\">Marketplace</a> <a href=\"/c/catalog?page=1\">Catalog</a>";

    public static string CHome() => Layout("c", "Demo Jobs Board", "Marketplace", NavC, """
        <h1>Demo Jobs Board</h1>
        <p>Hundreds of fictional job postings, twenty to a page.</p>
        <p><a href="/c/catalog?page=1">Browse the full catalog</a></p>
        """);

    public static (string Html, bool Found) CCatalog(SiteData d, int page)
    {
        var total = d.Live.Length;
        var pages = (int)Math.Ceiling(total / (double)PageSize);
        if (page < 1 || page > pages) return (string.Empty, false);

        var items = d.Live.Skip((page - 1) * PageSize).Take(PageSize).ToArray();
        var rows = string.Join("", items.Select(b =>
            $"<tr><td><a href=\"/c/job/{b.Slug}\">{E(b.Title)}</a></td><td>{E(b.Company)}</td><td>{E(b.Category)}</td><td class=\"list-salary\">{Money(b.Salary)}</td></tr>"));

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
            <table class="listing"><thead><tr><th>Title</th><th>Company</th><th>Category</th><th>Salary</th></tr></thead><tbody>{rows}</tbody></table>
            <nav class="pagination" aria-label="Pagination">{links}</nav>
            """;
        return (Layout("c", "Demo Jobs Board", $"Catalog page {page}", NavC, main), true);
    }

    public static string CJob(SiteData d, Job b)
    {
        var idx = Array.IndexOf(d.Live, b);
        var neighbours = new[] { idx - 1, idx + 1 }.Where(i => i >= 0 && i < d.Live.Length).Select(i => d.Live[i]);
        var page = Math.Max(1, idx / PageSize + 1);
        var main = $"""
            <article class="job">
            <h1 class="job-title">{E(b.Title)}</h1>
            <p>Posted by {E(b.Company)}. Salary: <span class="item-salary">{Money(b.Salary)}</span> per year</p>
            {string.Join("\n", b.Description.Select(p => $"<p>{E(p)}</p>"))}
            <h2>Job facts</h2>
            <table class="facts"><thead><tr><th>Fact</th><th>Value</th></tr></thead><tbody>
            <tr><th scope="row">Company</th><td data-field="company">{E(b.Company)}</td></tr>
            <tr><th scope="row">Category</th><td data-field="category">{E(b.Category)}</td></tr>
            <tr><th scope="row">Reference</th><td data-field="reference">{b.Reference}</td></tr>
            <tr><th scope="row">Openings</th><td data-field="openings">{b.Openings}</td></tr>
            <tr><th scope="row">Location</th><td data-field="location">{E(b.Location)}</td></tr>
            <tr><th scope="row">Company rating</th><td data-field="rating">{b.Rating:0.0}</td></tr>
            </tbody></table>
            <h2>Skills</h2>
            <ul class="skills">{string.Join("", b.Skills.Select(t => $"<li>{E(t)}</li>"))}</ul>
            <p><a href="/c/catalog?page={page}">Back to catalog</a></p>
            <ul class="neighbours">{string.Join("", neighbours.Select(r => $"<li><a href=\"/c/job/{r.Slug}\">{E(r.Title)}</a></li>"))}</ul>
            </article>
            """;
        return Layout("c", "Demo Jobs Board", b.Title, NavC, main);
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
