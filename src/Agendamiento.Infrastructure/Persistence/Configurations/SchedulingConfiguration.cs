using Agendamiento.Domain.Entities;
using Agendamiento.Domain.Holidays;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Agendamiento.Infrastructure.Persistence.Configurations;

internal sealed class WorkingHoursConfiguration : IEntityTypeConfiguration<WorkingHours>
{
    public void Configure(EntityTypeBuilder<WorkingHours> b)
    {
        b.ToTable("WorkingHours", "scheduling", t =>
        {
            t.HasCheckConstraint("CK_WorkingHours_DayOfWeek", "[DayOfWeek] BETWEEN 0 AND 6");
            t.HasCheckConstraint("CK_WorkingHours_Range", "[EndTime] > [StartTime]");
        });

        b.Property(x => x.DayOfWeek).HasConversion<byte>();
        b.Property(x => x.StartTime).HasColumnType("time(0)");
        b.Property(x => x.EndTime).HasColumnType("time(0)");

        b.HasOne<Professional>().WithMany(p => p.WorkingHours)
            .HasForeignKey(x => new { x.BusinessId, x.ProfessionalId })
            .HasPrincipalKey(p => new { p.BusinessId, p.Id })
            .OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class BreakTimeConfiguration : IEntityTypeConfiguration<BreakTime>
{
    public void Configure(EntityTypeBuilder<BreakTime> b)
    {
        b.ToTable("BreakTime", "scheduling", t =>
        {
            t.HasCheckConstraint("CK_BreakTime_DayOfWeek", "[DayOfWeek] BETWEEN 0 AND 6");
            t.HasCheckConstraint("CK_BreakTime_Range", "[EndTime] > [StartTime]");
        });

        b.Property(x => x.DayOfWeek).HasConversion<byte>();
        b.Property(x => x.StartTime).HasColumnType("time(0)");
        b.Property(x => x.EndTime).HasColumnType("time(0)");

        b.HasOne<Professional>().WithMany(p => p.BreakTimes)
            .HasForeignKey(x => new { x.BusinessId, x.ProfessionalId })
            .HasPrincipalKey(p => new { p.BusinessId, p.Id })
            .OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class TimeOffConfiguration : IEntityTypeConfiguration<TimeOff>
{
    public void Configure(EntityTypeBuilder<TimeOff> b)
    {
        b.ToTable("TimeOff", "scheduling", t =>
            t.HasCheckConstraint("CK_TimeOff_Range", "[EndsAt] > [StartsAt]"));

        b.Property(x => x.StartsAt).HasPrecision(0);
        b.Property(x => x.EndsAt).HasPrecision(0);
        b.Property(x => x.Reason).HasMaxLength(200);

        b.HasOne<Business>().WithMany().HasForeignKey(x => x.BusinessId).OnDelete(DeleteBehavior.Restrict);

        // ProfessionalId NULL = whole business. With a NULL part the composite FK is not checked (MATCH SIMPLE), as intended.
        b.HasOne<Professional>().WithMany()
            .HasForeignKey(x => new { x.BusinessId, x.ProfessionalId })
            .HasPrincipalKey(p => new { p.BusinessId, p.Id })
            .OnDelete(DeleteBehavior.Cascade);

        // Availability: "blocks of this professional OR of the whole business near this date".
        // Leading BusinessId also serves both foreign keys.
        b.HasIndex(x => new { x.BusinessId, x.ProfessionalId, x.StartsAt })
            .IncludeProperties(x => x.EndsAt)
            .HasDatabaseName("IX_TimeOff_BusinessId_ProfessionalId_StartsAt");
    }
}

internal sealed class HolidayConfiguration : IEntityTypeConfiguration<Holiday>
{
    public const int FirstSeededYear = 2025;
    public const int LastSeededYear = 2030;

    public void Configure(EntityTypeBuilder<Holiday> b)
    {
        b.ToTable("Holiday", "scheduling");
        b.HasKey(x => new { x.Date, x.CountryCode });
        b.Property(x => x.CountryCode).HasMaxLength(2).IsFixedLength().IsUnicode(false);
        b.Property(x => x.Name).HasMaxLength(100);

        b.HasData(ColombianHolidayCalculator.GetHolidays(FirstSeededYear, LastSeededYear)
            .Select(h => new Holiday { Date = h.Date, CountryCode = ColombianHolidayCalculator.CountryCode, Name = h.Name }));
    }
}
