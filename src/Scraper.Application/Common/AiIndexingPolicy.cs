using Microsoft.Extensions.Options;
using Scraper.Application.Sites;

namespace Scraper.Application.Common;

/// <summary>Decides which pages are chunked and embedded: not on an excluded site, and only the site's detail pages.</summary>
public sealed class AiIndexingPolicy(IOptions<AiOptions> options)
{
    public bool ShouldIndex(SiteDefinition site, string normalizedUrl) =>
        !options.Value.IsExcluded(site.Key) && site.IsIndexedForAi(normalizedUrl);
}
