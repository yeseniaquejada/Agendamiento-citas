using Agendamiento.Domain.Entities;
using Agendamiento.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Agendamiento.Infrastructure.Persistence.Configurations;

internal static class Sql
{
    public const string ColorHexCheck =
        "LIKE '#[0-9A-Fa-f][0-9A-Fa-f][0-9A-Fa-f][0-9A-Fa-f][0-9A-Fa-f][0-9A-Fa-f]'";
}

internal sealed class BusinessConfiguration : IEntityTypeConfiguration<Business>
{
    public void Configure(EntityTypeBuilder<Business> b)
    {
        b.ToTable("Business", "tenancy", t =>
        {
            t.HasCheckConstraint("CK_Business_BufferMinutes", "[BufferMinutes] BETWEEN 0 AND 120");
            t.HasCheckConstraint("CK_Business_SlotIntervalMinutes", "[SlotIntervalMinutes] IN (5, 10, 15, 20, 30, 60)");
            t.HasCheckConstraint("CK_Business_CancellationNoticeMinutes", "[CancellationNoticeMinutes] >= 0");
            t.HasCheckConstraint("CK_Business_MinBookingNoticeMinutes", "[MinBookingNoticeMinutes] >= 0");
            t.HasCheckConstraint("CK_Business_MaxAdvanceDays", "[MaxAdvanceDays] BETWEEN 1 AND 365");
            // Binary collation so [a-z] means lowercase ASCII only.
            t.HasCheckConstraint("CK_Business_Slug", "LEN([Slug]) >= 3 AND [Slug] COLLATE Latin1_General_BIN2 NOT LIKE '%[^a-z0-9-]%'");
        });

        b.Property(x => x.Name).HasMaxLength(120);
        b.Property(x => x.Slug).HasMaxLength(80).IsUnicode(false);
        b.Property(x => x.TimeZoneId).HasMaxLength(64).IsUnicode(false);
        b.Property(x => x.Phone).HasMaxLength(16).IsUnicode(false);
        b.Property(x => x.Email).HasMaxLength(254).IsUnicode(false);

        b.HasIndex(x => x.Slug).IsUnique().HasDatabaseName("UX_Business_Slug");
    }
}

internal sealed class ProfessionalConfiguration : IEntityTypeConfiguration<Professional>
{
    public void Configure(EntityTypeBuilder<Professional> b)
    {
        b.ToTable("Professional", "catalog", t =>
            t.HasCheckConstraint("CK_Professional_ColorHex", "[ColorHex] " + Sql.ColorHexCheck));

        b.Property(x => x.DisplayName).HasMaxLength(80);
        b.Property(x => x.ColorHex).HasMaxLength(7).IsFixedLength().IsUnicode(false);

        // Yesenia Quejada Rojas - Claude — 02/12/2026: multi-tenant integrity lives in the database, not only in code.
        // Target of the composite foreign keys (BusinessId, ProfessionalId): a row can only point
        // to a professional of its own business, enforced by the database.
        b.HasAlternateKey(x => new { x.BusinessId, x.Id }).HasName("UQ_Professional_BusinessId_Id");

        b.HasOne(x => x.Business).WithMany().HasForeignKey(x => x.BusinessId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<ApplicationUser>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.SetNull);
        b.HasIndex(x => x.UserId).IsUnique().HasDatabaseName("UX_Professional_UserId");
    }
}

internal sealed class ServiceConfiguration : IEntityTypeConfiguration<Service>
{
    public void Configure(EntityTypeBuilder<Service> b)
    {
        b.ToTable("Service", "catalog", t =>
        {
            t.HasCheckConstraint("CK_Service_DurationMinutes", "[DurationMinutes] BETWEEN 5 AND 480 AND [DurationMinutes] % 5 = 0");
            t.HasCheckConstraint("CK_Service_PriceCop", "[PriceCop] >= 0");
            t.HasCheckConstraint("CK_Service_ColorHex", "[ColorHex] " + Sql.ColorHexCheck);
        });

        b.Property(x => x.Name).HasMaxLength(80);
        b.Property(x => x.PriceCop).HasPrecision(12, 0);
        b.Property(x => x.ColorHex).HasMaxLength(7).IsFixedLength().IsUnicode(false);

        b.HasAlternateKey(x => new { x.BusinessId, x.Id }).HasName("UQ_Service_BusinessId_Id");
        b.HasIndex(x => new { x.BusinessId, x.Name }).IsUnique().HasDatabaseName("UX_Service_BusinessId_Name");
        b.HasOne<Business>().WithMany().HasForeignKey(x => x.BusinessId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class ProfessionalServiceConfiguration : IEntityTypeConfiguration<ProfessionalService>
{
    public void Configure(EntityTypeBuilder<ProfessionalService> b)
    {
        b.ToTable("ProfessionalService", "catalog");
        b.HasKey(x => new { x.BusinessId, x.ProfessionalId, x.ServiceId });

        b.HasOne(x => x.Professional).WithMany(p => p.Services)
            .HasForeignKey(x => new { x.BusinessId, x.ProfessionalId })
            .HasPrincipalKey(p => new { p.BusinessId, p.Id })
            .OnDelete(DeleteBehavior.Cascade);

        b.HasOne(x => x.Service).WithMany(s => s.Professionals)
            .HasForeignKey(x => new { x.BusinessId, x.ServiceId })
            .HasPrincipalKey(s => new { s.BusinessId, s.Id })
            .OnDelete(DeleteBehavior.Cascade);
    }
}
