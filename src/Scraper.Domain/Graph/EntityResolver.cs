using System.Text;

namespace Scraper.Domain.Graph;

/// <param name="Key">Identity key: two mentions with the same type and key are the same node.</param>
/// <param name="Display">The canonical display name (the first spelling seen wins in storage).</param>
/// <param name="Rule">Why the mention maps to its key when that is more than a plain match: exact, suffix, alias or accent.</param>
public sealed record ResolvedEntity(string Type, string Key, string Display, string Rule);

/// <summary>
/// Decides which mentions are the same entity. Pure and deterministic, so every merge can be explained by a named rule and
/// checked by hand. Deliberately no fuzzy or embedding similarity: wrong merges are worse than missed ones for this graph.
/// </summary>
public static class EntityResolver
{
    public const string RuleExact = "exact";
    public const string RuleSuffix = "suffix";
    public const string RuleAlias = "alias";
    public const string RuleAccent = "accent";

    private static readonly string[] CompanySuffixes =
    [
        "inc", "incorporated", "llc", "ltd", "limited", "gmbh", "ag", "se", "sa", "bv", "corp", "corporation", "co", "plc", "kg", "ug", "oy", "ab"
    ];

    private static readonly Dictionary<string, string> SkillAliases = new(StringComparer.Ordinal)
    {
        ["js"] = "javascript",
        ["javascript es6"] = "javascript",
        ["ts"] = "typescript",
        ["golang"] = "go",
        ["k8s"] = "kubernetes",
        ["postgres"] = "postgresql",
        ["node"] = "node js",
        ["nodejs"] = "node js",
        ["react js"] = "react",
        ["reactjs"] = "react",
        ["py"] = "python",
        ["c sharp"] = "c#",
        ["dotnet"] = "net",
        ["aws cloud"] = "aws",
        ["amazon web services"] = "aws",
        ["gcp"] = "google cloud",
        ["google cloud platform"] = "google cloud",
        ["ml"] = "machine learning",
        ["ci cd"] = "cicd"
    };

    private static readonly Dictionary<string, string> LocationAliases = new(StringComparer.Ordinal)
    {
        ["usa"] = "united states",
        ["us"] = "united states",
        ["u s"] = "united states",
        ["united states of america"] = "united states",
        ["uk"] = "united kingdom",
        ["u k"] = "united kingdom",
        ["munchen"] = "munich",
        ["koln"] = "cologne",
        ["nuremberg"] = "nurnberg",
        ["deutschland"] = "germany",
        ["worldwide"] = "anywhere",
        ["anywhere in the world"] = "anywhere",
        ["remote"] = "anywhere"
    };

    private static readonly Dictionary<string, string> SeniorityAliases = new(StringComparer.Ordinal)
    {
        ["sr"] = "senior",
        ["jr"] = "junior",
        ["entry level"] = "junior",
        ["entry"] = "junior",
        ["mid level"] = "mid",
        ["middle"] = "mid",
        ["intermediate"] = "mid",
        ["staff"] = "lead",
        ["principal"] = "lead",
        ["team lead"] = "lead"
    };

    public const string RuleLlm = "llm";

    /// <summary>
    /// Cheap, conservative pre-filter for the last-resort model check: two different keys of one type are candidates only when
    /// the words of one are a strict subset of the words of the other ("stripe" / "stripe payments"). Never decides a merge.
    /// </summary>
    public static bool IsMergeCandidate(string keyA, string keyB)
    {
        var a = keyA.Split(' ', StringSplitOptions.RemoveEmptyEntries).ToHashSet(StringComparer.Ordinal);
        var b = keyB.Split(' ', StringSplitOptions.RemoveEmptyEntries).ToHashSet(StringComparer.Ordinal);
        if (a.Count == 0 || b.Count == 0 || a.SetEquals(b))
        {
            return false;
        }

        var (small, large) = a.Count <= b.Count ? (a, b) : (b, a);
        return small.IsProperSubsetOf(large) && small.Any(w => w.Length >= 4);
    }

    public static ResolvedEntity Resolve(string type, string name)
    {
        var display = Collapse(name);
        var stripped = StripAccents(display);
        var accentChanged = !string.Equals(stripped, display, StringComparison.Ordinal);
        var norm = Normalize(stripped);

        switch (type)
        {
            case NodeTypes.Company:
                var core = StripSuffixes(norm);
                if (core.Length > 0 && core != norm)
                {
                    return new ResolvedEntity(type, core, display, RuleSuffix);
                }

                return new ResolvedEntity(type, norm, display, accentChanged ? RuleAccent : RuleExact);
            case NodeTypes.Skill when SkillAliases.TryGetValue(norm, out var skill):
                return new ResolvedEntity(type, skill, display, RuleAlias);
            case NodeTypes.Seniority when SeniorityAliases.TryGetValue(norm, out var level):
                return new ResolvedEntity(type, level, display, RuleAlias);
            case NodeTypes.Location when LocationAliases.TryGetValue(norm, out var place):
                return new ResolvedEntity(type, place, display, RuleAlias);
            default:
                return new ResolvedEntity(type, norm, display, accentChanged ? RuleAccent : RuleExact);
        }
    }

    /// <summary>Lower-case text with punctuation turned into single spaces ("C++" keeps its pluses and "C#" its hash).</summary>
    public static string Normalize(string text)
    {
        var sb = new StringBuilder(text.Length);
        var space = true;
        foreach (var c in text.ToLowerInvariant())
        {
            if (char.IsLetterOrDigit(c) || c is '+' or '#')
            {
                sb.Append(c);
                space = false;
            }
            else if (!space)
            {
                sb.Append(' ');
                space = true;
            }
        }

        return sb.ToString().Trim();
    }

    /// <summary>Normalizes free text (a question) the same way names are normalized, so containment checks line up.</summary>
    public static string NormalizeText(string text) => Normalize(StripAccents(text));

    // A table, not string.Normalize: the images run with invariant globalization, where Unicode decomposition is not available.
    private static readonly Dictionary<char, string> AccentMap = BuildAccentMap(
        ("àáâãäåāăą", "a"), ("çćč", "c"), ("ďđ", "d"), ("èéêëēėęě", "e"), ("ğ", "g"), ("ìíîïīįı", "i"), ("ł", "l"), ("ñńň", "n"),
        ("òóôõöøōő", "o"), ("ŕř", "r"), ("śšşș", "s"), ("ťţț", "t"), ("ùúûüūůűų", "u"), ("ýÿ", "y"), ("źżž", "z"), ("ß", "ss"));

    private static Dictionary<char, string> BuildAccentMap(params (string From, string To)[] groups)
    {
        var map = new Dictionary<char, string>();
        foreach (var (from, to) in groups)
        {
            foreach (var c in from)
            {
                map[c] = to;
                var upper = char.ToUpperInvariant(c);
                if (upper != c)
                {
                    map[upper] = to.ToUpperInvariant();
                }
            }
        }

        return map;
    }

    public static string StripAccents(string text)
    {
        var sb = new StringBuilder(text.Length);
        foreach (var c in text)
        {
            sb.Append(AccentMap.TryGetValue(c, out var plain) ? plain : c.ToString());
        }

        return sb.ToString();
    }

    private static string StripSuffixes(string norm)
    {
        var words = norm.Split(' ', StringSplitOptions.RemoveEmptyEntries).ToList();
        while (words.Count > 1 && CompanySuffixes.Contains(words[^1], StringComparer.Ordinal))
        {
            words.RemoveAt(words.Count - 1);
        }

        return string.Join(' ', words);
    }

    private static string Collapse(string text) => string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
}
