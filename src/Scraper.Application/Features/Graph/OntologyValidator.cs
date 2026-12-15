using System.Text.Json;
using Scraper.Domain.Graph;

namespace Scraper.Application.Features.Graph;

/// <summary>A node the model proposed (type and name as written; resolved to a key later).</summary>
public sealed record ProposedNode(string Type, string Name);

public sealed record ValidatedEdge(ProposedNode Source, ProposedNode Target, string EdgeType, string PropertiesJson, string Span);

public sealed record Rejection(string Reason, string Detail);

public sealed record ValidatedGraph(IReadOnlyList<ValidatedEdge> Edges, IReadOnlyList<Rejection> Rejections);

/// <summary>
/// Checks the model's JSON against the ontology before anything is stored. Rejected: unknown node or edge types, an edge type
/// between the wrong endpoint types, a Job proposed by the model (Jobs are pages, identified by URL), an edge whose span is
/// not a verbatim part of the chunk, a node with no usable name. Invalid output is rejected and reported, never stored.
/// </summary>
public static class OntologyValidator
{
    public const string PageRef = "PAGE";
    private const int MaxNameLength = 100;

    public static ValidatedGraph Validate(string modelJson, ProposedNode page, string chunkText)
    {
        var rejections = new List<Rejection>();
        var edges = new List<ValidatedEdge>();

        JsonDocument doc;
        try
        {
            doc = JsonDocument.Parse(StripFence(modelJson));
        }
        catch (JsonException ex)
        {
            return new ValidatedGraph([], [new Rejection("invalid_json", ex.Message)]);
        }

        using (doc)
        {
            var root = doc.RootElement;
            var nodes = new Dictionary<string, ProposedNode>(StringComparer.Ordinal) { [PageRef] = page };
            if (root.ValueKind == JsonValueKind.Object && root.TryGetProperty("nodes", out var nodeList) && nodeList.ValueKind == JsonValueKind.Array)
            {
                foreach (var n in nodeList.EnumerateArray())
                {
                    var key = Str(n, "ref");
                    var type = Str(n, "type");
                    var name = Str(n, "name");
                    if (key.Length == 0 || key == PageRef)
                    {
                        rejections.Add(new Rejection("bad_ref", key));
                    }
                    else if (!Ontology.IsNodeType(type) || type == NodeTypes.Job)
                    {
                        rejections.Add(new Rejection("unknown_node_type", $"{key}: {type}"));
                    }
                    else if (name.Length is 0 or > MaxNameLength)
                    {
                        rejections.Add(new Rejection("bad_node_name", $"{key}: '{name}'"));
                    }
                    else
                    {
                        nodes[key] = new ProposedNode(type, name);
                    }
                }
            }

            if (root.ValueKind == JsonValueKind.Object && root.TryGetProperty("edges", out var edgeList) && edgeList.ValueKind == JsonValueKind.Array)
            {
                var normalizedChunk = Squash(chunkText);
                foreach (var e in edgeList.EnumerateArray())
                {
                    var type = Str(e, "type");
                    var source = Str(e, "source");
                    var target = Str(e, "target");
                    var span = Str(e, "span");
                    var label = $"{source} -{type}-> {target}";

                    if (type == EdgeTypes.LinksTo)
                    {
                        rejections.Add(new Rejection("link_edges_are_not_model_output", label));
                    }
                    else if (!Ontology.IsEdgeType(type))
                    {
                        rejections.Add(new Rejection("unknown_edge_type", label));
                    }
                    else if (!nodes.TryGetValue(source, out var s) || !nodes.TryGetValue(target, out var t))
                    {
                        rejections.Add(new Rejection("unknown_node_ref", label));
                    }
                    else if (!Ontology.IsAllowed(type, s.Type, t.Type))
                    {
                        rejections.Add(new Rejection("endpoint_types_not_allowed", $"{label} ({s.Type} -> {t.Type})"));
                    }
                    else if (page.Type == NodeTypes.Company && !(source == PageRef && Ontology.IsAllowedOnCompanyPage(type, s.Type, t.Type)))
                    {
                        // A company profile page yields one thing only: its headquarters. No job counts, no other edge.
                        rejections.Add(new Rejection("company_page_edge_not_allowed", label));
                    }
                    else if (page.Type == NodeTypes.Job && type == EdgeTypes.LocatedIn && s.Type == NodeTypes.Company)
                    {
                        rejections.Add(new Rejection("company_location_only_on_company_pages", label));
                    }
                    else if (t.Type == NodeTypes.Seniority && !Ontology.IsSeniorityLevel(t.Name))
                    {
                        rejections.Add(new Rejection("seniority_not_in_vocabulary", $"{label} ('{t.Name}')"));
                    }
                    else if (span.Length < 3 || !normalizedChunk.Contains(Squash(span), StringComparison.Ordinal))
                    {
                        rejections.Add(new Rejection("span_not_in_chunk", label));
                    }
                    else if (type == EdgeTypes.HasSalary && SalaryProblem(e, span) is { } problem)
                    {
                        rejections.Add(new Rejection(problem, label));
                    }
                    else
                    {
                        edges.Add(new ValidatedEdge(s, t, type, Properties(type, e), span.Trim()));
                    }
                }
            }
        }

        return new ValidatedGraph(edges, rejections);
    }

    private static string Properties(string edgeType, JsonElement edge)
    {
        var props = new SortedDictionary<string, object>(StringComparer.Ordinal);
        if (edge.TryGetProperty("props", out var p) && p.ValueKind == JsonValueKind.Object)
        {
            foreach (var name in Ontology.PropertyNames(edgeType))
            {
                if (!p.TryGetProperty(name, out var v))
                {
                    continue;
                }

                switch (name)
                {
                    case "kind" when v.ValueKind == JsonValueKind.String && v.GetString() is "required" or "nice_to_have":
                        props[name] = v.GetString()!;
                        break;
                    case "remote" when v.ValueKind is JsonValueKind.True or JsonValueKind.False:
                        props[name] = v.GetBoolean();
                        break;
                    case "min" or "max" when v.ValueKind == JsonValueKind.Number && v.TryGetDecimal(out var amount):
                        props[name] = amount;
                        break;
                    case "currency" when v.ValueKind == JsonValueKind.String && IsCurrency(v.GetString()):
                        props[name] = v.GetString()!.ToUpperInvariant();
                        break;
                    case "period" when v.ValueKind == JsonValueKind.String && Ontology.SalaryPeriods.Contains(v.GetString() ?? string.Empty):
                        props[name] = v.GetString()!;
                        break;
                }
            }
        }

        return JsonSerializer.Serialize(props);
    }

    private const decimal MaxSalary = 10_000_000m;

    private static bool IsCurrency(string? code) => code is { Length: 3 } && code.All(char.IsAsciiLetter);

    private static decimal? Amount(JsonElement edge, string name) =>
        edge.TryGetProperty("props", out var p) && p.ValueKind == JsonValueKind.Object && p.TryGetProperty(name, out var v)
        && v.ValueKind == JsonValueKind.Number && v.TryGetDecimal(out var d) ? d : null;

    /// <summary>
    /// A salary is accepted only with a quote that shows it: at least one amount, in range, min not above max, and every amount's
    /// digits must occur in the quote (separators and currency signs ignored; "200k" shows 200000). Null when fine, else the rejection reason.
    /// </summary>
    private static string? SalaryProblem(JsonElement edge, string span)
    {
        var min = Amount(edge, "min");
        var max = Amount(edge, "max");
        if ((min is null && max is null) || min is <= 0 or > MaxSalary || max is <= 0 or > MaxSalary || (min is not null && max is not null && min > max))
        {
            return "salary_invalid";
        }

        var digits = new string(span.Where(char.IsAsciiDigit).ToArray());
        bool Shown(decimal? amount) =>
            amount is null
            || (amount == decimal.Truncate(amount.Value)
                && (digits.Contains(((long)amount.Value).ToString(global::System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal)
                    || (amount.Value % 1000 == 0 && digits.Contains(((long)(amount.Value / 1000)).ToString(global::System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal))));
        return Shown(min) && Shown(max) ? null : "salary_not_in_span";
    }

    private static string Str(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? (v.GetString() ?? string.Empty).Trim() : string.Empty;

    /// <summary>Whitespace-insensitive, case-insensitive form used to check that a span really occurs in the chunk.</summary>
    private static string Squash(string text) =>
        string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).ToLowerInvariant();

    private static string StripFence(string text)
    {
        var t = text.Trim();
        if (t.StartsWith("```", StringComparison.Ordinal))
        {
            var first = t.IndexOf('\n');
            var last = t.LastIndexOf("```", StringComparison.Ordinal);
            if (first >= 0 && last > first)
            {
                t = t[(first + 1)..last].Trim();
            }
        }

        return t;
    }
}
