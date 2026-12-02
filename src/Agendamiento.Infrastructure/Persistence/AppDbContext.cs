using System.Reflection;
using Agendamiento.Application.Abstractions;
using Agendamiento.Domain.Common;
using Agendamiento.Domain.Entities;
using Agendamiento.Domain.Enums;
using Agendamiento.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace Agendamiento.Infrastructure.Persistence;

public sealed class AppDbContext(DbContextOptions<AppDbContext> options, ITenantContext tenant)
    : IdentityDbContext<ApplicationUser>(options), IAppDbContext
{
    /// <summary>Name of the multi-tenant query filter. Disable it one query at a time with IgnoreQueryFilters([TenantFilter]).</summary>
    public const string TenantFilter = "Tenant";

    private static readonly MethodInfo SetTenantFilterMethod =
        typeof(AppDbContext).GetMethod(nameof(SetTenantFilter), BindingFlags.NonPublic | BindingFlags.Instance)!;

    public DbSet<Business> Businesses => Set<Business>();

    public DbSet<Professional> Professionals => Set<Professional>();

    public DbSet<Service> Services => Set<Service>();

    public DbSet<ProfessionalService> ProfessionalServices => Set<ProfessionalService>();

    public DbSet<WorkingHours> WorkingHours => Set<WorkingHours>();

    public DbSet<BreakTime> BreakTimes => Set<BreakTime>();

    public DbSet<TimeOff> TimeOffs => Set<TimeOff>();

    public DbSet<Holiday> Holidays => Set<Holiday>();

    public DbSet<Customer> Customers => Set<Customer>();

    public DbSet<Appointment> Appointments => Set<Appointment>();

    public DbSet<AppointmentAudit> AppointmentAudits => Set<AppointmentAudit>();

    public DbSet<NotificationLog> NotificationLogs => Set<NotificationLog>();

    public ActorType? ActorTypeOverride { get; set; }

    /// <summary>Read by the query filter on every query; EF Core turns it into a SQL parameter.</summary>
    internal int CurrentBusinessId => tenant.BusinessId;

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);
        ConfigureIdentityTables(builder);

        foreach (var entityType in builder.Model.GetEntityTypes()
                     .Where(t => typeof(ITenantOwned).IsAssignableFrom(t.ClrType) && t.BaseType is null)
                     .ToList())
        {
            SetTenantFilterMethod.MakeGenericMethod(entityType.ClrType).Invoke(this, [builder]);
        }
    }

    // Yesenia Quejada Rojas - Claude — 02/12/2026: named filter (EF Core 10) so a single query can disable it
    // without losing other filters; tenant 0 sees nothing (safe default).
    private void SetTenantFilter<TEntity>(ModelBuilder builder)
        where TEntity : class, ITenantOwned =>
        builder.Entity<TEntity>().HasQueryFilter(TenantFilter, e => e.BusinessId == CurrentBusinessId);

    private static void ConfigureIdentityTables(ModelBuilder builder)
    {
        const string schema = "auth";

        builder.Entity<ApplicationUser>(b =>
        {
            b.ToTable("Users", schema);
            b.Property(u => u.FullName).HasMaxLength(120);
            b.HasOne<Business>().WithMany().HasForeignKey(u => u.BusinessId).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<IdentityRole>(b =>
        {
            b.ToTable("Roles", schema);
            b.HasData(
                new IdentityRole { Id = Identity.Roles.AdminId, Name = Identity.Roles.Admin, NormalizedName = "ADMIN", ConcurrencyStamp = "b1c3c2f4-0001-4c7e-9d1e-6a1f00000001" },
                new IdentityRole { Id = Identity.Roles.ProfessionalId, Name = Identity.Roles.Professional, NormalizedName = "PROFESSIONAL", ConcurrencyStamp = "b1c3c2f4-0002-4c7e-9d1e-6a1f00000002" });
        });
        builder.Entity<IdentityUserRole<string>>().ToTable("UserRoles", schema);
        builder.Entity<IdentityUserClaim<string>>().ToTable("UserClaims", schema);
        builder.Entity<IdentityUserLogin<string>>().ToTable("UserLogins", schema);
        builder.Entity<IdentityRoleClaim<string>>().ToTable("RoleClaims", schema);
        builder.Entity<IdentityUserToken<string>>().ToTable("UserTokens", schema);
        builder.Entity<IdentityUserPasskey<string>>().ToTable("UserPasskeys", schema);
    }
}
