using Scraper.Domain.Common;

namespace Scraper.Application.Common;

/// <summary>Stable, machine-readable error catalogue. Codes are part of the API contract.</summary>
public static class Errors
{
    public static class Validation
    {
        public static Error Failed(IReadOnlyDictionary<string, string[]> fields) =>
            Error.Validation("Validation.Failed", "One or more fields are invalid.", fields);
    }

    public static class Auth
    {
        public static readonly Error InvalidCredentials = Error.Unauthorized("Auth.InvalidCredentials", "Invalid email or password.");
        public static readonly Error InvalidRefreshToken = Error.Unauthorized("Auth.InvalidRefreshToken", "The refresh token is invalid or expired.");
        public static readonly Error UserNotFound = Error.NotFound("Auth.UserNotFound", "User not found.");
    }

    public static class Sites
    {
        public static Error NotFound(string key) => Error.NotFound("Site.NotFound", $"Site '{key}' is not configured.");
    }

    public static class Crawls
    {
        public static readonly Error NotFound = Error.NotFound("Crawl.NotFound", "Crawl not found.");
        public static Error AlreadyRunning(string site) =>
            Error.Conflict("Crawl.AlreadyRunning", $"A crawl of '{site}' is already running.");
    }

    public static class Documents
    {
        public static readonly Error NotFound = Error.NotFound("Document.NotFound", "Document not found.");
        public static readonly Error VersionNotFound = Error.NotFound("Document.VersionNotFound", "Version not found.");
        public static readonly Error RawNotFound = Error.NotFound("Document.RawNotFound", "No raw page was stored for this document.");
    }

    public static class DeadLetters
    {
        public static readonly Error NotFound = Error.NotFound("DeadLetter.NotFound", "Dead-letter job not found.");
        public static readonly Error AlreadyRetried = Error.Conflict("DeadLetter.AlreadyRetried", "This job was already retried.");
    }

    public static class Robots
    {
        public static readonly Error Unavailable = Error.Failure("Robots.Unavailable", "robots.txt could not be retrieved.");
    }
}
