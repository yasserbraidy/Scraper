namespace Scraper.Domain.Graph;

/// <summary>Node types of the job graph. The names are the values stored in <c>kg_node.type</c>.</summary>
public static class NodeTypes
{
    public const string Job = "Job";
    public const string Company = "Company";
    public const string Skill = "Skill";
    public const string Location = "Location";
    public const string Category = "Category";
    public const string Seniority = "Seniority";

    public static readonly IReadOnlyList<string> All = [Job, Company, Skill, Location, Category, Seniority];
}

/// <summary>Edge types of the job graph. The names are the values stored in <c>kg_edge.type</c>.</summary>
public static class EdgeTypes
{
    public const string PostedBy = "POSTED_BY";
    public const string RequiresSkill = "REQUIRES_SKILL";
    public const string LocatedIn = "LOCATED_IN";
    public const string InCategory = "IN_CATEGORY";
    public const string HasSeniority = "HAS_SENIORITY";
    public const string PartOf = "PART_OF";

    /// <summary>A Job's optional salary (min, max, currency, period). A property of the Job, stored as a self-referencing edge so it has evidence and follows the update flow.</summary>
    public const string HasSalary = "HAS_SALARY";

    /// <summary>Built from the crawler's link table, never from model output: a posting links to its company profile and back.</summary>
    public const string LinksTo = "LINKS_TO";
}

/// <summary>The ontology: which edge types exist and between which node types they are allowed. Mirrors graph/ontology.md.</summary>
public static class Ontology
{
    private static readonly Dictionary<string, (string Source, string Target)[]> Edges = new(StringComparer.Ordinal)
    {
        [EdgeTypes.PostedBy] = [(NodeTypes.Job, NodeTypes.Company)],
        [EdgeTypes.RequiresSkill] = [(NodeTypes.Job, NodeTypes.Skill)],
        // Job -> Location: where the job is; Company -> Location: the company's headquarters (only from a company profile page).
        [EdgeTypes.LocatedIn] = [(NodeTypes.Job, NodeTypes.Location), (NodeTypes.Company, NodeTypes.Location)],
        [EdgeTypes.InCategory] = [(NodeTypes.Job, NodeTypes.Category)],
        [EdgeTypes.HasSeniority] = [(NodeTypes.Job, NodeTypes.Seniority)],
        [EdgeTypes.PartOf] = [(NodeTypes.Skill, NodeTypes.Skill)],
        [EdgeTypes.HasSalary] = [(NodeTypes.Job, NodeTypes.Job)]
    };

    /// <summary>The closed vocabulary of Seniority nodes (compared after the alias table: <c>sr</c> = Senior, <c>principal</c> = Lead...).</summary>
    public static readonly IReadOnlyList<string> SeniorityLevels = ["Junior", "Mid", "Senior", "Lead"];

    /// <summary>True when the name is one of <see cref="SeniorityLevels"/> once the alias table has been applied.</summary>
    public static bool IsSeniorityLevel(string name) =>
        SeniorityLevels.Contains(EntityResolver.Resolve(NodeTypes.Seniority, name).Key, StringComparer.OrdinalIgnoreCase);

    /// <summary>The values of the <c>period</c> property of HAS_SALARY.</summary>
    public static readonly IReadOnlyList<string> SalaryPeriods = ["hour", "day", "month", "year"];

    /// <summary>Edge types a company profile page may produce: only the headquarters, Company -> Location. Nothing else is read from those pages.</summary>
    public static bool IsAllowedOnCompanyPage(string edgeType, string sourceType, string targetType) =>
        edgeType == EdgeTypes.LocatedIn && sourceType == NodeTypes.Company && targetType == NodeTypes.Location;

    // LINKS_TO has two allowed directions, so it is checked separately from the one-direction table above.
    private static bool IsLink(string edgeType, string sourceType, string targetType) =>
        edgeType == EdgeTypes.LinksTo
        && ((sourceType == NodeTypes.Job && targetType == NodeTypes.Company) || (sourceType == NodeTypes.Company && targetType == NodeTypes.Job));

    public static IReadOnlyCollection<string> EdgeTypeNames => [.. Edges.Keys, EdgeTypes.LinksTo];

    public static bool IsNodeType(string type) => NodeTypes.All.Contains(type, StringComparer.Ordinal);

    public static bool IsEdgeType(string type) => Edges.ContainsKey(type) || type == EdgeTypes.LinksTo;

    /// <summary>True when <paramref name="edgeType"/> exists and may connect these two node types, in this direction.</summary>
    public static bool IsAllowed(string edgeType, string sourceType, string targetType) =>
        IsLink(edgeType, sourceType, targetType) || (Edges.TryGetValue(edgeType, out var e) && e.Any(x => x.Source == sourceType && x.Target == targetType));

    /// <summary>The two values of the <c>kind</c> property of REQUIRES_SKILL.</summary>
    public static readonly IReadOnlyList<string> SkillKinds = ["required", "nice_to_have"];

    /// <summary>Edge type names the model may produce (LINKS_TO is built from the link table, never by the model).</summary>
    public static IReadOnlyList<string> ModelEdgeTypes => [.. Edges.Keys];

    /// <summary>Node type names the model may produce (Job nodes are pages, not model output).</summary>
    public static IReadOnlyList<string> ModelNodeTypes => NodeTypes.All.Where(t => t != NodeTypes.Job).ToList();

    /// <summary>Property names an edge type may carry (anything else is dropped).</summary>
    public static IReadOnlyList<string> PropertyNames(string edgeType) => edgeType switch
    {
        EdgeTypes.RequiresSkill => ["kind"],
        EdgeTypes.LocatedIn => ["remote"],
        EdgeTypes.HasSalary => ["min", "max", "currency", "period"],
        _ => []
    };
}
