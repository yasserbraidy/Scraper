using FluentValidation;
using Scraper.Application.Abstractions;
using Scraper.Application.Common;
using Scraper.Domain.Common;
using Scraper.Domain.Entities;

namespace Scraper.Application.Features.Auth;

internal static class AuthIssuer
{
    public static async Task<AuthResult> IssueAsync(
        User user,
        ITokenService tokens,
        IRefreshTokenRepository refreshTokens,
        TimeProvider clock,
        CancellationToken ct,
        string? rotatedFromHash = null)
    {
        var now = clock.GetUtcNow();
        var refresh = tokens.GenerateRefreshToken();
        var entity = RefreshToken.Issue(user.Id, tokens.HashRefreshToken(refresh), now, tokens.RefreshTokenLifetime);
        await refreshTokens.AddAsync(entity, ct);
        var access = tokens.CreateAccessToken(user);
        return new AuthResult(access.Value, access.ExpiresInSeconds, refresh, entity.ExpiresAt, new UserDto(user.Id, user.Email, user.Role));
    }
}

public sealed record LoginCommand(string Email, string Password) : ICommand<AuthResult>;

public sealed class LoginValidator : AbstractValidator<LoginCommand>
{
    public LoginValidator()
    {
        RuleFor(c => c.Email).NotEmpty().MaximumLength(320);
        RuleFor(c => c.Password).NotEmpty().MaximumLength(256);
    }
}

public sealed class LoginHandler(
    IUserRepository users,
    IRefreshTokenRepository refreshTokens,
    IPasswordHasher hasher,
    ITokenService tokens,
    IUnitOfWork uow,
    TimeProvider clock) : ICommandHandler<LoginCommand, AuthResult>
{
    public async Task<Result<AuthResult>> Handle(LoginCommand request, CancellationToken ct)
    {
        var user = await users.GetByEmailAsync(request.Email.Trim().ToLowerInvariant(), ct);
        if (user is null || !user.IsActive || !hasher.Verify(user.PasswordHash, request.Password))
        {
            return Errors.Auth.InvalidCredentials;
        }

        var result = await AuthIssuer.IssueAsync(user, tokens, refreshTokens, clock, ct);
        await uow.SaveChangesAsync(ct);
        return result;
    }
}

/// <summary>Exchanges a refresh token for a new access token and a new refresh token; the old one is revoked (rotation).</summary>
public sealed record RefreshTokenCommand(string RefreshToken) : ICommand<AuthResult>;

public sealed class RefreshTokenHandler(
    IUserRepository users,
    IRefreshTokenRepository refreshTokens,
    ITokenService tokens,
    IUnitOfWork uow,
    TimeProvider clock) : ICommandHandler<RefreshTokenCommand, AuthResult>
{
    public async Task<Result<AuthResult>> Handle(RefreshTokenCommand request, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.RefreshToken))
        {
            return Errors.Auth.InvalidRefreshToken;
        }

        var now = clock.GetUtcNow();
        var hash = tokens.HashRefreshToken(request.RefreshToken);
        var stored = await refreshTokens.GetByHashAsync(hash, ct);
        if (stored is null || !stored.IsActive(now))
        {
            return Errors.Auth.InvalidRefreshToken;
        }

        var user = await users.GetByIdAsync(stored.UserId, ct);
        if (user is null || !user.IsActive)
        {
            return Errors.Auth.InvalidRefreshToken;
        }

        var result = await AuthIssuer.IssueAsync(user, tokens, refreshTokens, clock, ct);
        stored.Revoke(now, tokens.HashRefreshToken(result.RefreshToken));
        await uow.SaveChangesAsync(ct);
        return result;
    }
}

public sealed record LogoutCommand(string? RefreshToken) : ICommand;

public sealed class LogoutHandler(IRefreshTokenRepository refreshTokens, ITokenService tokens, IUnitOfWork uow, TimeProvider clock)
    : ICommandHandler<LogoutCommand>
{
    public async Task<Result> Handle(LogoutCommand request, CancellationToken ct)
    {
        if (!string.IsNullOrWhiteSpace(request.RefreshToken))
        {
            var stored = await refreshTokens.GetByHashAsync(tokens.HashRefreshToken(request.RefreshToken), ct);
            if (stored is not null)
            {
                stored.Revoke(clock.GetUtcNow());
                await uow.SaveChangesAsync(ct);
            }
        }

        return Result.Success();
    }
}

public sealed record GetCurrentUserQuery(Guid UserId) : IQuery<UserDto>;

public sealed class GetCurrentUserHandler(IUserRepository users) : IQueryHandler<GetCurrentUserQuery, UserDto>
{
    public async Task<Result<UserDto>> Handle(GetCurrentUserQuery request, CancellationToken ct)
    {
        var user = await users.GetByIdAsync(request.UserId, ct);
        return user is null ? Errors.Auth.UserNotFound : new UserDto(user.Id, user.Email, user.Role);
    }
}
