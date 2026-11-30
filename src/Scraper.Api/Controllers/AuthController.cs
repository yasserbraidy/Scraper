using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using Scraper.Api.Common;
using Scraper.Application.Features.Auth;
using Scraper.Infrastructure;

namespace Scraper.Api.Controllers;

public sealed record LoginRequest(string Email, string Password);

/// <summary>What the browser receives: the refresh token itself never appears in the body (it is an HttpOnly cookie).</summary>
public sealed record AccessTokenResponse(string AccessToken, int ExpiresInSeconds, UserDto User);

[ApiController]
[Route("api/v1/auth")]
public sealed class AuthController(ISender sender, IOptions<JwtOptions> jwt, IHostEnvironment env) : ControllerBase
{
    private const string RefreshCookie = "refresh_token";

    /// <summary>Sign in with email and password. Sets the refresh-token cookie.</summary>
    [HttpPost("login")]
    [AllowAnonymous]
    [ProducesResponseType<ApiResponse<AccessTokenResponse>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Login([FromBody] LoginRequest request, CancellationToken ct) =>
        ToTokenResponse(await sender.Send(new LoginCommand(request.Email, request.Password), ct));

    /// <summary>Exchange the refresh cookie for a new access token. The refresh token is rotated.</summary>
    [HttpPost("refresh")]
    [AllowAnonymous]
    [ProducesResponseType<ApiResponse<AccessTokenResponse>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Refresh(CancellationToken ct)
    {
        var token = Request.Cookies[RefreshCookie];
        var result = await sender.Send(new RefreshTokenCommand(token ?? string.Empty), ct);
        if (result.IsFailure)
        {
            Response.Cookies.Delete(RefreshCookie, CookieOptions(DateTimeOffset.UnixEpoch));
        }

        return ToTokenResponse(result);
    }

    /// <summary>Revoke the refresh token and clear the cookie.</summary>
    [HttpPost("logout")]
    [AllowAnonymous]
    public async Task<IActionResult> Logout(CancellationToken ct)
    {
        await sender.Send(new LogoutCommand(Request.Cookies[RefreshCookie]), ct);
        Response.Cookies.Delete(RefreshCookie, CookieOptions(DateTimeOffset.UnixEpoch));
        return Ok(new ApiResponse { Status = true, Message = "Signed out" });
    }

    /// <summary>The signed-in user.</summary>
    [HttpGet("me")]
    [Authorize(Policy = Policies.Viewer)]
    public async Task<IActionResult> Me(CancellationToken ct) =>
        this.ToActionResult(await sender.Send(new GetCurrentUserQuery(User.GetUserId()), ct));

    private IActionResult ToTokenResponse(Scraper.Domain.Common.Result<AuthResult> result)
    {
        if (result.IsFailure)
        {
            return this.Failure(result.Error);
        }

        var auth = result.Value;
        Response.Cookies.Append(RefreshCookie, auth.RefreshToken, CookieOptions(auth.RefreshExpiresAt));
        return this.ToActionResult(
            Scraper.Domain.Common.Result.Success(new AccessTokenResponse(auth.AccessToken, auth.ExpiresInSeconds, auth.User)));
    }

    private CookieOptions CookieOptions(DateTimeOffset expires) => new()
    {
        HttpOnly = true,
        Secure = !env.IsDevelopment() || Request.IsHttps,
        SameSite = SameSiteMode.Strict,
        Path = "/api/v1/auth",
        Expires = expires
    };
}
