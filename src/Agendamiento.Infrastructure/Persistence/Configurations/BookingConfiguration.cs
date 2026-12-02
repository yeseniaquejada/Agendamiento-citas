using Agendamiento.Domain.Entities;
using Agendamiento.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Agendamiento.Infrastructure.Persistence.Configurations;

internal sealed class CustomerConfiguration : IEntityTypeConfiguration<Customer>
{
    public void Configure(EntityTypeBuilder<Customer> b)
    {
        b.ToTable("Customer", "booking", t =>
            t.HasCheckConstraint("CK_Customer_PhoneE164", "[PhoneE164] LIKE '+[1-9]%' AND [PhoneE164] NOT LIKE '+%[^0-9]%'"));

        b.Property(x => x.FullName).HasMaxLength(120);
        b.Property(x => x.PhoneE164).HasMaxLength(16).IsUnicode(false);
        b.Property(x => x.Email).HasMaxLength(254);
        b.Property(x => x.Notes).HasMaxLength(1000);

        b.HasAlternateKey(x => new { x.BusinessId, x.Id }).HasName("UQ_Customer_BusinessId_Id");
        // Find-or-create by phone when booking (the SP locks this key).
        b.HasIndex(x => new { x.BusinessId, x.PhoneE164 }).IsUnique().HasDatabaseName("UX_Customer_BusinessId_PhoneE164");
        b.HasOne<Business>().WithMany().HasForeignKey(x => x.BusinessId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class AppointmentConfiguration : IEntityTypeConfiguration<Appointment>
{
    public const string OverlapIndexName = "IX_Appointment_BusinessId_ProfessionalId_StartsAt";

    public void Configure(EntityTypeBuilder<Appointment> b)
    {
        b.ToTable("Appointment", "booking", t =>
        {
            t.HasCheckConstraint("CK_Appointment_EndsAfterStart", "[EndsAt] > [StartsAt]");
            t.HasCheckConstraint("CK_Appointment_BlockedUntil", "[BlockedUntil] >= [EndsAt]");
            // Bounds the locked key range in usp_CreateAppointment (StartsAt >= @StartsAt - 720 min).
            t.HasCheckConstraint("CK_Appointment_MaxBlockedMinutes", $"DATEDIFF(MINUTE, [StartsAt], [BlockedUntil]) <= {Appointment.MaxBlockedMinutes}");
            t.HasCheckConstraint("CK_Appointment_Status", "[Status] BETWEEN 0 AND 4");
            t.HasCheckConstraint("CK_Appointment_Source", "[Source] BETWEEN 0 AND 1");
            t.HasCheckConstraint("CK_Appointment_CancelledAt", "[Status] <> 3 OR [CancelledAt] IS NOT NULL");
            t.HasCheckConstraint("CK_Appointment_PriceCop", "[PriceCop] >= 0");
            t.HasCheckConstraint("CK_Appointment_TokenHash", "DATALENGTH([TokenHash]) = 32");
        });

        b.Property(x => x.StartsAt).HasPrecision(0);
        b.Property(x => x.EndsAt).HasPrecision(0);
        b.Property(x => x.BlockedUntil).HasPrecision(0);
        b.Property(x => x.ReminderSentAt).HasPrecision(3);
        b.Property(x => x.CreatedAt).HasPrecision(3);
        b.Property(x => x.UpdatedAt).HasPrecision(3);
        b.Property(x => x.CancelledAt).HasPrecision(3);
        b.Property(x => x.CreatedBy).HasMaxLength(256);
        b.Property(x => x.UpdatedBy).HasMaxLength(256);
        b.Property(x => x.CancelledBy).HasMaxLength(256);
        b.Property(x => x.PriceCop).HasPrecision(12, 0);
        b.Property(x => x.TokenHash).HasMaxLength(32).IsFixedLength();
        b.Property(x => x.RowVersion).IsRowVersion();

        // StartsAt is stored with the business offset (-05:00), so CONVERT/DATEPART give local values.
        // PERSISTED lets the dashboard index them instead of applying functions in the WHERE clause.
        b.Property(x => x.LocalDate).HasComputedColumnSql("CONVERT(date, [StartsAt])", stored: true);
        b.Property(x => x.LocalHour).HasComputedColumnSql("CONVERT(tinyint, DATEPART(HOUR, [StartsAt]))", stored: true);

        b.HasOne(x => x.Professional).WithMany()
            .HasForeignKey(x => new { x.BusinessId, x.ProfessionalId })
            .HasPrincipalKey(p => new { p.BusinessId, p.Id })
            .OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Service).WithMany()
            .HasForeignKey(x => new { x.BusinessId, x.ServiceId })
            .HasPrincipalKey(s => new { s.BusinessId, s.Id })
            .OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Customer).WithMany()
            .HasForeignKey(x => new { x.BusinessId, x.CustomerId })
            .HasPrincipalKey(c => new { c.BusinessId, c.Id })
            .OnDelete(DeleteBehavior.Restrict);

        // Overlap check of the SP (range locks are taken on this index) and availability.
        // Also covers the (BusinessId, ProfessionalId) foreign key.
        b.HasIndex(x => new { x.BusinessId, x.ProfessionalId, x.StartsAt })
            .IncludeProperties(x => new { x.BlockedUntil, x.Status })
            .HasDatabaseName(OverlapIndexName);

        // Panel calendar (day/week) and monthly dashboard metrics.
        b.HasIndex(x => new { x.BusinessId, x.LocalDate })
            .IncludeProperties(x => new { x.Status, x.ServiceId, x.ProfessionalId, x.PriceCop, x.LocalHour })
            .HasDatabaseName("IX_Appointment_BusinessId_LocalDate");

        // Customer history (newest first). Also covers the (BusinessId, CustomerId) foreign key.
        b.HasIndex(x => new { x.BusinessId, x.CustomerId, x.StartsAt })
            .IsDescending(false, false, true)
            .HasDatabaseName("IX_Appointment_BusinessId_CustomerId_StartsAt");

        // Reminder job: tiny filtered index with only the active appointments still waiting for a reminder.
        b.HasIndex(x => x.StartsAt)
            .IncludeProperties(x => new { x.BusinessId, x.ProfessionalId, x.CustomerId })
            .HasFilter("[ReminderSentAt] IS NULL AND [Status] IN (0, 1)")
            .HasDatabaseName("IX_Appointment_PendingReminder");

        // Look up the appointment from the e-mail link.
        b.HasIndex(x => x.TokenHash).IsUnique().HasDatabaseName("UX_Appointment_TokenHash");
    }
}

internal sealed class AppointmentAuditConfiguration : IEntityTypeConfiguration<AppointmentAudit>
{
    public void Configure(EntityTypeBuilder<AppointmentAudit> b)
    {
        b.ToTable("AppointmentAudit", "audit", t =>
        {
            t.HasCheckConstraint("CK_AppointmentAudit_Changes", "ISJSON([Changes]) = 1");
            t.HasCheckConstraint("CK_AppointmentAudit_Action", "[Action] BETWEEN 0 AND 3");
            t.HasCheckConstraint("CK_AppointmentAudit_ActorType", "[ActorType] BETWEEN 0 AND 2");
        });

        b.Property(x => x.Changes).HasMaxLength(4000);
        b.Property(x => x.ChangedAt).HasPrecision(3);

        b.HasOne<Appointment>().WithMany().HasForeignKey(x => x.AppointmentId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Business>().WithMany().HasForeignKey(x => x.BusinessId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<ApplicationUser>().WithMany().HasForeignKey(x => x.ActorUserId).OnDelete(DeleteBehavior.SetNull);

        // History of one appointment in order. Also covers the AppointmentId foreign key.
        b.HasIndex(x => new { x.AppointmentId, x.ChangedAt }).HasDatabaseName("IX_AppointmentAudit_AppointmentId_ChangedAt");
    }
}

internal sealed class NotificationLogConfiguration : IEntityTypeConfiguration<NotificationLog>
{
    public void Configure(EntityTypeBuilder<NotificationLog> b)
    {
        b.ToTable("NotificationLog", "booking", t =>
        {
            t.HasCheckConstraint("CK_NotificationLog_Type", "[Type] BETWEEN 0 AND 2");
            t.HasCheckConstraint("CK_NotificationLog_Status", "[Status] BETWEEN 0 AND 2");
            t.HasCheckConstraint("CK_NotificationLog_Attempts", "[Attempts] >= 0");
        });

        b.Property(x => x.SentAt).HasPrecision(3);
        b.Property(x => x.Error).HasMaxLength(1000);

        b.HasOne<Appointment>().WithMany().HasForeignKey(x => x.AppointmentId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Business>().WithMany().HasForeignKey(x => x.BusinessId).OnDelete(DeleteBehavior.Restrict);

        // "Was this notification already sent?" for idempotent jobs. Also covers the AppointmentId foreign key.
        b.HasIndex(x => new { x.AppointmentId, x.Type }).HasDatabaseName("IX_NotificationLog_AppointmentId_Type");
    }
}
