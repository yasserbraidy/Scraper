using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;

namespace Scraper.Api.Common;

public static class Policies
{
    /// <summary>Read-only access. Admins satisfy it too ("admins can call every viewer endpoint").</summary>
    public const string Viewer = "Viewer";

    /// <summary>Manage crawls and failed jobs.</summary>
    public const string Admin = "Admin";

    public static void Register(AuthorizationOptions options)
    {
        options.AddPolicy(Viewer, p => p.RequireAuthenticatedUser().RequireRole("viewer", "admin"));
        options.AddPolicy(Admin, p => p.RequireAuthenticatedUser().RequireRole("admin"));
    }
}

public static class ClaimsExtensions
{
    public static Guid GetUserId(this ClaimsPrincipal user) =>
        Guid.TryParse(user.FindFirstValue("sub") ?? user.FindFirstValue(ClaimTypes.NameIdentifier), out var id)
            ? id
            : throw new InvalidOperationException("The token has no valid subject claim.");
}
