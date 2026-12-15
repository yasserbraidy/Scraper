using System.Text.Json;
using Microsoft.Extensions.Logging;
using RabbitMQ.Client;
using Scraper.Application.Abstractions;

namespace Scraper.Infrastructure.Messaging;

/// <summary>
/// Publishes AI jobs with publisher confirms, like the crawl queue. Retries go to the shared delay tiers and return to
/// <see cref="Topology.AiQueue"/> through the requeue exchange; exhausted jobs go to the shared dead-letter queue.
/// </summary>
public sealed class RabbitMqAiJobQueue(RabbitMqConnection connection, ILogger<RabbitMqAiJobQueue> logger) : IAiJobQueue, IAsyncDisposable
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private readonly SemaphoreSlim _gate = new(1, 1);
    private IChannel? _publisher;

    public Task PublishAsync(AiJob job, CancellationToken ct) => PublishCoreAsync(Topology.AiKey, job, null, ct);

    public Task ScheduleAsync(AiJob job, TimeSpan delay, CancellationToken ct) =>
        PublishCoreAsync(Topology.RetryKey(Topology.TierFor(delay)), job, null, ct);

    public Task SendToDeadLetterAsync(AiJob job, string error, CancellationToken ct) =>
        PublishCoreAsync(Topology.DeadKey, job, error, ct);

    private async Task PublishCoreAsync(string routingKey, AiJob job, string? error, CancellationToken ct)
    {
        var props = new BasicProperties
        {
            Persistent = true,
            ContentType = "application/json",
            MessageId = $"{job.JobId:N}:{job.Attempt}",
            Headers = new Dictionary<string, object?> { [Topology.SiteHeader] = Topology.AiHeaderValue }
        };
        if (error is not null)
        {
            props.Headers["x-error"] = error;
        }

        var body = JsonSerializer.SerializeToUtf8Bytes(job, Json);
        await _gate.WaitAsync(ct);
        try
        {
            for (var attempt = 1; ; attempt++)
            {
                try
                {
                    _publisher = await EnsureAsync(ct);
                    await _publisher.BasicPublishAsync(Topology.Exchange, routingKey, mandatory: true, props, body, ct);
                    return;
                }
                catch (Exception ex) when (attempt < 3 && !ct.IsCancellationRequested && ex is not OperationCanceledException)
                {
                    logger.LogWarning(ex, "Publish of AI job {Key} failed (attempt {Attempt}); recreating the channel", job.Key, attempt);
                    _publisher?.Dispose();
                    _publisher = null;
                    await Task.Delay(TimeSpan.FromMilliseconds(200 * attempt), ct);
                }
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task<IChannel> EnsureAsync(CancellationToken ct)
    {
        if (_publisher is { IsOpen: true } open)
        {
            return open;
        }

        var conn = await connection.GetAsync(ct);
        return await conn.CreateChannelAsync(
            new CreateChannelOptions(publisherConfirmationsEnabled: true, publisherConfirmationTrackingEnabled: true), ct);
    }

    public ValueTask DisposeAsync()
    {
        _publisher?.Dispose();
        _gate.Dispose();
        return ValueTask.CompletedTask;
    }
}
