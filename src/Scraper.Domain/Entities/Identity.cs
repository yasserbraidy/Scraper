using Scraper.Domain.Common;
using Scraper.Domain.Enums;

namespace Scraper.Domain.Entities;

public sealed class User : Entity
{
    private User() { }

    public string Email { get; private set; } = string.Empty;
    public string PasswordHash { get; private set; } = string.Empty;
    public UserRole Role { get; private set; }
    public bool IsActive { get; private set; } = true;
    public DateTimeOffset CreatedAt { get; private set; }

    public static User Create(string email, string passwordHash, UserRole role, DateTimeOffset now) => new()
    {
        Email = email.Trim().ToLowerInvariant(),
        PasswordHash = passwordHash,
        Role = role,
        CreatedAt = now
    };

    public void SetPasswordHash(string passwordHash) => PasswordHash = passwordHash;
}

/// <summary>A rotating refresh token. Only the SHA-256 of the token is stored.</summary>
public sealed class RefreshToken : Entity
{
    private RefreshToken() { }

    public Guid UserId { get; private set; }
    public string TokenHash { get; private set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset ExpiresAt { get; private set; }
    public DateTimeOffset? RevokedAt { get; private set; }
    public string? ReplacedByHash { get; private set; }

    public static RefreshToken Issue(Guid userId, string tokenHash, DateTimeOffset now, TimeSpan lifetime) => new()
    {
        UserId = userId,
        TokenHash = tokenHash,
        CreatedAt = now,
        ExpiresAt = now + lifetime
    };

    public bool IsActive(DateTimeOffset now) => RevokedAt is null && ExpiresAt > now;

    public void Revoke(DateTimeOffset now, string? replacedByHash = null)
    {
        RevokedAt ??= now;
        ReplacedByHash = replacedByHash;
    }
}
