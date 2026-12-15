using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using Scraper.Application.Abstractions;
using Scraper.Application.Common;

namespace Scraper.Infrastructure.Messaging;

/// <summary>
/// Consumes <see cref="Topology.AiQueue"/> with manual acknowledgements, the same contract as the crawl consumer: the message
/// is acknowledged only after the handler finished or handed the job to a retry / dead-letter queue, so a worker that dies
/// mid-job has its message redelivered to another worker (AI jobs are idempotent).
/// </summary>
public sealed class RabbitMqAiJobConsumer(RabbitMqConnection connection, IOptions<AiOptions> options, ILogger<RabbitMqAiJobConsumer> logger)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task RunAsync(Func<AiJob, bool, CancellationToken, Task<bool>> handler, CancellationToken stoppingToken)
    {
        var conn = await connection.GetAsync(stoppingToken);
        var prefetch = Math.Max((ushort)1, options.Value.Prefetch);
        await using var channel = await conn.CreateChannelAsync(
            new CreateChannelOptions(false, false, consumerDispatchConcurrency: prefetch), stoppingToken);
        await channel.BasicQosAsync(0, prefetch, global: false, cancellationToken: stoppingToken);

        var consumer = new AsyncEventingBasicConsumer(channel);
        consumer.ReceivedAsync += (_, delivery) => HandleAsync(channel, delivery, handler, stoppingToken);
        await channel.BasicConsumeAsync(Topology.AiQueue, autoAck: false, consumer, stoppingToken);
        logger.LogInformation("Consuming {Queue} with prefetch {Prefetch}", Topology.AiQueue, prefetch);

        try
        {
            await Task.Delay(Timeout.Infinite, stoppingToken);
        }
        catch (OperationCanceledException)
        {
            // normal shutdown
        }
    }

    private async Task HandleAsync(IChannel channel, BasicDeliverEventArgs delivery, Func<AiJob, bool, CancellationToken, Task<bool>> handler, CancellationToken stoppingToken)
    {
        AiJob? job;
        try
        {
            job = JsonSerializer.Deserialize<AiJob>(delivery.Body.Span, Json);
        }
        catch (JsonException ex)
        {
            logger.LogError(ex, "Discarding a malformed AI job message");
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
            return;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Unhandled error for AI job {Key}; returning the message to the queue", job.Key);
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
                await Task.Delay(TimeSpan.FromSeconds(2), CancellationToken.None);
                await channel.BasicNackAsync(delivery.DeliveryTag, false, requeue: true, CancellationToken.None);
            }
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Could not acknowledge AI job {Key}; it will be redelivered", job.Key);
        }
    }
}
