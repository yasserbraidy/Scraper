using Scraper.Domain.Enums;

namespace Scraper.Application.Features.Auth;

public sealed record UserDto(Guid Id, string Email, UserRole Role);

/// <summary>Result of login / refresh. The refresh token goes to an HttpOnly cookie, never into the JSON body.</summary>
public sealed record AuthResult(string AccessToken, int ExpiresInSeconds, string RefreshToken, DateTimeOffset RefreshExpiresAt, UserDto User);
