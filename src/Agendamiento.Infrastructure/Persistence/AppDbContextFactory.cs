using Agendamiento.Application.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Agendamiento.Infrastructure.Persistence;

/// <summary>
/// Creates one short-lived context per operation. The options (connection string + audit interceptor)
/// come from DI, so every context behaves like the scoped one, only with its own lifetime and tenant.
/// </summary>
public sealed class AppDbContextFactory(DbContextOptions<AppDbContext> options, ITenantContext tenant) : IAppDbContextFactory
{
    public IAppDbContext Create() => new AppDbContext(options, tenant);

    public IAppDbContext CreateForBusiness(int businessId) => new AppDbContext(options, new FixedTenant(businessId, tenant.TimeZone));

    private sealed class FixedTenant(int businessId, TimeZoneInfo timeZone) : ITenantContext
    {
        public int BusinessId => businessId;

        public TimeZoneInfo TimeZone => timeZone;
    }
}
