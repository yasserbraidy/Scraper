using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Scraper.Application.Abstractions;
using Scraper.Domain.Entities;
using Scraper.Domain.Enums;
using Scraper.Infrastructure;
using Scraper.Infrastructure.Persistence;

// One-shot job run by docker compose before the API and the workers start: applies EF Core migrations
// and creates the two sign-in accounts from the environment (idempotent).
var builder = Host.CreateApplicationBuilder(args);
builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddSingleton(TimeProvider.System);
using var host = builder.Build();

var logger = host.Services.GetRequiredService<ILoggerFactory>().CreateLogger("Migrator");
await using var scope = host.Services.CreateAsyncScope();
var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

for (var attempt = 1; ; attempt++)
{
    try
    {
        await db.Database.MigrateAsync();
        break;
    }
    catch (Exception ex) when (attempt < 30)
    {
        logger.LogWarning("Database not ready ({Message}); retrying ({Attempt}/30)", ex.Message, attempt);
        await Task.Delay(TimeSpan.FromSeconds(2));
    }
}

logger.LogInformation("Migrations applied");

var config = builder.Configuration;
var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher>();
var users = scope.ServiceProvider.GetRequiredService<IUserRepository>();
var uow = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
var clock = scope.ServiceProvider.GetRequiredService<TimeProvider>();

foreach (var (prefix, role) in new[] { ("Seed:Admin", UserRole.Admin), ("Seed:Viewer", UserRole.Viewer) })
{
    var email = config[$"{prefix}:Email"];
    var password = config[$"{prefix}:Password"];
    if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password))
    {
        logger.LogWarning("{Prefix} email/password not configured; skipping that account", prefix);
        continue;
    }

    if (await users.GetByEmailAsync(email.Trim().ToLowerInvariant(), CancellationToken.None) is not null)
    {
        logger.LogInformation("{Role} account {Email} already exists", role, email);
        continue;
    }

    await users.AddAsync(User.Create(email, hasher.Hash(password), role, clock.GetUtcNow()), CancellationToken.None);
    await uow.SaveChangesAsync(CancellationToken.None);
    logger.LogInformation("Created {Role} account {Email}", role, email);
}
