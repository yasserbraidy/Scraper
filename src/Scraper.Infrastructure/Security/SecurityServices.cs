using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using Scraper.Application.Abstractions;
using Scraper.Domain.Entities;
using Scraper.Domain.Enums;

namespace Scraper.Infrastructure.Security;

public sealed class PasswordHasherAdapter : Application.Abstractions.IPasswordHasher
{
    private readonly PasswordHasher<string> _hasher = new();

    public string Hash(string password) => _hasher.HashPassword(string.Empty, password);

    public bool Verify(string hash, string password) =>
        _hasher.VerifyHashedPassword(string.Empty, hash, password) is not PasswordVerificationResult.Failed;
}

public sealed class JwtTokenService(IOptions<JwtOptions> options, TimeProvider clock) : ITokenService
{
    public const string AdminRole = "admin";
    public const string ViewerRole = "viewer";

    public TimeSpan RefreshTokenLifetime => TimeSpan.FromDays(options.Value.RefreshTokenDays);

    public static string RoleClaim(UserRole role) => role == UserRole.Admin ? AdminRole : ViewerRole;

    public AccessToken CreateAccessToken(User user)
    {
        var o = options.Value;
        var now = clock.GetUtcNow();
        var lifetime = TimeSpan.FromMinutes(o.AccessTokenMinutes);

        var claims = new[]
        {
            new Claim(JwtRegisteredClaimNames.Sub, user.Id.ToString()),
            new Claim(JwtRegisteredClaimNames.Email, user.Email),
            new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString("N")),
            new Claim("role", RoleClaim(user.Role))
        };

        var token = new JwtSecurityToken(
            o.Issuer,
            o.Audience,
            claims,
            notBefore: now.UtcDateTime,
            expires: (now + lifetime).UtcDateTime,
            signingCredentials: new SigningCredentials(SigningKey(o), SecurityAlgorithms.HmacSha256));

        return new AccessToken(new JwtSecurityTokenHandler().WriteToken(token), (int)lifetime.TotalSeconds);
    }

    public string GenerateRefreshToken() => Base64UrlEncoder.Encode(RandomNumberGenerator.GetBytes(48));

    public string HashRefreshToken(string token) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    public static SymmetricSecurityKey SigningKey(JwtOptions options)
    {
        if (options.Key.Length < 32)
        {
            throw new InvalidOperationException("Jwt:Key must be at least 32 characters. Set it through the environment.");
        }

        return new SymmetricSecurityKey(Encoding.UTF8.GetBytes(options.Key));
    }
}
