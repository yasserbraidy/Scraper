using Scraper.Infrastructure.Messaging;

namespace Scraper.UnitTests;

public class TopologyTests
{
    [Fact]
    public void Every_site_has_its_own_queue_and_routing_key()
    {
        Assert.Equal("crawl.site.arbeitnow", Topology.SiteQueue("arbeitnow"));
        Assert.Equal("jobs.arbeitnow", Topology.SiteKey("arbeitnow"));
        Assert.NotEqual(Topology.SiteQueue("remoteok"), Topology.SiteQueue("arbeitnow"));
        Assert.NotEqual(Topology.SiteKey("remoteok"), Topology.SiteKey("arbeitnow"));
    }

    [Fact]
    public void Delay_queues_do_not_reuse_the_names_of_the_single_queue_topology()
    {
        // Their arguments changed (dead-letter into the headers exchange), and a queue cannot be redeclared with new arguments.
        foreach (var tier in Topology.RetryTiersSeconds)
        {
            Assert.DoesNotContain(Topology.RetryQueue(tier), Topology.LegacyQueues);
        }

        Assert.DoesNotContain(Topology.SiteQueue("any"), Topology.LegacyQueues);
        Assert.Contains("crawl.jobs", Topology.LegacyQueues);
    }

    [Theory]
    [InlineData(0.2, 1)]
    [InlineData(1, 1)]
    [InlineData(1.1, 2)]
    [InlineData(4, 5)]
    [InlineData(59, 60)]
    [InlineData(100_000, 600)]
    public void Retry_after_is_a_floor_so_the_tier_rounds_up(double seconds, int expectedTier) =>
        Assert.Equal(expectedTier, Topology.TierFor(TimeSpan.FromSeconds(seconds)));
}
