using Agendamiento.Domain.Common;
using Agendamiento.Domain.Enums;
using Agendamiento.Domain.Rules;

namespace Agendamiento.Domain.Entities;

/// <summary>End customer. No account: identified by the normalized phone, unique per business.</summary>
public class Customer : ITenantOwned
{
    public int Id { get; set; }

    public int BusinessId { get; set; }

    public required string FullName { get; set; }

    /// <summary>E.164, for example +573001234567.</summary>
    public required string PhoneE164 { get; set; }

    public string? Email { get; set; }

    public string? Notes { get; set; }
}

/// <summary>
/// An appointment. Creation and rescheduling go through stored procedures
/// (booking.usp_CreateAppointment / usp_RescheduleAppointment) because the overlap check needs range locks.
/// Status changes go through <see cref="ChangeStatus"/>.
/// </summary>
public class Appointment : ITenantOwned
{
    /// <summary>Upper bound of StartsAt..BlockedUntil, enforced by a CHECK constraint. The SP uses it to keep the locked range small.</summary>
    public const int MaxBlockedMinutes = 720;

    // EF Core
    private Appointment() { }

    public long Id { get; private set; }

    public int BusinessId { get; private set; }

    public int ProfessionalId { get; private set; }

    public int ServiceId { get; private set; }

    public int CustomerId { get; private set; }

    public DateTimeOffset StartsAt { get; private set; }

    /// <summary>End of the service itself.</summary>
    public DateTimeOffset EndsAt { get; private set; }

    /// <summary>EndsAt + business buffer, frozen when the appointment is created.</summary>
    public DateTimeOffset BlockedUntil { get; private set; }

    public AppointmentStatus Status { get; private set; }

    public AppointmentSource Source { get; private set; }

    /// <summary>Price frozen when the appointment is created.</summary>
    public decimal PriceCop { get; private set; }

    /// <summary>SHA-256 of the secret link token.</summary>
    public byte[] TokenHash { get; private set; } = [];

    /// <summary>Computed persisted column: date of StartsAt in the business offset.</summary>
    public DateOnly LocalDate { get; private set; }

    /// <summary>Computed persisted column: hour (0-23) of StartsAt in the business offset.</summary>
    public byte LocalHour { get; private set; }

    public DateTimeOffset? ReminderSentAt { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public string? CreatedBy { get; private set; }

    public DateTimeOffset? UpdatedAt { get; private set; }

    public string? UpdatedBy { get; private set; }

    public DateTimeOffset? CancelledAt { get; private set; }

    public string? CancelledBy { get; private set; }

    public byte[] RowVersion { get; private set; } = [];

    public Professional? Professional { get; private set; }

    public Service? Service { get; private set; }

    public Customer? Customer { get; private set; }

    /// <summary>
    /// Builds an appointment in memory. Used by the demo seed and tests only:
    /// real bookings go through the stored procedure, which also checks overlaps under lock.
    /// </summary>
    public static Appointment Create(
        int businessId,
        int professionalId,
        int serviceId,
        int customerId,
        DateTimeOffset startsAt,
        int durationMinutes,
        int bufferMinutes,
        decimal priceCop,
        AppointmentStatus status,
        AppointmentSource source,
        byte[] tokenHash,
        DateTimeOffset createdAt,
        string? createdBy = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(durationMinutes);
        ArgumentOutOfRangeException.ThrowIfNegative(bufferMinutes);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(durationMinutes + bufferMinutes, MaxBlockedMinutes);

        var endsAt = startsAt.AddMinutes(durationMinutes);
        return new Appointment
        {
            BusinessId = businessId,
            ProfessionalId = professionalId,
            ServiceId = serviceId,
            CustomerId = customerId,
            StartsAt = startsAt,
            EndsAt = endsAt,
            BlockedUntil = endsAt.AddMinutes(bufferMinutes),
            Status = status,
            Source = source,
            PriceCop = priceCop,
            TokenHash = tokenHash,
            CreatedAt = createdAt,
            CreatedBy = createdBy,
            CancelledAt = status == AppointmentStatus.Cancelled ? createdAt : null,
            CancelledBy = status == AppointmentStatus.Cancelled ? createdBy : null,
        };
    }

    public bool OccupiesAgenda => Status.OccupiesAgenda();

    /// <summary>Applies a valid status transition. The SaveChanges interceptor writes the audit row.</summary>
    public void ChangeStatus(AppointmentStatus newStatus, DateTimeOffset now, string? actor)
    {
        if (!AppointmentStatusRules.CanTransition(Status, newStatus))
        {
            throw new DomainException($"An appointment cannot go from {Status} to {newStatus}.");
        }

        Status = newStatus;
        if (newStatus == AppointmentStatus.Cancelled)
        {
            CancelledAt = now;
            CancelledBy = actor;
        }
    }

    /// <summary>Set by the persistence interceptor on every update.</summary>
    public void MarkUpdated(DateTimeOffset now, string? actor)
    {
        UpdatedAt = now;
        UpdatedBy = actor;
    }

    public void MarkReminderSent(DateTimeOffset now) => ReminderSentAt = now;
}

/// <summary>Full history of an appointment, with a JSON of what changed.</summary>
public class AppointmentAudit : ITenantOwned
{
    public long Id { get; set; }

    public long AppointmentId { get; set; }

    public int BusinessId { get; set; }

    public AuditAction Action { get; set; }

    public ActorType ActorType { get; set; }

    public string? ActorUserId { get; set; }

    /// <summary>JSON document (CHECK ISJSON).</summary>
    public required string Changes { get; set; }

    public DateTimeOffset ChangedAt { get; set; }
}

/// <summary>One notification attempt chain (confirmation, reminder, cancellation).</summary>
public class NotificationLog : ITenantOwned
{
    public long Id { get; set; }

    public long AppointmentId { get; set; }

    public int BusinessId { get; set; }

    public NotificationType Type { get; set; }

    public NotificationChannel Channel { get; set; }

    public NotificationStatus Status { get; set; }

    public short Attempts { get; set; }

    public DateTimeOffset? SentAt { get; set; }

    public string? Error { get; set; }
}
