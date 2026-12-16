namespace Scraper.Domain.Graph;

/// <summary>
/// Typo-tolerant entity linking. Exact alias matching misses a misspelt name ("kubernets"); this finds the aliases a word or a short
/// run of words in the question is a few edits away from. Both inputs are in normalized form (see <see cref="EntityResolver.NormalizeText"/>).
/// </summary>
public static class AliasMatcher
{
    /// <summary>Aliases shorter than this are never fuzzy-matched: with so few letters one edit changes the word.</summary>
    public const int MinLength = 5;

    private const int MaxWords = 5;

    /// <summary>
    /// Node ids whose alias is within the allowed edit distance of some run of up to five consecutive words of the question
    /// (one edit for names up to 8 characters, two for longer ones; the first letter must agree), nearest first.
    /// </summary>
    public static IReadOnlyList<Guid> Match(string normalizedQuestion, IEnumerable<(Guid NodeId, string Normalized)> aliases)
    {
        var words = normalizedQuestion.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0)
        {
            return [];
        }

        var phrases = new HashSet<string>();
        for (var i = 0; i < words.Length; i++)
        {
            for (var n = 1; n <= MaxWords && i + n <= words.Length; n++)
            {
                var phrase = string.Join(' ', words.Skip(i).Take(n));
                if (phrase.Length >= MinLength)
                {
                    phrases.Add(phrase);
                }
            }
        }

        var best = new Dictionary<Guid, (int Distance, int Length)>();
        foreach (var (nodeId, alias) in aliases)
        {
            if (alias.Length < MinLength)
            {
                continue;
            }

            var allowed = alias.Length <= 8 ? 1 : 2;
            foreach (var phrase in phrases)
            {
                if (phrase[0] != alias[0] || Math.Abs(phrase.Length - alias.Length) > allowed)
                {
                    continue;
                }

                var d = Distance(phrase, alias, allowed);
                if (d <= allowed && (!best.TryGetValue(nodeId, out var cur) || d < cur.Distance))
                {
                    best[nodeId] = (d, alias.Length);
                }
            }
        }

        return best.OrderBy(b => b.Value.Distance).ThenByDescending(b => b.Value.Length).Select(b => b.Key).ToList();
    }

    /// <summary>Levenshtein distance, giving up (returning limit + 1) once it must exceed <paramref name="limit"/>.</summary>
    public static int Distance(string a, string b, int limit)
    {
        var prev = new int[b.Length + 1];
        var cur = new int[b.Length + 1];
        for (var j = 0; j <= b.Length; j++)
        {
            prev[j] = j;
        }

        for (var i = 1; i <= a.Length; i++)
        {
            cur[0] = i;
            var rowMin = cur[0];
            for (var j = 1; j <= b.Length; j++)
            {
                var cost = a[i - 1] == b[j - 1] ? 0 : 1;
                cur[j] = Math.Min(Math.Min(prev[j] + 1, cur[j - 1] + 1), prev[j - 1] + cost);
                rowMin = Math.Min(rowMin, cur[j]);
            }

            if (rowMin > limit)
            {
                return limit + 1;
            }

            (prev, cur) = (cur, prev);
        }

        return prev[b.Length];
    }
}
