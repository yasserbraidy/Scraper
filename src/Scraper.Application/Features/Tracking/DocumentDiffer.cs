using Scraper.Domain.Documents;

namespace Scraper.Application.Features.Tracking;

/// <summary>
/// Block-level diff between two versions of a document: a longest-common-subsequence over (block type, text), plus the
/// site-specific fields that differ. Pure and deterministic, so it is unit-tested without a database.
/// </summary>
public static class DocumentDiffer
{
    private const int MaxBlocks = 1500;

    public static (IReadOnlyList<BlockDiffDto> Blocks, int Added, int Removed) DiffBlocks(
        IReadOnlyList<ContentBlock> before, IReadOnlyList<ContentBlock> after)
    {
        var a = before.Take(MaxBlocks).Select(Key).ToArray();
        var b = after.Take(MaxBlocks).Select(Key).ToArray();

        var lcs = new int[a.Length + 1, b.Length + 1];
        for (var i = a.Length - 1; i >= 0; i--)
        {
            for (var j = b.Length - 1; j >= 0; j--)
            {
                lcs[i, j] = a[i] == b[j] ? lcs[i + 1, j + 1] + 1 : Math.Max(lcs[i + 1, j], lcs[i, j + 1]);
            }
        }

        var result = new List<BlockDiffDto>();
        int added = 0, removed = 0, x = 0, y = 0;
        while (x < a.Length && y < b.Length)
        {
            if (a[x] == b[y])
            {
                result.Add(ToDto(DiffKind.Same, before[x]));
                x++;
                y++;
            }
            else if (lcs[x + 1, y] >= lcs[x, y + 1])
            {
                result.Add(ToDto(DiffKind.Removed, before[x++]));
                removed++;
            }
            else
            {
                result.Add(ToDto(DiffKind.Added, after[y++]));
                added++;
            }
        }

        for (; x < a.Length; x++, removed++)
        {
            result.Add(ToDto(DiffKind.Removed, before[x]));
        }

        for (; y < b.Length; y++, added++)
        {
            result.Add(ToDto(DiffKind.Added, after[y]));
        }

        return (result, added, removed);
    }

    public static IReadOnlyList<FieldDiffDto> DiffFields(
        IReadOnlyDictionary<string, string> before, IReadOnlyDictionary<string, string> after) =>
        before.Keys.Union(after.Keys).Order(StringComparer.Ordinal)
            .Select(k => new FieldDiffDto(k, before.GetValueOrDefault(k), after.GetValueOrDefault(k)))
            .Where(f => !string.Equals(f.Before, f.After, StringComparison.Ordinal))
            .ToList();

    private static string Key(ContentBlock b) => $"{b.Type}:{b.ToPlainText()}";

    private static BlockDiffDto ToDto(DiffKind kind, ContentBlock b) => new(kind, b.Type.ToString(), b.ToPlainText());
}
