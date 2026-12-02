using Agendamiento.Application.Abstractions;
using Agendamiento.Domain.Enums;
using Agendamiento.Infrastructure.Identity;
using Agendamiento.Infrastructure.Persistence;
using Agendamiento.Infrastructure.Persistence.Seed;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Agendamiento.IntegrationTests;

[Collection(SqlServerCollection.Name)]
public class DemoSeedTests(SqlServerFixture fixture)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Seed_is_idempotent_and_never_creates_overlapping_active_appointments()
    {
        await using var provider = BuildServices();

        for (var run = 0; run < 2; run++)
        {
            await using var scope = provider.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<DemoDataSeeder>().SeedAsync("Demo.Prueba.2026", Ct);
        }

        await using var db = fixture.CreateContext(businessId: 0);
        var business = await db.Businesses.SingleAsync(b => b.Slug == DemoDataSeeder.BusinessSlug, Ct);
        var all = db.Appointments.IgnoreQueryFilters([AppDbContext.TenantFilter]).Where(a => a.BusinessId == business.Id);

        Assert.Equal(3, await db.Professionals.IgnoreQueryFilters([AppDbContext.TenantFilter]).CountAsync(p => p.BusinessId == business.Id, Ct));
        Assert.Equal(6, await db.Services.IgnoreQueryFilters([AppDbContext.TenantFilter]).CountAsync(s => s.BusinessId == business.Id, Ct));
        Assert.True(await all.CountAsync(Ct) > 300);
        Assert.True(await all.AnyAsync(a => a.Status == AppointmentStatus.NoShow, Ct));
        Assert.True(await all.AnyAsync(a => a.Status == AppointmentStatus.Completed, Ct));
        Assert.True(await all.AnyAsync(a => a.Status == AppointmentStatus.Confirmed, Ct));

        // Same overlap rule as the SP, checked with a self join over the seeded data.
        var overlaps = await db.Database.SqlQuery<int>(
            $"""
            SELECT COUNT(*) AS Value
            FROM booking.Appointment AS a
            JOIN booking.Appointment AS b
              ON b.BusinessId = a.BusinessId AND b.ProfessionalId = a.ProfessionalId AND b.Id > a.Id
             AND b.StartsAt < a.BlockedUntil AND b.BlockedUntil > a.StartsAt
            WHERE a.BusinessId = {business.Id} AND a.Status IN (0, 1) AND b.Status IN (0, 1)
            """).SingleAsync(Ct);
        Assert.Equal(0, overlaps);

        var users = provider.GetRequiredService<IServiceScopeFactory>().CreateScope().ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var admin = await users.FindByEmailAsync(DemoDataSeeder.AdminEmail);
        Assert.NotNull(admin);
        Assert.True(await users.IsInRoleAsync(admin, Roles.Admin));
        Assert.Equal(business.Id, admin.BusinessId);
    }

    private ServiceProvider BuildServices()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton(TimeProvider.System);
        services.AddScoped(_ => fixture.CreateContext(businessId: 0));
        services.AddIdentityCore<ApplicationUser>(o => o.Stores.SchemaVersion = IdentitySchemaVersions.Version3)
            .AddRoles<IdentityRole>()
            .AddEntityFrameworkStores<AppDbContext>();
        services.AddScoped<DemoDataSeeder>();
        return services.BuildServiceProvider();
    }
}
