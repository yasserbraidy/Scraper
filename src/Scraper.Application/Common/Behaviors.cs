using System.Diagnostics;
using FluentValidation;
using MediatR;
using Microsoft.Extensions.Logging;
using Scraper.Domain.Common;

namespace Scraper.Application.Common;

/// <summary>Runs every FluentValidation validator for the request; failures become a Result, not an exception.</summary>
public sealed class ValidationBehavior<TRequest, TResponse>(IEnumerable<IValidator<TRequest>> validators)
    : IPipelineBehavior<TRequest, TResponse>
    where TRequest : notnull
    where TResponse : Result
{
    public async Task<TResponse> Handle(TRequest request, RequestHandlerDelegate<TResponse> next, CancellationToken cancellationToken)
    {
        var failures = new List<FluentValidation.Results.ValidationFailure>();
        var context = new ValidationContext<TRequest>(request);
        foreach (var validator in validators)
        {
            failures.AddRange((await validator.ValidateAsync(context, cancellationToken)).Errors);
        }

        if (failures.Count == 0)
        {
            return await next();
        }

        var fields = failures
            .GroupBy(f => char.ToLowerInvariant(f.PropertyName[0]) + f.PropertyName[1..])
            .ToDictionary(g => g.Key, g => g.Select(f => f.ErrorMessage).Distinct().ToArray());

        var error = Errors.Validation.Failed(fields);
        // TResponse is Result or Result<T>; both expose a static Failure(Error) we can reach reflectively once.
        return (TResponse)FailureFactory<TResponse>.Create(error);
    }
}

internal static class FailureFactory<TResponse>
    where TResponse : Result
{
    private static readonly Func<Error, Result> Factory = Build();

    public static Result Create(Error error) => Factory(error);

    private static Func<Error, Result> Build()
    {
        if (typeof(TResponse) == typeof(Result))
        {
            return Result.Failure;
        }

        var method = typeof(TResponse).GetMethod(nameof(Result.Failure), [typeof(Error)])!;
        return error => (Result)method.Invoke(null, [error])!;
    }
}

/// <summary>Logs request name, outcome and duration. Failures are logged at warning with their error code.</summary>
public sealed class LoggingBehavior<TRequest, TResponse>(ILogger<LoggingBehavior<TRequest, TResponse>> logger)
    : IPipelineBehavior<TRequest, TResponse>
    where TRequest : notnull
    where TResponse : Result
{
    public async Task<TResponse> Handle(TRequest request, RequestHandlerDelegate<TResponse> next, CancellationToken cancellationToken)
    {
        var started = Stopwatch.GetTimestamp();
        var response = await next();
        var elapsed = Stopwatch.GetElapsedTime(started).TotalMilliseconds;

        if (response.IsSuccess)
        {
            logger.LogDebug("{Request} succeeded in {Elapsed:0} ms", typeof(TRequest).Name, elapsed);
        }
        else
        {
            logger.LogWarning("{Request} failed with {ErrorCode} in {Elapsed:0} ms", typeof(TRequest).Name, response.Error.Code, elapsed);
        }

        return response;
    }
}
