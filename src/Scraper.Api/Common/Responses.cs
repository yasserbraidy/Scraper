using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Mvc;
using Scraper.Domain.Common;

namespace Scraper.Api.Common;

/// <summary>Uniform envelope for every API response, success or failure.</summary>
public class ApiResponse
{
    [JsonPropertyName("status")] public bool Status { get; init; }
    [JsonPropertyName("message")] public string? Message { get; init; }
    [JsonPropertyName("code")] public string? Code { get; init; }
    [JsonPropertyName("errors")] public IReadOnlyDictionary<string, string[]>? Errors { get; init; }
}

public sealed class ApiResponse<T> : ApiResponse
{
    [JsonPropertyName("payload")] public T? Payload { get; init; }
}

/// <summary>Maps a <see cref="Result"/> to an HTTP response. The only place error types become status codes.</summary>
public static class ResultExtensions
{
    public static IActionResult ToActionResult(this ControllerBase controller, Result result, string? message = null) =>
        result.IsSuccess
            ? controller.Ok(new ApiResponse { Status = true, Message = message ?? "OK" })
            : controller.Failure(result.Error);

    public static IActionResult ToActionResult<T>(this ControllerBase controller, Result<T> result, string? message = null) =>
        result.IsSuccess
            ? controller.Ok(new ApiResponse<T> { Status = true, Message = message ?? "OK", Payload = result.Value })
            : controller.Failure(result.Error);

    public static IActionResult Failure(this ControllerBase controller, Error error)
    {
        var status = error.Type switch
        {
            ErrorType.Validation => StatusCodes.Status422UnprocessableEntity,
            ErrorType.NotFound => StatusCodes.Status404NotFound,
            ErrorType.Conflict => StatusCodes.Status409Conflict,
            ErrorType.Unauthorized => StatusCodes.Status401Unauthorized,
            ErrorType.Forbidden => StatusCodes.Status403Forbidden,
            _ => StatusCodes.Status500InternalServerError
        };

        return controller.StatusCode(status, new ApiResponse
        {
            Status = false,
            Message = error.Message,
            Code = error.Code,
            Errors = error.FieldErrors
        });
    }
}
