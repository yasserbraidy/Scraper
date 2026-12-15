using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;
using Scraper.Application.Sites;

namespace Scraper.Infrastructure.Messaging;

/// <summary>
/// Names of the broker topology: one job queue per site (so a slow or large site never queues behind another), shared
/// delay queues for retries, and one dead-letter queue.
/// </summary>
public static class Topology
{
    public const string Exchange = "crawl";

    /// <summary>Headers exchange the delay queues dead-letter into: a retried job returns to its own site's queue.</summary>
    public const string RequeueExchange = "crawl.requeue";
    public const string SiteHeader = "site";

    /// <summary>Queue and routing key that hold the pending jobs of one site.</summary>
    public static string SiteQueue(string siteKey) => $"crawl.site.{siteKey}";
    public static string SiteKey(string siteKey) => $"jobs.{siteKey}";

    /// <summary>Pre-per-site names. Their queues are removed when empty on startup so the new topology can be declared.</summary>
    public static readonly string[] LegacyQueues = ["crawl.jobs", .. new[] { 1, 2, 3, 5, 8, 13, 20, 30, 45, 60, 90, 120, 180, 300, 600 }.Select(s => $"crawl.retry.{s}s")];

    /// <summary>Queue of model work (chunk, embed, extract). Retries use the same delay tiers, routed back by header site=<see cref="AiHeaderValue"/>.</summary>
    public const string AiQueue = "ai.jobs";
    public const string AiKey = "ai.jobs";
    public const string AiHeaderValue = "_ai";

    public const string DeadQueue = "crawl.dlq";
    public const string DeadKey = "dead";

    /// <summary>
    /// Retry delay tiers in seconds. Each tier is its own queue with a fixed per-queue TTL, so a message that waits in it
    /// expires in order (a single queue with per-message TTLs would let a long delay block shorter ones behind it).
    /// On expiry the broker dead-letters the message to the requeue exchange, which routes it by its "site" header.
    /// </summary>
    public static readonly int[] RetryTiersSeconds = [1, 2, 3, 5, 8, 13, 20, 30, 45, 60, 90, 120, 180, 300, 600];

    public static string RetryQueue(int seconds) => $"crawl.delay.{seconds}s";
    public static string RetryKey(int seconds) => $"delay.{seconds}";

    /// <summary>Smallest tier that is at least <paramref name="delay"/> (a Retry-After is a floor, so round up).</summary>
    public static int TierFor(TimeSpan delay)
    {
        foreach (var tier in RetryTiersSeconds)
        {
            if (tier >= delay.TotalSeconds)
            {
                return tier;
            }
        }

        return RetryTiersSeconds[^1];
    }
}

/// <summary>One long-lived, auto-recovering connection per process, created lazily and waiting for the broker at startup.</summary>
public sealed class RabbitMqConnection(IOptions<RabbitOptions> options, ISiteCatalog sites, ILogger<RabbitMqConnection> logger) : IAsyncDisposable
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private IConnection? _connection;
    private bool _topologyDeclared;

    public async Task<IConnection> GetAsync(CancellationToken ct)
    {
        if (_connection is { IsOpen: true } open)
        {
            return open;
        }

        await _gate.WaitAsync(ct);
        try
        {
            if (_connection is { IsOpen: true } current)
            {
                return current;
            }

            var o = options.Value;
            var factory = new ConnectionFactory
            {
                HostName = o.Host,
                Port = o.Port,
                UserName = o.User,
                Password = o.Password,
                VirtualHost = o.VirtualHost,
                AutomaticRecoveryEnabled = true,
                TopologyRecoveryEnabled = true,
                NetworkRecoveryInterval = TimeSpan.FromSeconds(3),
                RequestedHeartbeat = TimeSpan.FromSeconds(15),
                ClientProvidedName = $"scraper-{Environment.MachineName}",
                ConsumerDispatchConcurrency = Math.Max((ushort)1, o.Prefetch)
            };

            for (var attempt = 1; ; attempt++)
            {
                try
                {
                    _connection = await factory.CreateConnectionAsync(ct);
                    break;
                }
                catch (Exception ex) when (attempt < 60 && !ct.IsCancellationRequested)
                {
                    logger.LogWarning("RabbitMQ not reachable yet ({Message}); retrying (attempt {Attempt})", ex.Message, attempt);
                    await Task.Delay(TimeSpan.FromSeconds(2), ct);
                }
            }

            if (!_topologyDeclared)
            {
                await DeclareTopologyAsync(_connection, sites.All.Select(x => x.Key).ToList(), logger, ct);
                _topologyDeclared = true;
            }

            return _connection;
        }
        finally
        {
            _gate.Release();
        }
    }

    private static async Task DeclareTopologyAsync(IConnection connection, IReadOnlyList<string> siteKeys, ILogger logger, CancellationToken ct)
    {
        // Queues of the single-queue topology cannot be redeclared with new arguments; drop them when they hold nothing.
        // A failed delete closes its channel, so each one gets its own.
        foreach (var legacy in Topology.LegacyQueues)
        {
            try
            {
                await using var cleanup = await connection.CreateChannelAsync(cancellationToken: ct);
                await cleanup.QueueDeleteAsync(legacy, ifUnused: false, ifEmpty: true, cancellationToken: ct);
            }
            catch (Exception ex)
            {
                logger.LogWarning("Legacy queue {Queue} was not removed: {Message}", legacy, ex.Message);
            }
        }

        await using var channel = await connection.CreateChannelAsync(cancellationToken: ct);
        await channel.ExchangeDeclareAsync(Topology.Exchange, ExchangeType.Direct, durable: true, cancellationToken: ct);

        await channel.ExchangeDeclareAsync(Topology.RequeueExchange, ExchangeType.Headers, durable: true, cancellationToken: ct);
        foreach (var site in siteKeys)
        {
            var queue = Topology.SiteQueue(site);
            await channel.QueueDeclareAsync(queue, durable: true, exclusive: false, autoDelete: false, cancellationToken: ct);
            await channel.QueueBindAsync(queue, Topology.Exchange, Topology.SiteKey(site), cancellationToken: ct);
            await channel.QueueBindAsync(
                queue, Topology.RequeueExchange, string.Empty,
                arguments: new Dictionary<string, object?> { ["x-match"] = "all", [Topology.SiteHeader] = site },
                cancellationToken: ct);
        }

        await channel.QueueDeclareAsync(Topology.AiQueue, durable: true, exclusive: false, autoDelete: false, cancellationToken: ct);
        await channel.QueueBindAsync(Topology.AiQueue, Topology.Exchange, Topology.AiKey, cancellationToken: ct);
        await channel.QueueBindAsync(
            Topology.AiQueue, Topology.RequeueExchange, string.Empty,
            arguments: new Dictionary<string, object?> { ["x-match"] = "all", [Topology.SiteHeader] = Topology.AiHeaderValue },
            cancellationToken: ct);

        // Dead-letter queue: parked jobs, kept for a week as an audit trail (the source of truth is the dead_letter_jobs table).
        await channel.QueueDeclareAsync(
            Topology.DeadQueue, durable: true, exclusive: false, autoDelete: false,
            arguments: new Dictionary<string, object?> { ["x-message-ttl"] = (long)TimeSpan.FromDays(7).TotalMilliseconds },
            cancellationToken: ct);
        await channel.QueueBindAsync(Topology.DeadQueue, Topology.Exchange, Topology.DeadKey, cancellationToken: ct);

        foreach (var seconds in Topology.RetryTiersSeconds)
        {
            await channel.QueueDeclareAsync(
                Topology.RetryQueue(seconds), durable: true, exclusive: false, autoDelete: false,
                arguments: new Dictionary<string, object?>
                {
                    ["x-message-ttl"] = seconds * 1000L,
                    ["x-dead-letter-exchange"] = Topology.RequeueExchange
                },
                cancellationToken: ct);
            await channel.QueueBindAsync(Topology.RetryQueue(seconds), Topology.Exchange, Topology.RetryKey(seconds), cancellationToken: ct);
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_connection is not null)
        {
            try
            {
                await _connection.CloseAsync();
            }
            catch (Exception ex)
            {
                logger.LogDebug(ex, "Ignoring error while closing the RabbitMQ connection");
            }

            _connection.Dispose();
        }

        _gate.Dispose();
    }
}
