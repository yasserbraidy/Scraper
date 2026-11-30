using Scraper.Domain.Entities;

namespace Scraper.Application.Abstractions;

public interface IPasswordHasher
{
    string Hash(string password);
    bool Verify(string hash, string password);
}

public sealed record AccessToken(string Value, int ExpiresInSeconds);

public interface ITokenService
{
    AccessToken CreateAccessToken(User user);
    TimeSpan RefreshTokenLifetime { get; }

    /// <summary>A new opaque, URL-safe random refresh token.</summary>
    string GenerateRefreshToken();

    /// <summary>SHA-256 hex of a refresh token; only this is stored.</summary>
    string HashRefreshToken(string token);
}
