using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using Scraper.Application.Abstractions;
using Scraper.Application.Sites;

namespace Scraper.Infrastructure.Messaging;

/// <summary>
/// Consumes every site's queue with manual acknowledgements and a bounded prefetch per queue. Every worker consumes every
/// site queue, so any worker can work on any site and, when only one site has jobs, all workers work on it. Each site queue
/// has its own channel and its own prefetch, so a site whose jobs are slow (a strict rate limit, a slow origin) can occupy
/// only its own slots and never starves another site.
/// A message is acknowledged only after the handler says the job is finished (or has been handed back to a retry /
/// dead-letter queue). If the process dies first, the broker sees the connection drop and redelivers every unacknowledged
/// message to another worker.
/// </summary>
public sealed class RabbitMqJobConsumer(
    RabbitMqConnection connection,
    ISiteCatalog sites,
    IOptions<RabbitOptions> options,
    ILogger<RabbitMqJobConsumer> logger)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <param name="handler">Returns true to acknowledge, false to put the message back on the queue.</param>
    public async Task RunAsync(Func<CrawlJob, bool, CancellationToken, Task<bool>> handler, CancellationToken stoppingToken)
    {
        var conn = await connection.GetAsync(stoppingToken);
        var prefetch = Math.Max((ushort)1, options.Value.Prefetch);

        var channels = new List<IChannel>();
        try
        {
            foreach (var site in sites.All)
            {
                // One channel per site queue: its own prefetch window and its own dispatch concurrency.
                var channel = await conn.CreateChannelAsync(
                    new CreateChannelOptions(
                        publisherConfirmationsEnabled: false,
                        publisherConfirmationTrackingEnabled: false,
                        consumerDispatchConcurrency: prefetch),
                    stoppingToken);
                channels.Add(channel);
                await channel.BasicQosAsync(0, prefetch, global: false, cancellationToken: stoppingToken);

                var consumer = new AsyncEventingBasicConsumer(channel);
                consumer.ReceivedAsync += (_, delivery) => HandleAsync(channel, delivery, handler, stoppingToken);
                await channel.BasicConsumeAsync(Topology.SiteQueue(site.Key), autoAck: false, consumer, stoppingToken);
                logger.LogInformation("Consuming {Queue} with prefetch {Prefetch}", Topology.SiteQueue(site.Key), prefetch);
            }

            await Task.Delay(Timeout.Infinite, stoppingToken);
        }
        catch (OperationCanceledException)
        {
            // normal shutdown
        }
        finally
        {
            foreach (var channel in channels)
            {
                await channel.DisposeAsync();
            }
        }
    }

    private async Task HandleAsync(
        IChannel channel, BasicDeliverEventArgs delivery,
        Func<CrawlJob, bool, CancellationToken, Task<bool>> handler, CancellationToken stoppingToken)
    {
        CrawlJob? job;
        try
        {
            job = JsonSerializer.Deserialize<CrawlJob>(delivery.Body.Span, Json);
        }
        catch (JsonException ex)
        {
            logger.LogError(ex, "Discarding a malformed message");
            await channel.BasicAckAsync(delivery.DeliveryTag, false, CancellationToken.None);
            return;
        }

        if (job is null)
        {
            await channel.BasicAckAsync(delivery.DeliveryTag, false, CancellationToken.None);
            return;
        }

        bool ack;
        try
        {
            ack = await handler(job, delivery.Redelivered, stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Shutting down: leave the message unacknowledged so it is redelivered elsewhere.
            return;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Unhandled error for {Url}; returning the message to the queue", job.Url);
            ack = false;
        }

        try
        {
            if (ack)
            {
                await channel.BasicAckAsync(delivery.DeliveryTag, false, CancellationToken.None);
            }
            else
            {
                // Small pause so a persistent failure does not spin the broker.
                await Task.Delay(TimeSpan.FromSeconds(2), CancellationToken.None);
                await channel.BasicNackAsync(delivery.DeliveryTag, false, requeue: true, CancellationToken.None);
            }
        }
        catch (Exception ex)
        {
            // The channel died between processing and ack; the broker will redeliver. Idempotency covers the rerun.
            logger.LogWarning(ex, "Could not acknowledge the message for {Url}; it will be redelivered", job.Url);
        }
    }
}
