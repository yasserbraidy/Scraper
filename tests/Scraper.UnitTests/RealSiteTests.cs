using Scraper.Application.Sites;
using Scraper.Domain.Documents;
using Scraper.Domain.Enums;
using Scraper.Infrastructure.Crawling;

namespace Scraper.UnitTests;

/// <summary>
/// Cleaning and field extraction for the three real sites, on saved HTML (no network) and with the real config/sites.json,
/// so a selector or scope change in the config that breaks a site fails here.
/// </summary>
public class RealSiteTests
{
    private static readonly AngleSharpDocumentParser Parser = new();
    private static readonly IReadOnlyList<SiteDefinition> Sites =
        JsonSiteCatalog.Parse(File.ReadAllText(Path.Combine("Fixtures", "sites.json")));

    private static SiteDefinition Site(string key) => Sites.Single(s => s.Key == key);

    private static ParsedDocument Parse(string key, string fixture, string url) =>
        Parser.Parse(File.ReadAllText(Path.Combine("Fixtures", fixture)), new Uri(url), Site(key));

    // ---- We Work Remotely (static) ----

    private static ParsedDocument WwrJob() => Parse("weworkremotely", "weworkremotely-job.html",
        "https://weworkremotely.com/remote-jobs/collibra-director-professional-services");

    [Fact]
    public void Wwr_job_has_title_structure_and_sidebar_fields()
    {
        var doc = WwrJob();

        Assert.Equal("Director, Professional Services", doc.Title);
        Assert.Equal("Collibra", doc.Fields["company"]);
        Assert.Equal("Full-Time", doc.Fields["jobType"]);
        Assert.Equal("Customer Support", doc.Fields["category"]);   // not the job type, which links to the same category page
        Assert.Contains("Australia", doc.Fields["region"]);
        Assert.Contains(doc.Blocks, b => b.Type == ContentBlockType.Heading);
        Assert.Contains(doc.Blocks, b => b.Type == ContentBlockType.List && b.Items!.Count > 3);
    }

    [Fact]
    public void Wwr_job_drops_navigation_and_apply_widgets()
    {
        var text = WwrJob().PlainText;
        Assert.DoesNotContain("Global Payroll", text);
        Assert.DoesNotContain("Top Trending Remote Jobs", text);
        Assert.DoesNotContain("Create an account to view full job details", text);
    }

    [Fact]
    public void Wwr_listing_links_to_job_pages_that_are_in_scope()
    {
        var doc = Parse("weworkremotely", "weworkremotely-listing.html", "https://weworkremotely.com/remote-jobs");
        var jobLinks = doc.Links.Where(l => l.TargetUrl.Contains("/remote-jobs/")).ToList();

        Assert.True(jobLinks.Count >= 8);
        Assert.Contains(jobLinks, l => Site("weworkremotely").IsUrlAllowed(l.TargetUrl));
    }

    [Theory]
    [InlineData("https://weworkremotely.com/remote-jobs/6sense-vp-product-management", true)]            // slug starting with a digit
    [InlineData("https://weworkremotely.com/remote-jobs/newrelic-site-reliability-engineer", true)]      // slug starting with "new"
    [InlineData("https://weworkremotely.com/remote-jobs/new", false)]
    [InlineData("https://weworkremotely.com/remote-jobs/find-your-plan", false)]
    [InlineData("https://weworkremotely.com/remote-jobs/123", false)]
    [InlineData("https://weworkremotely.com/categories/remote-design-jobs", true)]
    [InlineData("https://weworkremotely.com/account/login", false)]
    [InlineData("https://example.com/remote-jobs/x", false)]
    public void Wwr_scope(string url, bool allowed) => Assert.Equal(allowed, Site("weworkremotely").IsUrlAllowed(url));

    // ---- Arbeitnow (paginated) ----

    private static ParsedDocument AnJob() => Parse("arbeitnow", "arbeitnow-job.html",
        "https://www.arbeitnow.com/jobs/companies/engagedmd/remote-accounting-manager-418922");

    [Fact]
    public void Arbeitnow_job_keeps_the_description_and_drops_site_chrome()
    {
        var doc = AnJob();
        var text = doc.PlainText;

        Assert.Equal("Accounting Manager", doc.Title);
        Assert.Equal("Engagedmd", doc.Fields["company"]);
        Assert.Matches(@"^\d{4}-\d{2}-\d{2}", doc.Fields["posted"]);
        Assert.Contains("What You’ll Do", text);
        Assert.Contains(doc.Blocks, b => b.Type == ContentBlockType.List);
        Assert.DoesNotContain("Tax Calculator", text);
        Assert.DoesNotContain("Visa Sponsorship", text);
        Assert.DoesNotContain("Post a Job", text);
    }

    [Fact]
    public void Arbeitnow_listing_yields_pagination_and_job_links_within_scope()
    {
        var doc = Parse("arbeitnow", "arbeitnow-listing.html", "https://www.arbeitnow.com/jobs/locations/remote?page=2");
        var site = Site("arbeitnow");

        Assert.Contains(doc.Links, l => l.TargetUrl.EndsWith("remote?page=3") && site.IsUrlAllowed(l.TargetUrl));
        Assert.Contains(doc.Links, l => l.TargetUrl.Contains("/jobs/companies/") && site.IsUrlAllowed(l.TargetUrl));
        Assert.Empty(doc.Fields);   // a listing is not a job: no company/posted taken from the first card
    }

    [Theory]
    [InlineData("https://www.arbeitnow.com/jobs/locations/remote", true)]
    [InlineData("https://www.arbeitnow.com/jobs/locations/remote?page=20", true)]
    [InlineData("https://www.arbeitnow.com/jobs/locations/remote?page=21", true)]
    [InlineData("https://www.arbeitnow.com/jobs/locations/remote?page=50", true)]
    [InlineData("https://www.arbeitnow.com/jobs/locations/remote?page=51", false)]   // crawl cap: 50 listing pages
    [InlineData("https://www.arbeitnow.com/jobs/locations/remote?page=107", false)]
    [InlineData("https://www.arbeitnow.com/jobs/companies/engagedmd/remote-accounting-manager-418922", true)]
    [InlineData("https://www.arbeitnow.com/api/job-board-api", false)]
    public void Arbeitnow_scope_caps_listing_pages(string url, bool allowed) =>
        Assert.Equal(allowed, Site("arbeitnow").IsUrlAllowed(url));

    // ---- Remote OK (JavaScript-rendered; the fixture is the DOM after rendering) ----

    private static ParsedDocument RoJob() => Parse("remoteok", "remoteok-job-rendered.html",
        "https://remoteok.com/remote-jobs/remote-manager-of-solutions-architecture-semgrep-1138408");

    [Fact]
    public void Remoteok_job_extracts_fields_from_the_rendered_row()
    {
        var doc = RoJob();

        Assert.Equal("Semgrep", doc.Fields["company"]);
        Assert.Equal("Manager of Solutions Architecture", doc.Fields["role"]);
        Assert.Contains("United States", doc.Fields["location"]);
        Assert.Contains(doc.Blocks, b => b.Type == ContentBlockType.Heading && b.Level == 1);
    }

    [Fact]
    public void Remoteok_job_drops_site_navigation_and_filters()
    {
        var text = RoJob().PlainText;
        Assert.DoesNotContain("Join Remote OK", text);
        Assert.DoesNotContain("Hacker News mode", text);
        Assert.DoesNotContain("Highest paid", text);
    }

    [Theory]
    [InlineData("https://remoteok.com/remote-jobs/remote-it-manager-1mind-1137864", true)]
    [InlineData("https://remoteok.com/remote-dev-jobs", true)]
    [InlineData("https://remoteok.com/l/1136222", false)]                           // robots.txt: Disallow /l/
    [InlineData("https://remoteok.com/remote-dev-jobs?action=get_jobs", false)]     // robots.txt: Disallow ?action=get_jobs
    [InlineData("https://remoteok.com/@someone", false)]                            // profiles
    [InlineData("https://remoteok.com/post-a-job?ref=nav", false)]
    public void Remoteok_scope_respects_robots_disallows(string url, bool allowed) =>
        Assert.Equal(allowed, Site("remoteok").IsUrlAllowed(url));

    [Fact]
    public void Remoteok_is_crawled_with_a_browser_and_waits_for_a_rendered_row()
    {
        var site = Site("remoteok");
        Assert.Equal(FetchMode.Browser, site.FetchMode);
        Assert.Equal("tr.job:not(.placeholder)", site.WaitForSelector);   // placeholder rows exist before rendering
    }

    // ---- Relative times ("2 hours ago") must never reach the stored document, or every crawl would version every page ----

    [Theory]
    [InlineData("weworkremotely", "weworkremotely-job.html", "https://weworkremotely.com/remote-jobs/collibra-director-professional-services")]
    [InlineData("weworkremotely", "weworkremotely-listing.html", "https://weworkremotely.com/remote-jobs")]
    [InlineData("arbeitnow", "arbeitnow-job.html", "https://www.arbeitnow.com/jobs/companies/engagedmd/remote-accounting-manager-418922")]
    [InlineData("arbeitnow", "arbeitnow-listing.html", "https://www.arbeitnow.com/jobs/locations/remote?page=2")]
    [InlineData("remoteok", "remoteok-job-rendered.html", "https://remoteok.com/remote-jobs/remote-manager-of-solutions-architecture-semgrep-1138408")]
    public void Documents_contain_no_relative_times(string key, string fixture, string url)
    {
        var doc = Parse(key, fixture, url);
        var all = doc.PlainText + " " + string.Join(' ', doc.Fields.Values);

        Assert.DoesNotMatch(@"\b\d+\s*(minutes?|hours?|days?|weeks?|months?)\s+ago\b", all);
        Assert.DoesNotMatch(@"\bago\b", all);
    }

    [Fact]
    public void Arbeitnow_dates_are_absolute()
    {
        Assert.Contains("2026-12-03 13:40:16", AnJob().PlainText);
    }

    [Fact]
    public void The_default_catalog_holds_only_the_three_job_sites()
    {
        Assert.Equal(["arbeitnow", "remoteok", "weworkremotely"], Sites.Select(s => s.Key).Order().ToArray());
    }

    [Fact]
    public void Every_real_site_is_rate_limited_to_at_most_two_requests_per_second()
    {
        foreach (var key in new[] { "weworkremotely", "arbeitnow", "remoteok" })
        {
            Assert.InRange(Site(key).RequestsPerSecond, 0.1, 2);
        }
    }
}
