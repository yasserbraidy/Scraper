using Scraper.Domain.Crawling;

namespace Scraper.UnitTests;

public class BackoffPolicyTests
{
    private static readonly BackoffPolicy Policy = new(TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(60), TimeSpan.FromSeconds(120));

    [Fact]
    public void Delay_grows_exponentially_without_jitter_variance()
    {
        Assert.Equal(TimeSpan.FromSeconds(1), Policy.Compute(1, null, () => 0));
        Assert.Equal(TimeSpan.FromSeconds(2), Policy.Compute(2, null, () => 0));
        Assert.Equal(TimeSpan.FromSeconds(4), Policy.Compute(3, null, () => 0));
    }

    [Fact]
    public void Jitter_stays_between_half_and_full_exponential_delay()
    {
        for (var i = 0; i < 100; i++)
        {
            var delay = Policy.Compute(4, null);
            Assert.InRange(delay, TimeSpan.FromSeconds(8), TimeSpan.FromSeconds(16));
        }
    }

    [Fact]
    public void Delay_is_capped()
    {
        Assert.True(Policy.Compute(30, null, () => 0.99) <= TimeSpan.FromSeconds(60));
    }

    [Fact]
    public void Retry_after_is_a_floor_but_is_capped()
    {
        Assert.Equal(TimeSpan.FromSeconds(30), Policy.Compute(1, TimeSpan.FromSeconds(30), () => 0.5));
        Assert.Equal(TimeSpan.FromSeconds(120), Policy.Compute(1, TimeSpan.FromHours(5), () => 0.5));
        Assert.True(Policy.Compute(5, TimeSpan.FromSeconds(1), () => 0) >= TimeSpan.FromSeconds(16));
    }
}
