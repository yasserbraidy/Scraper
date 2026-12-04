using System.Collections.Concurrent;
using Scraper.TestSite;

var builder = WebApplication.CreateBuilder(args);
if (Environment.GetEnvironmentVariable("ASPNETCORE_URLS") is null)
{
    builder.WebHost.UseUrls("http://0.0.0.0:8080");
}

builder.Logging.SetMinimumLevel(LogLevel.Warning);
var app = builder.Build();

var latencyMs = int.TryParse(Environment.GetEnvironmentVariable("TESTSITE_LATENCY_MS"), out var l) ? l : 0;
var flaky = new ConcurrentDictionary<string, int>();
var throttle = new ConcurrentDictionary<string, int>();

IResult Html(string html, int status = 200) => Results.Content(html, "text/html; charset=utf-8", null, status);

// 304-aware response for pages that carry ETag / Last-Modified.
IResult Conditional(HttpContext ctx, Job b, Func<string> render)
{
    var response = ctx.Response;
    response.Headers.ETag = b.ETag;
    response.Headers.LastModified = b.Modified.UtcDateTime.ToString("R");
    response.Headers.CacheControl = "no-cache";
    var inm = ctx.Request.Headers.IfNoneMatch.ToString();
    if (!string.IsNullOrEmpty(inm))
    {
        return inm.Split(',').Select(t => t.Trim()).Contains(b.ETag) ? Results.StatusCode(304) : Html(render());
    }

    if (DateTimeOffset.TryParse(ctx.Request.Headers.IfModifiedSince.ToString(), out var since) && b.Modified <= since)
    {
        return Results.StatusCode(304);
    }

    return Html(render());
}

IResult NotFoundPage() => Html(Pages.Simple("Not found", "<p>No such page.</p>"), 404);

// Per-request latency for site C (benchmark knob).
app.Use(async (ctx, next) =>
{
    if (latencyMs > 0 && ctx.Request.Path.StartsWithSegments("/c"))
    {
        await Task.Delay(latencyMs, ctx.RequestAborted);
    }

    await next();
});

app.MapGet("/", () => Html(Pages.Simple("Demo Jobs test sites",
    "<ul><li><a href=\"/a/\">A: static</a></li><li><a href=\"/b/\">B: JavaScript</a></li><li><a href=\"/c/\">C: paginated</a></li><li><a href=\"/chaos/\">Chaos lab</a></li></ul>")));

app.MapGet("/health", () => Results.Text("ok"));

app.MapGet("/robots.txt", () => Results.Text("""
    # Test site robots.txt: everything is crawlable except the areas below.
    User-agent: *
    Disallow: /private/
    Disallow: /admin/
    Disallow: /a/secret/
    Disallow: /b/secret/
    Disallow: /c/secret/
    """, "text/plain"));

app.MapGet("/private/{**rest}", (string? rest) => Html(Pages.Simple("Private", "<p>Private area.</p>")));
app.MapGet("/{site:regex(^[abc]$)}/secret/{**rest}", (string site) => Html(Pages.Secret(site)));

// ---- Site A: static ----
app.MapGet("/a/", () => Html(Pages.AHome(CatalogStore.Get('a'))));
app.MapGet("/a/category/{slug}", (string slug) =>
{
    var category = CatalogStore.Categories.FirstOrDefault(g => Text.Slugify(g) == slug);
    return category is null ? NotFoundPage() : Html(Pages.ACategory(CatalogStore.Get('a'), slug, category));
});
app.MapGet("/a/company/{slug}", (string slug) =>
{
    var d = CatalogStore.Get('a');
    return d.Live.Any(b => b.CompanySlug == slug) ? Html(Pages.ACompany(d, slug)) : NotFoundPage();
});
app.MapGet("/a/job/{slug}", (HttpContext ctx, string slug) =>
{
    var d = CatalogStore.Get('a');
    var b = d.Find(slug);
    return b is null ? NotFoundPage() : Conditional(ctx, b, () => Pages.AJob(d, b));
});

// ---- Site B: JavaScript rendered ----
IResult Shell() => Html(SiteB.Shell);
app.MapGet("/b/", Shell);
app.MapGet("/b/jobs", Shell);
app.MapGet("/b/job/{slug}", (string slug) => Shell());
app.MapGet("/b/app.js", () => Results.Text(SiteB.Script, "application/javascript"));
app.MapGet("/b/api/jobs", (int? page) =>
{
    var d = CatalogStore.Get('b');
    var p = Math.Max(1, page ?? 1);
    var pages = (int)Math.Ceiling(d.Live.Length / (double)SiteB.PageSize);
    if (p > pages) return Results.NotFound();
    var items = d.Live.Skip((p - 1) * SiteB.PageSize).Take(SiteB.PageSize)
        .Select(b => new { slug = b.Slug, title = b.Title, company = b.Company, salary = b.Salary });
    return Results.Json(new { page = p, pages, total = d.Live.Length, items });
});
app.MapGet("/b/api/job/{slug}", (string slug) =>
{
    var d = CatalogStore.Get('b');
    var b = d.Find(slug);
    if (b is null) return Results.NotFound();
    var related = d.Live.Where(x => x.CategorySlug == b.CategorySlug && x.Slug != b.Slug).OrderBy(x => (x.Id * 7919) % 101).Take(3)
        .Select(x => new { slug = x.Slug, title = x.Title });
    return Results.Json(new
    {
        slug = b.Slug,
        title = b.Title,
        company = b.Company,
        category = b.Category,
        reference = b.Reference,
        location = b.Location,
        openings = b.Openings,
        salary = b.Salary,
        rating = b.Rating,
        jobType = b.JobType,
        description = b.Description,
        skills = b.Skills,
        related
    });
});

// ---- Site C: paginated marketplace ----
app.MapGet("/c/", () => Html(Pages.CHome()));
app.MapGet("/c/catalog", (int? page) =>
{
    var (html, found) = Pages.CCatalog(CatalogStore.Get('c'), page ?? 1);
    return found ? Html(html) : NotFoundPage();
});
app.MapGet("/c/job/{slug}", (HttpContext ctx, string slug) =>
{
    var d = CatalogStore.Get('c');
    var b = d.Find(slug);
    return b is null ? NotFoundPage() : Conditional(ctx, b, () => Pages.CJob(d, b));
});

// ---- Admin: mutate / remove / reset (disallowed by robots.txt) ----
app.MapPost("/admin/mutate", (string site, int? count) =>
{
    if (site is not ("a" or "b" or "c")) return Results.BadRequest("site must be a, b or c");
    var changed = CatalogStore.Mutate(site[0], count ?? 5);
    return Results.Json(new { site, changed });
});
app.MapPost("/admin/remove", (string site, string slug) =>
    site is "a" or "b" or "c" && CatalogStore.Remove(site[0], slug) ? Results.Json(new { site, slug, removed = true }) : Results.NotFound());
app.MapPost("/admin/reset", () =>
{
    CatalogStore.Reset();
    flaky.Clear();
    throttle.Clear();
    return Results.Json(new { reset = true });
});

// ---- Chaos ----
app.MapGet("/chaos/", () => Html(Pages.ChaosIndex()));
app.MapGet("/chaos/ok", () => Html(Pages.Simple("All good", "<p>This page always works.</p><ul><li>one</li><li>two</li></ul>")));
app.MapGet("/chaos/slow", async (HttpContext ctx, int? ms) =>
{
    await Task.Delay(ms ?? 20000, ctx.RequestAborted);
    return Html(Pages.Simple("Slow page", "<p>Finally here.</p>"));
});
app.MapGet("/chaos/flaky", (string? key, int? fail) =>
{
    var n = flaky.AddOrUpdate(key ?? "default", 1, (_, v) => v + 1);
    return n <= (fail ?? 2)
        ? Results.Text($"flaky failure {n}", "text/plain", null, 500)
        : Html(Pages.Simple("Flaky recovered", $"<p>Succeeded on call {n}.</p>"));
});
app.MapGet("/chaos/throttle", (HttpContext ctx, string? key, int? n, int? retryAfter) =>
{
    var count = throttle.AddOrUpdate(key ?? "default", 1, (_, v) => v + 1);
    if (count <= (n ?? 3))
    {
        ctx.Response.Headers.RetryAfter = (retryAfter ?? 3).ToString();
        return Results.Text($"slow down ({count})", "text/plain", null, 429);
    }

    return Html(Pages.Simple("Throttle passed", $"<p>Allowed on call {count}.</p>"));
});
app.MapGet("/chaos/always-fail", () => Results.Text("permanent failure", "text/plain", null, 500));
app.MapGet("/chaos/not-found-gone", () => Results.Text("gone", "text/plain", null, 410));
app.MapMethods("/chaos/reset", ["GET", "POST"], () =>
{
    flaky.Clear();
    throttle.Clear();
    return Results.Json(new { reset = true });
});

app.Run();
