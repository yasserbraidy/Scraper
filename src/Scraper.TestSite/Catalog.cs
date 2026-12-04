using System.Text;

namespace Scraper.TestSite;

/// <summary>One job posting of the generated catalog. Immutable: a mutation replaces the record.</summary>
public sealed record Job(
    int Id,
    string Slug,
    string Title,
    string Company,
    string Category,
    string Reference,
    string Location,
    int Openings,
    decimal Salary,
    double Rating,
    string JobType,
    IReadOnlyList<string> Description,
    IReadOnlyList<string> Skills,
    int Revision,
    DateTimeOffset Modified)
{
    public string ETag => $"\"{Slug}-r{Revision}\"";
    public string CompanySlug => Text.Slugify(Company);
    public string CategorySlug => Text.Slugify(Category);
}

/// <summary>An immutable snapshot of one site's jobs. Replaced atomically on mutate/remove/reset.</summary>
public sealed class SiteData
{
    public SiteData(Job[] jobs, HashSet<string> removed, int round)
    {
        Jobs = jobs;
        Removed = removed;
        Round = round;
        BySlug = jobs.ToDictionary(j => j.Slug, StringComparer.Ordinal);
        Live = jobs.Where(j => !removed.Contains(j.Slug)).ToArray();
    }

    public Job[] Jobs { get; }
    public Job[] Live { get; }
    public HashSet<string> Removed { get; }
    public Dictionary<string, Job> BySlug { get; }
    public int Round { get; }

    public Job? Find(string slug) => BySlug.TryGetValue(slug, out var j) && !Removed.Contains(slug) ? j : null;
}

public static class Text
{
    public static string Slugify(string s)
    {
        var sb = new StringBuilder();
        foreach (var c in s.ToLowerInvariant())
        {
            if (char.IsAsciiLetterOrDigit(c)) sb.Append(c);
            else if (sb.Length > 0 && sb[^1] != '-') sb.Append('-');
        }
        return sb.ToString().Trim('-');
    }
}

/// <summary>Deterministic fake job postings for sites a, b and c, with mutation support for re-crawl demos.</summary>
public static class CatalogStore
{
    public static readonly DateTimeOffset BaseModified = new(2025, 1, 15, 0, 0, 0, TimeSpan.Zero);
    private static readonly object Gate = new();
    private static readonly Dictionary<char, SiteData> Sites = new();

    private static readonly string[] Levels = ["Junior", "Mid-level", "Senior", "Staff", "Lead", "Principal"];

    private static readonly string[] Roles =
    [
        "Backend Engineer", "Frontend Engineer", "Platform Engineer", "Data Analyst", "Data Engineer", "Product Designer",
        "Product Manager", "Support Specialist", "Account Executive", "Marketing Manager", "DevOps Engineer", "QA Engineer",
        "Security Engineer", "Mobile Developer", "Technical Writer", "Operations Manager", "Recruiter", "Solutions Architect",
        "Site Reliability Engineer", "Content Strategist"
    ];

    private static readonly string[] Teams =
    [
        "Payments", "Growth", "Core Platform", "Search", "Onboarding", "Analytics", "Infrastructure", "Mobile",
        "Enterprise", "Community", "Billing", "Developer Tools"
    ];

    private static readonly string[] CompanyPrefixes =
    [
        "Northwind", "Bluepeak", "Lumen", "Quartz", "Harbor", "Fernhill", "Ironleaf", "Cobalt", "Willow", "Summit",
        "Aurora", "Pinecrest", "Redwood", "Silverline", "Brightwave", "Oakridge", "Stonebridge", "Clearpath", "Evergreen", "Maple"
    ];

    private static readonly string[] CompanySuffixes =
    [
        "Labs", "Systems", "Works", "Group", "Digital", "Cloud", "Studio", "Analytics",
        "Networks", "Software", "Dynamics", "Technologies", "Partners", "Holdings", "Robotics", "Health"
    ];

    public static readonly string[] Categories =
        ["Engineering", "Design", "Product", "Data", "Marketing", "Sales", "Customer Support", "Operations"];

    private static readonly string[] Locations =
        ["Remote (Worldwide)", "Remote (Europe)", "Remote (US)", "Remote (MENA)", "Remote (Asia)", "Remote (Americas)"];

    private static readonly string[] JobTypes = ["Full-Time", "Part-Time", "Contract"];

    private static readonly string[] SkillPool =
    [
        "Written communication", "Async collaboration", "Ownership", "Mentoring", "Stakeholder management", "Problem solving",
        "SQL", "TypeScript", "Distributed systems", "Customer empathy", "Experimentation", "Project planning", "APIs", "Documentation"
    ];

    private static readonly string[] Openers =
    [
        "We are a fully remote team", "Join a small, fast-moving group", "You will work across time zones",
        "This role reports to the head of the department", "Our product serves thousands of customers",
        "We hire for impact, not hours", "As an early member of the team"
    ];

    private static readonly string[] Middles =
    [
        "you will own projects end to end, from the first idea to the release",
        "you will partner with colleagues in four countries to ship every week",
        "you will turn customer feedback into clear priorities for the quarter",
        "you will improve the tools and processes that the whole company relies on",
        "you will write down decisions so that everyone can follow them asynchronously",
        "you will help us grow responsibly while keeping quality high"
    ];

    private static readonly string[] Closers =
    [
        "We offer flexible hours and a yearly learning budget.", "Applicants from every background are welcome.",
        "The interview process has three short, practical steps.", "We review every application within a week.",
        "You will have a dedicated onboarding buddy.", "Equipment and a home-office allowance are included."
    ];

    public static SiteData Get(char site)
    {
        lock (Gate)
        {
            if (!Sites.TryGetValue(site, out var data))
            {
                data = new SiteData(Generate(site), new HashSet<string>(), 0);
                Sites[site] = data;
            }

            return data;
        }
    }

    public static void Reset()
    {
        lock (Gate)
        {
            Sites.Clear();
        }
    }

    /// <summary>Deterministically edits <paramref name="count"/> jobs: new salary, extended description, new ETag/Last-Modified.</summary>
    public static int Mutate(char site, int count)
    {
        lock (Gate)
        {
            var data = Get(site);
            var round = data.Round + 1;
            var jobs = (Job[])data.Jobs.Clone();
            var changed = 0;
            for (var i = 0; i < count && i < jobs.Length; i++)
            {
                var idx = (round * 37 + i * 11) % jobs.Length;
                var j = jobs[idx];
                var now = DateTimeOffset.UtcNow;
                now = new DateTimeOffset(now.Year, now.Month, now.Day, now.Hour, now.Minute, now.Second, TimeSpan.Zero);
                if (now <= j.Modified) now = j.Modified.AddSeconds(1);
                var description = j.Description.Append($"Update {round}: the salary range was raised and a new benefits section was added.").ToArray();
                jobs[idx] = j with { Salary = j.Salary + 2500m, Description = description, Revision = j.Revision + 1, Modified = now };
                changed++;
            }

            Sites[site] = new SiteData(jobs, data.Removed, round);
            return changed;
        }
    }

    public static bool Remove(char site, string slug)
    {
        lock (Gate)
        {
            var data = Get(site);
            if (!data.BySlug.ContainsKey(slug)) return false;
            var removed = new HashSet<string>(data.Removed) { slug };
            Sites[site] = new SiteData(data.Jobs, removed, data.Round);
            return true;
        }
    }

    private static Job[] Generate(char site)
    {
        // Shared core (first 60): same title/company/category/reference on all three sites so Phase 2 can join across sites.
        var sharedRng = new Random(7);
        var usedTitles = new HashSet<string>();
        var shared = new List<(string Title, string Company, string Category, string Reference, int Id)>();
        for (var i = 0; i < 60; i++)
        {
            shared.Add((UniqueTitle(sharedRng, usedTitles), Company(sharedRng, 30), Categories[sharedRng.Next(Categories.Length)], Reference(sharedRng), 1 + i));
        }

        var rng = new Random(1000 + site);
        var (own, idBase, companyPool) = site switch
        {
            'a' => (90, 100, 60),
            'b' => (90, 200, 60),
            _ => (640, 1000, 300)
        };

        var jobs = new List<Job>();
        foreach (var s in shared)
        {
            jobs.Add(Make(rng, s.Id, s.Title, s.Company, s.Category, s.Reference));
        }

        for (var i = 0; i < own; i++)
        {
            jobs.Add(Make(rng, idBase + i, UniqueTitle(rng, usedTitles), Company(rng, companyPool), Categories[rng.Next(Categories.Length)], Reference(rng)));
        }

        return jobs.ToArray();
    }

    private static Job Make(Random rng, int id, string title, string company, string category, string reference)
    {
        var paragraphs = new List<string>();
        for (var p = 0; p < 3; p++)
        {
            paragraphs.Add($"{Pick(rng, Openers)}, and {Pick(rng, Middles)}. {Pick(rng, Closers)}");
        }

        var skills = SkillPool.OrderBy(_ => rng.Next()).Take(3).ToArray();
        return new Job(
            id,
            $"{Text.Slugify(title)}-{id}",
            title,
            company,
            category,
            reference,
            Pick(rng, Locations),
            1 + rng.Next(5),
            40_000m + rng.Next(0, 240) * 500m,
            Math.Round(3.0 + rng.NextDouble() * 2.0, 1),
            Pick(rng, JobTypes),
            paragraphs,
            skills,
            0,
            BaseModified);
    }

    private static string Pick(Random rng, string[] pool) => pool[rng.Next(pool.Length)];

    private static string Company(Random rng, int poolSize)
    {
        var i = rng.Next(poolSize);
        return $"{CompanyPrefixes[i % CompanyPrefixes.Length]} {CompanySuffixes[i / CompanyPrefixes.Length % CompanySuffixes.Length]}";
    }

    private static string UniqueTitle(Random rng, HashSet<string> used)
    {
        while (true)
        {
            var title = $"{Pick(rng, Levels)} {Pick(rng, Roles)}, {Pick(rng, Teams)}";
            if (used.Add(title)) return title;
        }
    }

    private static string Reference(Random rng) => "JOB-" + string.Concat(Enumerable.Range(0, 8).Select(_ => rng.Next(10)));
}
