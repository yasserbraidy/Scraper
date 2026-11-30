using System.Text;

namespace Scraper.TestSite;

/// <summary>One book of the generated catalog. Immutable: a mutation replaces the record.</summary>
public sealed record Book(
    int Id,
    string Slug,
    string Title,
    string Author,
    string Genre,
    string Isbn,
    string Publisher,
    int Pages,
    decimal Price,
    double Rating,
    string Format,
    IReadOnlyList<string> Description,
    IReadOnlyList<string> Themes,
    int Revision,
    DateTimeOffset Modified)
{
    public string ETag => $"\"{Slug}-r{Revision}\"";
    public string AuthorSlug => Text.Slugify(Author);
    public string GenreSlug => Text.Slugify(Genre);
}

/// <summary>An immutable snapshot of one site's books. Replaced atomically on mutate/remove/reset.</summary>
public sealed class SiteData
{
    public SiteData(Book[] books, HashSet<string> removed, int round)
    {
        Books = books;
        Removed = removed;
        Round = round;
        BySlug = books.ToDictionary(b => b.Slug, StringComparer.Ordinal);
        Live = books.Where(b => !removed.Contains(b.Slug)).ToArray();
    }

    public Book[] Books { get; }
    public Book[] Live { get; }
    public HashSet<string> Removed { get; }
    public Dictionary<string, Book> BySlug { get; }
    public int Round { get; }

    public Book? Find(string slug) => BySlug.TryGetValue(slug, out var b) && !Removed.Contains(slug) ? b : null;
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

/// <summary>Deterministic catalog for sites a, b and c, with mutation support for re-crawl demos.</summary>
public static class CatalogStore
{
    public static readonly DateTimeOffset BaseModified = new(2025, 1, 15, 0, 0, 0, TimeSpan.Zero);
    private static readonly object Gate = new();
    private static readonly Dictionary<char, SiteData> Sites = new();

    private static readonly string[] Adjectives =
    [
        "Silent", "Crimson", "Forgotten", "Hidden", "Golden", "Broken", "Midnight", "Distant", "Burning", "Hollow",
        "Wandering", "Frozen", "Secret", "Lonely", "Ancient", "Restless", "Scarlet", "Gentle", "Wild", "Endless",
        "Silver", "Shattered", "Quiet", "Emerald", "Last", "First", "Bitter", "Luminous", "Fading", "Northern",
        "Velvet", "Iron", "Paper", "Glass", "Winter", "Summer", "Autumn", "Electric", "Painted", "Sleeping"
    ];

    private static readonly string[] Nouns =
    [
        "Garden", "River", "Kingdom", "Letter", "Harbor", "Mirror", "Orchard", "Compass", "Lantern", "Archive",
        "Cathedral", "Voyage", "Library", "Mountain", "Island", "Clockwork", "Symphony", "Witness", "Horizon", "Tide",
        "Citadel", "Meridian", "Almanac", "Labyrinth", "Rhapsody", "Cartographer", "Lighthouse", "Orchestra", "Province", "Empire",
        "Bridge", "Station", "Forest", "Desert", "Atlas", "Prophecy", "Inheritance", "Silence", "Echo", "Season"
    ];

    private static readonly string[] FirstNames =
    [
        "Amelia", "Jonas", "Priya", "Marcus", "Elena", "Tobias", "Noor", "Henrik", "Isabel", "Kofi",
        "Leila", "Oscar", "Mina", "Rafael", "Sasha", "Thea", "Viktor", "Wen", "Yara", "Zane"
    ];

    private static readonly string[] LastNames =
    [
        "Hartley", "Okafor", "Lindqvist", "Moreau", "Castellano", "Whitfield", "Nakamura", "Abernathy", "Vasquez", "Brandt",
        "Fairweather", "Ostrowski", "Delacroix", "Kimura", "Penhallow", "Rahman"
    ];

    public static readonly string[] Genres =
        ["Fantasy", "Science Fiction", "Mystery", "Romance", "History", "Biography", "Science", "Poetry"];

    private static readonly string[] Publishers =
        ["Harbor Lane Press", "Northgate Books", "Quill & Compass", "Lumen House", "Fernhill Editions", "Blue Door Publishing"];

    private static readonly string[] Formats = ["Hardcover", "Paperback", "Ebook"];

    private static readonly string[] ThemePool =
    [
        "Memory and loss", "Coming of age", "Power and corruption", "Friendship", "Exile and belonging", "Nature and the city",
        "Identity", "Family secrets", "War and peace", "Science and ethics", "Love across borders", "Justice", "Ambition", "Faith and doubt"
    ];

    private static readonly string[] Openers =
    [
        "Set against a changing world", "Told in spare, luminous prose", "Spanning three generations", "Written during a long winter",
        "Blending history with invention", "Following an unlikely pair", "Drawing on years of research"
    ];

    private static readonly string[] Middles =
    [
        "the story follows a family who must decide what to keep and what to leave behind",
        "the narrator pieces together a puzzle that has waited decades for an answer",
        "the characters confront the choices that shaped their small town",
        "an archivist discovers letters that rewrite a local legend",
        "a cartographer maps a country that no longer exists on any map",
        "two rivals discover how much they depend on one another"
    ];

    private static readonly string[] Closers =
    [
        "Critics praised its patient structure and quiet humour.", "Readers return to it for the final chapter alone.",
        "It has been translated into more than twenty languages.", "A book club favourite for nearly a decade.",
        "The author's most personal work to date.", "An accessible entry point for new readers of the genre."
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

    /// <summary>Deterministically edits <paramref name="count"/> books: new price, extended description, new ETag/Last-Modified.</summary>
    public static int Mutate(char site, int count)
    {
        lock (Gate)
        {
            var data = Get(site);
            var round = data.Round + 1;
            var books = (Book[])data.Books.Clone();
            var changed = 0;
            for (var i = 0; i < count && i < books.Length; i++)
            {
                var idx = (round * 37 + i * 11) % books.Length;
                var b = books[idx];
                var now = DateTimeOffset.UtcNow;
                now = new DateTimeOffset(now.Year, now.Month, now.Day, now.Hour, now.Minute, now.Second, TimeSpan.Zero);
                if (now <= b.Modified) now = b.Modified.AddSeconds(1);
                var description = b.Description.Append($"Revised edition note {round}: updated introduction and a new afterword.").ToArray();
                books[idx] = b with { Price = b.Price + 1.50m, Description = description, Revision = b.Revision + 1, Modified = now };
                changed++;
            }

            Sites[site] = new SiteData(books, data.Removed, round);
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
            Sites[site] = new SiteData(data.Books, removed, data.Round);
            return true;
        }
    }

    private static Book[] Generate(char site)
    {
        // Shared core (first 60): same title/author/genre/ISBN on all three sites so Phase 2 can join across sites.
        var sharedRng = new Random(7);
        var usedTitles = new HashSet<string>();
        var shared = new List<(string Title, string Author, string Genre, string Isbn, int Id)>();
        for (var i = 0; i < 60; i++)
        {
            shared.Add((UniqueTitle(sharedRng, usedTitles), Author(sharedRng, 30), Genres[sharedRng.Next(Genres.Length)], Isbn(sharedRng), 1 + i));
        }

        var rng = new Random(1000 + site);
        var (own, idBase, authorPool) = site switch
        {
            'a' => (90, 100, 60),
            'b' => (90, 200, 60),
            _ => (640, 1000, 300)
        };

        var books = new List<Book>();
        foreach (var s in shared)
        {
            books.Add(Make(rng, s.Id, s.Title, s.Author, s.Genre, s.Isbn));
        }

        for (var i = 0; i < own; i++)
        {
            books.Add(Make(rng, idBase + i, UniqueTitle(rng, usedTitles), Author(rng, authorPool), Genres[rng.Next(Genres.Length)], Isbn(rng)));
        }

        return books.ToArray();
    }

    private static Book Make(Random rng, int id, string title, string author, string genre, string isbn)
    {
        var paragraphs = new List<string>();
        for (var p = 0; p < 3; p++)
        {
            paragraphs.Add($"{Pick(rng, Openers)}, {Pick(rng, Middles)}. {Pick(rng, Closers)}");
        }

        var themes = ThemePool.OrderBy(_ => rng.Next()).Take(3).ToArray();
        return new Book(
            id,
            $"{Text.Slugify(title)}-{id}",
            title,
            author,
            genre,
            isbn,
            Pick(rng, Publishers),
            120 + rng.Next(60) * 8,
            Math.Round(6m + (decimal)rng.NextDouble() * 34m, 2),
            Math.Round(3.0 + rng.NextDouble() * 2.0, 1),
            Pick(rng, Formats),
            paragraphs,
            themes,
            0,
            BaseModified);
    }

    private static string Pick(Random rng, string[] pool) => pool[rng.Next(pool.Length)];

    private static string Author(Random rng, int poolSize)
    {
        var i = rng.Next(poolSize);
        return $"{FirstNames[i % FirstNames.Length]} {LastNames[i / FirstNames.Length % LastNames.Length]}";
    }

    private static string UniqueTitle(Random rng, HashSet<string> used)
    {
        while (true)
        {
            var a = Pick(rng, Adjectives);
            var n = Pick(rng, Nouns);
            var title = rng.Next(3) switch
            {
                0 => $"The {a} {n}",
                1 => $"The {n} of {Pick(rng, Nouns)}",
                _ => $"{a} {n}s"
            };
            if (used.Add(title)) return title;
        }
    }

    private static string Isbn(Random rng)
    {
        var digits = "978" + string.Concat(Enumerable.Range(0, 9).Select(_ => rng.Next(10)));
        var sum = digits.Select((c, i) => (c - '0') * (i % 2 == 0 ? 1 : 3)).Sum();
        return digits + (10 - sum % 10) % 10;
    }
}
