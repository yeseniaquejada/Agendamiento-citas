using Agendamiento.Application.Booking;
using Agendamiento.Application.Common;
using Agendamiento.Domain.Entities;
using Agendamiento.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace Agendamiento.Application.Abstractions;

/// <summary>
/// The business the current request works on. In the panel it comes from the user's
/// <c>business_id</c> claim; on the public page, from the URL slug. Never from a form field.
/// </summary>
public interface ITenantContext
{
    /// <summary>0 when there is no tenant; the "Tenant" filter then returns no rows.</summary>
    int BusinessId { get; }

    TimeZoneInfo TimeZone { get; }

    bool HasTenant => BusinessId > 0;
}

/// <summary>Who is acting. Null ids for anonymous customers and background jobs.</summary>
public interface ICurrentUser
{
    string? UserId { get; }

    string? UserName { get; }

    /// <summary>Business administrator: sees and configures everything in the business.</summary>
    bool IsAdmin => false;

    /// <summary>Set when the user is a professional: they only see and manage their own agenda.</summary>
    int? ProfessionalId => null;
}

/// <summary>The persistence surface the use cases need. Implemented by the EF Core context.</summary>
public interface IAppDbContext : IAsyncDisposable
{
    DbSet<Business> Businesses { get; }

    DbSet<Professional> Professionals { get; }

    DbSet<Service> Services { get; }

    DbSet<ProfessionalService> ProfessionalServices { get; }

    DbSet<WorkingHours> WorkingHours { get; }

    DbSet<BreakTime> BreakTimes { get; }

    DbSet<TimeOff> TimeOffs { get; }

    DbSet<Holiday> Holidays { get; }

    DbSet<Customer> Customers { get; }

    DbSet<Appointment> Appointments { get; }

    DbSet<AppointmentAudit> AppointmentAudits { get; }

    DbSet<NotificationLog> NotificationLogs { get; }

    /// <summary>Who the audit interceptor records for this unit of work when there is no signed-in user (e.g. a customer with the e-mail link).</summary>
    ActorType? ActorTypeOverride { get; set; }

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}

/// <summary>
/// Short-lived contexts, one per operation. Blazor Server keeps a DI scope for the whole circuit,
/// so sharing one context there would grow stale and is not thread-safe.
/// </summary>
public interface IAppDbContextFactory
{
    /// <summary>Context filtered to the current tenant (panel).</summary>
    IAppDbContext Create();

    /// <summary>Context filtered to a business resolved by the caller (public page by slug, e-mail link by token).</summary>
    IAppDbContext CreateForBusiness(int businessId);
}

public interface IHolidayProvider
{
    Task<IReadOnlySet<DateOnly>> GetHolidaysAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken = default);
}

/// <summary>Creates and reschedules appointments atomically (stored procedures with range locks).</summary>
public interface IAppointmentBookingStore
{
    Task<Result<long>> CreateAsync(CreateAppointmentRequest request, CancellationToken cancellationToken = default);

    Task<Result> RescheduleAsync(RescheduleAppointmentRequest request, CancellationToken cancellationToken = default);
}

public sealed record EmailMessage(string To, string ToName, string Subject, string HtmlBody, string TextBody);

public interface IEmailSender
{
    Task SendAsync(EmailMessage message, CancellationToken cancellationToken = default);
}

/// <summary>Absolute links that go out in e-mails.</summary>
public interface IPublicLinks
{
    string ManageAppointment(string token);

    string Booking(string slug);
}
