using System.Text.Json;
using Microsoft.Extensions.Logging;
using RabbitMQ.Client;
using Scraper.Application.Abstractions;

namespace Scraper.Infrastructure.Messaging;

/// <summary>
/// Publishes jobs with publisher confirms (the broker has persisted the message before the call returns) on a single
/// shared channel, serialized by a lock because AMQP channels are not safe for concurrent publishing.
/// </summary>
public sealed class RabbitMqJobQueue(RabbitMqConnection connection, ILogger<RabbitMqJobQueue> logger) : IJobQueue, IAsyncDisposable
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private readonly SemaphoreSlim _publishGate = new(1, 1);
    private IChannel? _publisher;

    public Task PublishAsync(CrawlJob job, CancellationToken ct) => PublishCoreAsync(Topology.JobsKey, job, null, ct);

    public Task ScheduleAsync(CrawlJob job, TimeSpan delay, CancellationToken ct) =>
        PublishCoreAsync(Topology.RetryKey(Topology.TierFor(delay)), job, null, ct);

    public Task SendToDeadLetterAsync(CrawlJob job, string error, CancellationToken ct) =>
        PublishCoreAsync(Topology.DeadKey, job, error, ct);

    public async Task<QueueStats> GetStatsAsync(CancellationToken ct)
    {
        var conn = await connection.GetAsync(ct);
        await using var channel = await conn.CreateChannelAsync(cancellationToken: ct);

        var jobs = await channel.QueueDeclarePassiveAsync(Topology.JobsQueue, ct);
        var dead = await channel.QueueDeclarePassiveAsync(Topology.DeadQueue, ct);
        long retrying = 0;
        foreach (var tier in Topology.RetryTiersSeconds)
        {
            retrying += (await channel.QueueDeclarePassiveAsync(Topology.RetryQueue(tier), ct)).MessageCount;
        }

        return new QueueStats((int)jobs.MessageCount, (int)retrying, (int)dead.MessageCount, (int)jobs.ConsumerCount);
    }

    private async Task PublishCoreAsync(string routingKey, CrawlJob job, string? error, CancellationToken ct)
    {
        var body = JsonSerializer.SerializeToUtf8Bytes(job, Json);
        var props = new BasicProperties
        {
            Persistent = true,
            ContentType = "application/json",
            MessageId = $"{job.CrawlId:N}:{job.UrlHash}:{job.Attempt}",
            Headers = error is null ? null : new Dictionary<string, object?> { ["x-error"] = error }
        };

        await _publishGate.WaitAsync(ct);
        try
        {
            for (var attempt = 1; ; attempt++)
            {
                try
                {
                    _publisher = await EnsurePublisherAsync(ct);
                    await _publisher.BasicPublishAsync(Topology.Exchange, routingKey, mandatory: true, props, body, ct);
                    return;
                }
                catch (Exception ex) when (attempt < 3 && !ct.IsCancellationRequested && ex is not OperationCanceledException)
                {
                    logger.LogWarning(ex, "Publish to {RoutingKey} failed (attempt {Attempt}); recreating the channel", routingKey, attempt);
                    _publisher?.Dispose();
                    _publisher = null;
                    await Task.Delay(TimeSpan.FromMilliseconds(200 * attempt), ct);
                }
            }
        }
        finally
        {
            _publishGate.Release();
        }
    }

    private async Task<IChannel> EnsurePublisherAsync(CancellationToken ct)
    {
        if (_publisher is { IsOpen: true } open)
        {
            return open;
        }

        var conn = await connection.GetAsync(ct);
        return await conn.CreateChannelAsync(
            new CreateChannelOptions(publisherConfirmationsEnabled: true, publisherConfirmationTrackingEnabled: true),
            ct);
    }

    public ValueTask DisposeAsync()
    {
        _publisher?.Dispose();
        _publishGate.Dispose();
        return ValueTask.CompletedTask;
    }
}
