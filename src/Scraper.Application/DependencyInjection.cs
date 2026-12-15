using FluentValidation;
using MediatR;
using Microsoft.Extensions.DependencyInjection;
using Scraper.Application.Abstractions;
using Scraper.Application.Common;
using Scraper.Application.Crawling;
using Scraper.Application.Features.Ai;
using Scraper.Application.Features.Processing;

namespace Scraper.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        var assembly = typeof(DependencyInjection).Assembly;

        services.AddMediatR(cfg =>
        {
            cfg.RegisterServicesFromAssembly(assembly);
            cfg.AddOpenBehavior(typeof(LoggingBehavior<,>));
            cfg.AddOpenBehavior(typeof(ValidationBehavior<,>));
        });
        services.AddValidatorsFromAssembly(assembly, includeInternalTypes: true);

        services.AddScoped<CrawlFrontier>();
        services.AddScoped<JobFailurePolicy>();
        services.AddScoped<AiJobFailurePolicy>();
        services.AddScoped<AiGateway>();
        services.AddScoped<AiIndexingPolicy>();
        services.AddScoped<Features.Search.HybridSearchService>();
        services.AddScoped<Features.Search.Reranker>();
        services.AddScoped<Features.Graph.EntityMerger>();
        services.AddScoped<IAiJobHandler, ChunkPageHandler>();
        services.AddScoped<IAiJobHandler, EmbedChunksHandler>();
        services.AddScoped<IAiJobHandler, Features.Graph.ExtractGraphHandler>();
        services.AddScoped<IAiJobHandler, Features.Graph.ReconcileGraphHandler>();
        services.AddSingleton<IDocumentSchemaValidator, DocumentSchemaValidator>();
        services.AddSingleton(TimeProvider.System);
        return services;
    }
}
