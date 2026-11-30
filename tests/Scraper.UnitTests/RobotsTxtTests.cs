using Scraper.Domain.Crawling;

namespace Scraper.UnitTests;

public class RobotsTxtTests
{
    private static readonly RobotsTxt Robots = RobotsTxt.Parse(File.ReadAllText(Path.Combine("Fixtures", "robots-sample.txt")));

    [Theory]
    [InlineData("ScraperBot", "/", true)]
    [InlineData("ScraperBot", "/private/x", true)]
    [InlineData("ScraperBot", "/no-bots/page", false)]
    [InlineData("ScraperBot", "/no-bots/ok.html", true)]
    [InlineData("ScraperBot", "/tmp123/cache/a", false)]
    [InlineData("SomeBot", "/private/x", false)]
    [InlineData("SomeBot", "/private/public/x", true)]
    [InlineData("SomeBot", "/admin", false)]
    [InlineData("SomeBot", "/administrator", false)]
    [InlineData("SomeBot", "/docs/file.pdf", false)]
    [InlineData("SomeBot", "/docs/file.pdf?x=1", true)]
    [InlineData("SomeBot", "/search?q=a&sort=up", false)]
    [InlineData("BadBot", "/anything", false)]
    public void Applies_the_matching_group_and_longest_rule(string agent, string path, bool allowed)
    {
        Assert.Equal(allowed, Robots.IsAllowed(agent, path));
    }

    [Fact]
    public void Reads_crawl_delay_per_group()
    {
        Assert.Equal(5, Robots.GetCrawlDelaySeconds("ScraperBot"));
        Assert.Equal(2, Robots.GetCrawlDelaySeconds("SomeBot"));
    }

    [Fact]
    public void Missing_robots_allows_everything_and_unreachable_robots_blocks_everything()
    {
        Assert.True(RobotsTxt.AllowAll.IsAllowed("ScraperBot", "/anything"));
        Assert.False(RobotsTxt.DisallowAll.IsAllowed("ScraperBot", "/anything"));
    }
}
