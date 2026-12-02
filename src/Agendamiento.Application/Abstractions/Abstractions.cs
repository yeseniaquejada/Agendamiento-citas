using Agendamiento.Application.Booking;
using Agendamiento.Application.Common;

namespace Agendamiento.Application.Abstractions;

/// <summary>
/// The business the current request works on. In the panel it comes from the user's
/// <c>business_id</c> claim; on the public page, from the URL slug. Never from user input.
/// </summary>
public interface ITenantContext
{
    /// <summary>0 when there is no tenant; the "Tenant" filter then returns no rows.</summary>
    int BusinessId { get; }

    TimeZoneInfo TimeZone { get; }

    bool HasTenant => BusinessId > 0;
}

/// <summary>Who is acting, for the audit columns. Null for anonymous customers and background jobs.</summary>
public interface ICurrentUser
{
    string? UserId { get; }

    string? UserName { get; }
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
