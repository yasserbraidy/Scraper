using System.Globalization;
using System.Text.RegularExpressions;

namespace Scraper.Domain.Crawling;

/// <summary>
/// A parsed robots.txt (RFC 9309 semantics): the most specific user-agent group wins, the longest matching
/// rule wins, Allow beats Disallow on a tie, "*" matches any run of characters and "$" anchors the end.
/// </summary>
public sealed class RobotsTxt
{
    private readonly List<Group> _groups;

    private RobotsTxt(List<Group> groups) => _groups = groups;

    /// <summary>robots.txt missing (4xx): everything is allowed.</summary>
    public static RobotsTxt AllowAll { get; } = new([]);

    /// <summary>robots.txt unreachable (5xx): everything is treated as disallowed until it can be read.</summary>
    public static RobotsTxt DisallowAll { get; } = new([new Group(["*"], [new Rule(false, "/")], null)]);

    public static RobotsTxt Parse(string content)
    {
        var groups = new List<Group>();
        List<string>? agents = null;
        List<Rule>? rules = null;
        double? delay = null;
        var lastWasAgent = false;

        void Flush()
        {
            if (agents is { Count: > 0 })
            {
                groups.Add(new Group(agents, rules ?? [], delay));
            }

            agents = null;
            rules = null;
            delay = null;
        }

        foreach (var rawLine in content.Split('\n'))
        {
            var line = rawLine;
            var hash = line.IndexOf('#');
            if (hash >= 0)
            {
                line = line[..hash];
            }

            var colon = line.IndexOf(':');
            if (colon < 0)
            {
                continue;
            }

            var field = line[..colon].Trim().ToLowerInvariant();
            var value = line[(colon + 1)..].Trim();

            switch (field)
            {
                case "user-agent":
                    if (!lastWasAgent)
                    {
                        Flush();
                    }

                    (agents ??= []).Add(value.ToLowerInvariant());
                    lastWasAgent = true;
                    break;
                case "allow" or "disallow":
                    lastWasAgent = false;
                    if (agents is not null && value.Length > 0)
                    {
                        (rules ??= []).Add(new Rule(field == "allow", value));
                    }

                    break;
                case "crawl-delay":
                    lastWasAgent = false;
                    if (agents is not null && double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) && d >= 0)
                    {
                        delay = d;
                    }

                    break;
                default:
                    lastWasAgent = false;
                    break;
            }
        }

        Flush();
        return new RobotsTxt(groups);
    }

    /// <param name="userAgentToken">The product token of our User-Agent, e.g. "ScraperBot".</param>
    /// <param name="pathAndQuery">Path plus query string, e.g. "/catalog?page=2".</param>
    public bool IsAllowed(string userAgentToken, string pathAndQuery)
    {
        var group = SelectGroup(userAgentToken);
        if (group is null)
        {
            return true;
        }

        Rule? best = null;
        foreach (var rule in group.Rules)
        {
            if (!rule.Matches(pathAndQuery))
            {
                continue;
            }

            if (best is null
                || rule.Pattern.Length > best.Pattern.Length
                || (rule.Pattern.Length == best.Pattern.Length && rule.Allow && !best.Allow))
            {
                best = rule;
            }
        }

        return best?.Allow ?? true;
    }

    public double? GetCrawlDelaySeconds(string userAgentToken) => SelectGroup(userAgentToken)?.CrawlDelay;

    private Group? SelectGroup(string userAgentToken)
    {
        var token = userAgentToken.ToLowerInvariant();
        Group? best = null;
        var bestLength = -1;
        foreach (var group in _groups)
        {
            foreach (var agent in group.Agents)
            {
                var length = agent == "*" ? 0 : token.Contains(agent, StringComparison.Ordinal) ? agent.Length : -1;
                if (length > bestLength)
                {
                    best = group;
                    bestLength = length;
                }
            }
        }

        return best;
    }

    private sealed record Group(IReadOnlyList<string> Agents, IReadOnlyList<Rule> Rules, double? CrawlDelay);

    private sealed class Rule
    {
        private readonly Regex _regex;

        public Rule(bool allow, string pattern)
        {
            Allow = allow;
            Pattern = pattern;
            var anchored = pattern.EndsWith('$');
            var body = anchored ? pattern[..^1] : pattern;
            var regex = "^" + Regex.Escape(body).Replace("\\*", ".*", StringComparison.Ordinal) + (anchored ? "$" : string.Empty);
            _regex = new Regex(regex, RegexOptions.CultureInvariant | RegexOptions.Compiled, TimeSpan.FromMilliseconds(250));
        }

        public bool Allow { get; }
        public string Pattern { get; }

        public bool Matches(string pathAndQuery) => _regex.IsMatch(pathAndQuery);
    }
}
