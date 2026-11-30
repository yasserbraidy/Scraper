using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using Scraper.Application.Abstractions;

namespace Scraper.Infrastructure.Messaging;

/// <summary>
/// Consumes the main queue with manual acknowledgements and a bounded prefetch. A message is acknowledged only after
/// the handler says the job is finished (or has been handed back to a retry / dead-letter queue). If the process dies
/// first, the broker sees the connection drop and redelivers every unacknowledged message to another worker.
/// </summary>
public sealed class RabbitMqJobConsumer(
    RabbitMqConnection connection,
    IOptions<RabbitOptions> options,
    ILogger<RabbitMqJobConsumer> logger)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <param name="handler">Returns true to acknowledge, false to put the message back on the queue.</param>
    public async Task RunAsync(Func<CrawlJob, bool, CancellationToken, Task<bool>> handler, CancellationToken stoppingToken)
    {
        var conn = await connection.GetAsync(stoppingToken);
        await using var channel = await conn.CreateChannelAsync(cancellationToken: stoppingToken);
        await channel.BasicQosAsync(0, options.Value.Prefetch, global: false, cancellationToken: stoppingToken);

        var consumer = new AsyncEventingBasicConsumer(channel);
        consumer.ReceivedAsync += async (_, delivery) =>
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
        };

        await channel.BasicConsumeAsync(Topology.JobsQueue, autoAck: false, consumer, stoppingToken);
        logger.LogInformation("Consuming {Queue} with prefetch {Prefetch}", Topology.JobsQueue, options.Value.Prefetch);

        try
        {
            await Task.Delay(Timeout.Infinite, stoppingToken);
        }
        catch (OperationCanceledException)
        {
            // normal shutdown
        }
    }
}
