using System.Globalization;
using System.Security.Claims;
using Agendamiento.Application.Abstractions;
using Agendamiento.Domain.Entities;
using Agendamiento.Infrastructure.Identity;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Server.Circuits;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Agendamiento.Web.Tenancy;

/// <summary>
/// The signed-in user and their business, for both kinds of request:
/// HTTP requests (SSR, prerender) fill it from <see cref="HttpContext.User"/> in a middleware;
/// Blazor Server circuits fill it from the <see cref="AuthenticationStateProvider"/> in <see cref="UserCircuitHandler"/>,
/// because HttpContext is not available inside a circuit.
/// The business always comes from the claims, never from the URL or a form field (prevents IDOR).
/// </summary>
public sealed class UserContext : ITenantContext, ICurrentUser
{
    private static readonly TimeZoneInfo DefaultTimeZone = TimeZoneInfo.FindSystemTimeZoneById(Business.DefaultTimeZoneId);

    private ClaimsPrincipal _user = new(new ClaimsIdentity());

    public int BusinessId => ReadInt(AppClaimTypes.BusinessId) ?? 0;

    public TimeZoneInfo TimeZone =>
        _user.FindFirstValue(AppClaimTypes.BusinessTimeZone) is { Length: > 0 } tz && TimeZoneInfo.TryFindSystemTimeZoneById(tz, out var zone)
            ? zone
            : DefaultTimeZone;

    public string? UserId => _user.FindFirstValue(ClaimTypes.NameIdentifier);

    public string? UserName => _user.Identity?.IsAuthenticated == true ? _user.Identity.Name : null;

    public bool IsAdmin => _user.IsInRole(Roles.Admin);

    public int? ProfessionalId => ReadInt(AppClaimTypes.ProfessionalId);

    public void SetUser(ClaimsPrincipal user) => _user = user;

    private int? ReadInt(string claim) =>
        int.TryParse(_user.FindFirstValue(claim), NumberStyles.None, CultureInfo.InvariantCulture, out var value) ? value : null;
}

/// <summary>Keeps <see cref="UserContext"/> in sync with the circuit's authentication state.</summary>
public sealed class UserCircuitHandler(AuthenticationStateProvider authenticationStateProvider, UserContext userContext)
    : CircuitHandler, IDisposable
{
    public override async Task OnCircuitOpenedAsync(Circuit circuit, CancellationToken cancellationToken)
    {
        authenticationStateProvider.AuthenticationStateChanged += OnChanged;
        userContext.SetUser((await authenticationStateProvider.GetAuthenticationStateAsync()).User);
    }

    public void Dispose() => authenticationStateProvider.AuthenticationStateChanged -= OnChanged;

    private void OnChanged(Task<AuthenticationState> task) =>
        _ = task.ContinueWith(t => userContext.SetUser(t.Result.User), TaskScheduler.Default);
}

/// <summary>Adds business id, time zone, professional id and full name to the cookie at sign-in (no DB hit per request).</summary>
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

            // The tenant filter is off here (no tenant yet), so the business is checked explicitly.
            var professionalId = await db.Professionals
                .IgnoreQueryFilters()
                .Where(p => p.UserId == user.Id && p.BusinessId == businessId)
                .Select(p => (int?)p.Id)
                .FirstOrDefaultAsync();
            if (professionalId is { } pid)
            {
                identity.AddClaim(new Claim(AppClaimTypes.ProfessionalId, pid.ToString(CultureInfo.InvariantCulture)));
            }
        }

        return identity;
    }
}
