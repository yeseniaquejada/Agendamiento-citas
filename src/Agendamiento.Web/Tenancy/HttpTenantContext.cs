using System.Globalization;
using System.Security.Claims;
using Agendamiento.Application.Abstractions;
using Agendamiento.Domain.Entities;
using Agendamiento.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Agendamiento.Web.Tenancy;

/// <summary>
/// Panel tenant: read from the signed-in user's claims, never from the URL or a form field (prevents IDOR).
/// Without a signed-in user BusinessId is 0 and the "Tenant" filter returns nothing.
/// The public booking page (phase 2) resolves the tenant from the slug instead.
/// </summary>
public sealed class HttpTenantContext(IHttpContextAccessor accessor) : ITenantContext
{
    private static readonly TimeZoneInfo DefaultTimeZone = TimeZoneInfo.FindSystemTimeZoneById(Business.DefaultTimeZoneId);

    public int BusinessId =>
        int.TryParse(User?.FindFirstValue(AppClaimTypes.BusinessId), NumberStyles.None, CultureInfo.InvariantCulture, out var id) ? id : 0;

    public TimeZoneInfo TimeZone =>
        User?.FindFirstValue(AppClaimTypes.BusinessTimeZone) is { Length: > 0 } tz && TimeZoneInfo.TryFindSystemTimeZoneById(tz, out var zone)
            ? zone
            : DefaultTimeZone;

    private ClaimsPrincipal? User => accessor.HttpContext?.User;
}

public sealed class HttpCurrentUser(IHttpContextAccessor accessor) : ICurrentUser
{
    public string? UserId => accessor.HttpContext?.User.FindFirstValue(ClaimTypes.NameIdentifier);

    public string? UserName => accessor.HttpContext?.User.Identity?.Name;
}

/// <summary>Adds business id, business time zone and full name to the cookie at sign-in (no DB hit per request).</summary>
public sealed class AppClaimsPrincipalFactory(
    UserManager<ApplicationUser> userManager,
    RoleManager<IdentityRole> roleManager,
    IOptions<IdentityOptions> options,
    Infrastructure.Persistence.AppDbContext db)
    : UserClaimsPrincipalFactory<ApplicationUser, IdentityRole>(userManager, roleManager, options)
{
    protected override async Task<ClaimsIdentity> GenerateClaimsAsync(ApplicationUser user)
    {
        var identity = await base.GenerateClaimsAsync(user);
        identity.AddClaim(new Claim(AppClaimTypes.FullName, user.FullName));

        if (user.BusinessId is { } businessId)
        {
            identity.AddClaim(new Claim(AppClaimTypes.BusinessId, businessId.ToString(CultureInfo.InvariantCulture)));
            var timeZoneId = await db.Businesses
                .Where(b => b.Id == businessId)
                .Select(b => b.TimeZoneId)
                .FirstOrDefaultAsync();
            identity.AddClaim(new Claim(AppClaimTypes.BusinessTimeZone, timeZoneId ?? Business.DefaultTimeZoneId));
        }

        return identity;
    }
}
