using Scraper.Domain.Crawling;

namespace Scraper.UnitTests;

public class UrlNormalizerTests
{
    [Theory]
    [InlineData("HTTP://Example.COM/a", "http://example.com/a")]
    [InlineData("http://example.com:80/a", "http://example.com/a")]
    [InlineData("https://example.com:443/a", "https://example.com/a")]
    [InlineData("https://example.com:8443/a", "https://example.com:8443/a")]
    [InlineData("http://example.com", "http://example.com/")]
    [InlineData("http://example.com/a#section", "http://example.com/a")]
    [InlineData("http://example.com/a/./b/../c", "http://example.com/a/c")]
    [InlineData("http://example.com/?b=2&a=1", "http://example.com/?a=1&b=2")]
    [InlineData("http://example.com/?a=1&utm_source=x&fbclid=y", "http://example.com/?a=1")]
    [InlineData("http://user:pw@example.com/a", "http://example.com/a")]
    public void Normalizes_to_canonical_form(string raw, string expected)
    {
        Assert.Equal(expected, UrlNormalizer.Normalize(raw));
    }

    [Fact]
    public void Different_spellings_of_one_page_collapse_to_one_url()
    {
        var a = UrlNormalizer.Normalize("http://Example.com:80/x?b=2&a=1#top");
        var b = UrlNormalizer.Normalize("http://example.com/x?a=1&b=2");
        Assert.Equal(a, b);
    }

    [Fact]
    public void Resolves_relative_links_against_the_base()
    {
        Assert.True(UrlNormalizer.TryNormalize("../job/x?page=2", new Uri("http://h/a/category/y"), out var n));
        Assert.Equal("http://h/a/job/x?page=2", n);
    }

    [Theory]
    [InlineData("mailto:a@b.c")]
    [InlineData("javascript:void(0)")]
    [InlineData("ftp://example.com/file")]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public void Rejects_non_http_and_empty_urls(string? raw)
    {
        Assert.False(UrlNormalizer.TryNormalize(raw, new Uri("http://h/"), out _));
    }

    [Fact]
    public void Normalize_is_idempotent()
    {
        var once = UrlNormalizer.Normalize("http://Example.com/a%20b/c?z=1&y=%20");
        Assert.Equal(once, UrlNormalizer.Normalize(once));
    }
}
