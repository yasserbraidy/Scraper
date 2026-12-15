using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Scraper.Application.Abstractions;
using Scraper.Application.Common;
using Scraper.Application.Features.Processing;
using Scraper.Domain.Common;
using Scraper.Domain.Crawling;
using Scraper.Domain.Entities;

namespace Scraper.Application.Features.Ai;

/// <summary>Run one queued AI job (chunk, embed, extract, reconcile) and say what the worker must do with the message.</summary>
public sealed record ProcessAiJobCommand(AiJob Job) : ICommand<JobDisposition>;

/// <summary>
/// One place that decides between "retry with backoff" and "dead-letter" for AI jobs, mirroring the crawl
/// <see cref="JobFailurePolicy"/>: transient failures back off with jitter (a provider Retry-After is a floor), permanent
/// failures and exhausted retries are recorded in <c>ai_dead_letters</c> and mirrored to the dead-letter queue.
/// </summary>
public sealed class AiJobFailurePolicy(
    IAiDeadLetterRepository deadLetters,
    IUnitOfWork uow,
    IOptions<AiOptions> options,
    TimeProvider clock,
    ILogger<AiJobFailurePolicy> logger)
{
    public async Task<JobDisposition> HandleAsync(AiJob job, string error, bool transient, TimeSpan? retryAfter, CancellationToken ct)
    {
        var o = options.Value;
        var attemptsUsed = job.Attempt + 1;

        if (!transient || attemptsUsed >= o.MaxAttempts)
        {
            var now = clock.GetUtcNow();
            var existing = await deadLetters.GetByKeyAsync(job.Key, ct);
            if (existing is null)
            {
                await deadLetters.AddAsync(AiDeadLetter.Create(job.Type, job.Key, JsonSerializer.Serialize(job), attemptsUsed, error, now), ct);
            }
            else
            {
                existing.Record(attemptsUsed, error, now);
            }

            await uow.SaveChangesAsync(ct);
            logger.LogWarning("AI job {Key} dead-lettered after {Attempts} attempt(s): {Error}", job.Key, attemptsUsed, error);
            return new JobDisposition.Dead(error);
        }

        var backoff = new BackoffPolicy(TimeSpan.FromSeconds(o.BackoffBaseSeconds), TimeSpan.FromSeconds(o.BackoffMaxSeconds), TimeSpan.FromMinutes(10));
        var delay = backoff.Compute(attemptsUsed, retryAfter);
        logger.LogInformation("AI job {Key} attempt {Attempt}/{Max} failed: {Error}. Retrying in {Delay:0.0}s", job.Key, attemptsUsed, o.MaxAttempts, error, delay.TotalSeconds);
        return new JobDisposition.Retry(delay, error);
    }
}

public sealed class ProcessAiJobHandler(
    IEnumerable<IAiJobHandler> handlers,
    AiJobFailurePolicy failures,
    ILogger<ProcessAiJobHandler> logger) : ICommandHandler<ProcessAiJobCommand, JobDisposition>
{
    public async Task<Result<JobDisposition>> Handle(ProcessAiJobCommand request, CancellationToken ct)
    {
        var job = request.Job;
        var handler = handlers.FirstOrDefault(h => h.Type == job.Type);
        if (handler is null)
        {
            return Result.Success(await failures.HandleAsync(job, $"No handler is registered for AI job type {job.Type}.", transient: false, null, ct));
        }

        try
        {
            await handler.HandleAsync(job, ct);
            return Result.Success<JobDisposition>(new JobDisposition.Completed());
        }
        catch (AiProviderException ex)
        {
            return Result.Success(await failures.HandleAsync(job, ex.Message, ex.Transient, ex.RetryAfter, ct));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "AI job {Key} crashed; applying the retry policy", job.Key);
            return Result.Success(await failures.HandleAsync(job, $"{ex.GetType().Name}: {ex.Message}", transient: true, null, ct));
        }
    }
}
