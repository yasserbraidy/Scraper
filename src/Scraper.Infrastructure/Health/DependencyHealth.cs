using Microsoft.EntityFrameworkCore;
using Scraper.Application.Abstractions;
using Scraper.Infrastructure.Messaging;
using Scraper.Infrastructure.Persistence;
using StackExchange.Redis;

namespace Scraper.Infrastructure.Health;

public sealed class DependencyHealth(AppDbContext db, IConnectionMultiplexer redis, RabbitMqConnection rabbit) : IDependencyHealth
{
    public async Task<IReadOnlyDictionary<string, bool>> CheckAsync(CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(3));

        return new Dictionary<string, bool>
        {
            ["database"] = await Probe(() => db.Database.CanConnectAsync(timeout.Token)),
            ["redis"] = await Probe(async () =>
            {
                await redis.GetDatabase().PingAsync();
                return true;
            }),
            ["queue"] = await Probe(async () => (await rabbit.GetAsync(timeout.Token)).IsOpen)
        };
    }

    private static async Task<bool> Probe(Func<Task<bool>> probe)
    {
        try
        {
            return await probe();
        }
        catch
        {
            return false;
        }
    }
}
