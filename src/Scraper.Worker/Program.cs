using Scraper.Application;
using Scraper.Infrastructure;
using Scraper.Worker;
using Serilog;

var builder = Host.CreateApplicationBuilder(args);

builder.Services.AddSerilog((services, logger) => logger
    .ReadFrom.Configuration(builder.Configuration)
    .Enrich.FromLogContext()
    .Enrich.WithProperty("Worker", WorkerIdentity.Id)
    .WriteTo.Console(outputTemplate: "[{Timestamp:HH:mm:ss} {Level:u3}] {Worker} {Message:lj}{NewLine}{Exception}"));

builder.Services
    .AddApplication()
    .AddInfrastructure(builder.Configuration);

builder.Services.AddSingleton<WorkerStats>();
builder.Services.AddSingleton<CrawlJobProcessor>();
builder.Services.AddSingleton<AiJobProcessor>();
builder.Services.AddHostedService<CrawlConsumerService>();
builder.Services.AddHostedService<AiConsumerService>();
builder.Services.AddHostedService<HeartbeatService>();
builder.Services.AddHostedService<MaintenanceService>();

await builder.Build().RunAsync();
