using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using Scraper.Application.Abstractions;
using Scraper.Application.Common;
using Scraper.Application.Sites;
using Scraper.Infrastructure.Ai;
using Scraper.Infrastructure.Crawling;
using Scraper.Infrastructure.Health;
using Scraper.Infrastructure.Messaging;
using Scraper.Infrastructure.Persistence;
using Scraper.Infrastructure.Redis;
using Scraper.Infrastructure.Security;
using StackExchange.Redis;

namespace Scraper.Infrastructure;

public static class DependencyInjection
{
    /// <summary>Everything the API, the worker and the migrator share: database, cache, broker, fetching, security.</summary>
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<RabbitOptions>(configuration.GetSection(RabbitOptions.SectionName));
        services.Configure<RedisOptions>(configuration.GetSection(RedisOptions.SectionName));
        services.Configure<JwtOptions>(configuration.GetSection(JwtOptions.SectionName));
        services.Configure<SitesOptions>(configuration.GetSection(SitesOptions.SectionName));
        services.Configure<CrawlerOptions>(configuration.GetSection(CrawlerOptions.SectionName));
        services.Configure<AiOptions>(configuration.GetSection(AiOptions.SectionName));

        // PostgreSQL
        var connectionString = configuration.GetConnectionString("Database")
                               ?? throw new InvalidOperationException("ConnectionStrings:Database is not configured.");
        services.AddDbContext<AppDbContext>(o => o.UseNpgsql(connectionString, npgsql => { npgsql.EnableRetryOnFailure(3); npgsql.UseVector(); }));
        services.AddScoped<IUnitOfWork, UnitOfWork>();
        services.AddScoped<IUserRepository, UserRepository>();
        services.AddScoped<IRefreshTokenRepository, RefreshTokenRepository>();
        services.AddScoped<ICrawlRepository, CrawlRepository>();
        services.AddScoped<ICrawlUrlRepository, CrawlUrlRepository>();
        services.AddScoped<IPageRepository, PageRepository>();
        services.AddScoped<IRawPageRepository, RawPageRepository>();
        services.AddScoped<IDeadLetterRepository, DeadLetterRepository>();
        services.AddScoped<IDocumentReadRepository, DocumentReadRepository>();
        services.AddScoped<ITrackingReadRepository, TrackingReadRepository>();
        services.AddScoped<IChunkRepository, ChunkRepository>();
        services.AddScoped<IChunkSearch, ChunkSearch>();
        services.AddScoped<IGraphRepository, GraphRepository>();
        services.AddScoped<IAiUsageReadRepository, AiUsageReadRepository>();
        services.AddScoped<IAiCache, AiCacheStore>();
        services.AddScoped<IAiUsageRecorder, AiUsageRecorder>();
        services.AddScoped<IAiDeadLetterRepository, AiDeadLetterRepository>();

        // Redis: shared seen set, per-domain token bucket, robots cache, worker heartbeats, locks
        services.AddSingleton<IConnectionMultiplexer>(sp =>
        {
            var options = ConfigurationOptions.Parse(sp.GetRequiredService<IOptions<RedisOptions>>().Value.ConnectionString);
            options.AbortOnConnectFail = false;
            options.ClientName = $"scraper-{Environment.MachineName}";
            return ConnectionMultiplexer.Connect(options);
        });
        services.AddSingleton<ISeenUrlStore, RedisSeenUrlStore>();
        services.AddSingleton<IDomainRateLimiter, RedisDomainRateLimiter>();
        services.AddSingleton<IWorkerRegistry, RedisWorkerRegistry>();
        services.AddSingleton<IDistributedLock, RedisDistributedLock>();

        // RabbitMQ
        services.AddSingleton<RabbitMqConnection>();
        services.AddSingleton<RabbitMqJobQueue>();
        services.AddSingleton<IJobQueue>(sp => sp.GetRequiredService<RabbitMqJobQueue>());
        services.AddSingleton<RabbitMqJobConsumer>();
        services.AddSingleton<RabbitMqAiJobQueue>();
        services.AddSingleton<IAiJobQueue>(sp => sp.GetRequiredService<RabbitMqAiJobQueue>());
        services.AddSingleton<RabbitMqAiJobConsumer>();

        // Model work: one swappable client per capability (OpenAI today); the key comes from the environment only.
        services.AddHttpClient(OpenAiHttp.HttpClientName);
        services.AddSingleton<OpenAiKeyProvider>();
        services.AddSingleton<OpenAiHttp>();
        services.AddSingleton<ILlmClient, OpenAiLlmClient>();
        services.AddSingleton<IEmbeddingClient, OpenAiEmbeddingClient>();

        // Fetching and parsing
        services.AddSingleton<ISiteCatalog, JsonSiteCatalog>();
        services.AddHttpClient(HttpPageFetcher.HttpClientName, ConfigureClient)
            .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler
            {
                AutomaticDecompression = System.Net.DecompressionMethods.All,
                AllowAutoRedirect = true,
                MaxAutomaticRedirections = 5,
                PooledConnectionLifetime = TimeSpan.FromMinutes(5)
            });
        services.AddHttpClient(RobotsService.HttpClientName, ConfigureClient);
        services.AddSingleton<IRobotsService, RobotsService>();
        services.AddSingleton<IPageFetcher, HttpPageFetcher>();
        services.AddSingleton<PlaywrightHost>();
        services.AddSingleton<IPageFetcher, BrowserPageFetcher>();
        services.AddSingleton<IPageFetcherResolver, PageFetcherResolver>();
        services.AddSingleton<IDocumentParser, AngleSharpDocumentParser>();

        // Security and health
        services.AddSingleton<Application.Abstractions.IPasswordHasher, PasswordHasherAdapter>();
        services.AddSingleton<ITokenService, JwtTokenService>();
        services.AddScoped<IDependencyHealth, DependencyHealth>();

        services.TryAddSingleton(TimeProvider.System);
        return services;
    }

    private static void ConfigureClient(IServiceProvider sp, HttpClient client)
    {
        var options = sp.GetRequiredService<IOptions<CrawlerOptions>>().Value;
        client.Timeout = TimeSpan.FromSeconds(options.RequestTimeoutSeconds);
        client.DefaultRequestHeaders.UserAgent.ParseAdd(options.UserAgent);
    }
}
