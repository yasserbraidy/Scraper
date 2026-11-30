using MediatR;
using Scraper.Api.Infrastructure;
using Scraper.Application;
using Scraper.Application.Features.System;
using Scraper.Infrastructure;
using Serilog;

var builder = WebApplication.CreateBuilder(args);

builder.Host.UseSerilog((context, services, logger) => logger
    .ReadFrom.Configuration(context.Configuration)
    .Enrich.FromLogContext()
    .WriteTo.Console());

builder.Services
    .AddApplication()
    .AddInfrastructure(builder.Configuration)
    .AddApiServices();

var app = builder.Build();

app.UseJsonExceptionHandler();
app.UseSecurityHeaders();
app.UseSerilogRequestLogging();
app.UseAuthentication();
app.UseAuthorization();

app.MapOpenApi();
app.UseSwaggerUI(o =>
{
    o.SwaggerEndpoint("/openapi/v1.json", "Distributed Web Scraper API v1");
    o.RoutePrefix = "swagger";
});

app.MapControllers();

// Public liveness/readiness for orchestrators: 200 when every dependency answers, 503 otherwise.
app.MapGet("/health", async (ISender sender, CancellationToken ct) =>
{
    var result = await sender.Send(new GetHealthQuery(), ct);
    return result.IsSuccess
        ? Results.Json(result.Value, statusCode: result.Value.Status == "Healthy" ? 200 : 503)
        : Results.StatusCode(503);
}).AllowAnonymous();

app.UseClientApp();

await app.RunAsync();

/// <summary>Exposed for WebApplicationFactory-based tests.</summary>
public partial class Program;
