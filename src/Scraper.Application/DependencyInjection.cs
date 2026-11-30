using FluentValidation;
using MediatR;
using Microsoft.Extensions.DependencyInjection;
using Scraper.Application.Common;
using Scraper.Application.Crawling;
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
        services.AddSingleton<IDocumentSchemaValidator, DocumentSchemaValidator>();
        services.AddSingleton(TimeProvider.System);
        return services;
    }
}
