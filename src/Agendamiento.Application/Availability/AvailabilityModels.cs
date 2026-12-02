using Agendamiento.Domain.Enums;
using Agendamiento.Domain.ValueObjects;

namespace Agendamiento.Application.Availability;

/// <summary>Weekly window in local business time (working hours or a break).</summary>
public sealed record WeeklyWindow(DayOfWeek Day, TimeOnly Start, TimeOnly End);

/// <summary>An existing appointment as seen by the calculator: it blocks [StartsAt, BlockedUntil) while active.</summary>
public sealed record BusyAppointment(DateTimeOffset StartsAt, DateTimeOffset BlockedUntil, AppointmentStatus Status);

/// <summary>Business settings that shape the offered slots.</summary>
public sealed record BookingRules(
    TimeZoneInfo TimeZone,
    int BufferMinutes,
    int SlotIntervalMinutes,
    int MinBookingNoticeMinutes,
    int MaxAdvanceDays,
    bool OpensOnHolidays);

/// <summary>
/// Everything the calculator needs about one professional.
/// <see cref="TimeOff"/> must include both the professional's own blocks and the business-wide ones.
/// </summary>
public sealed record ProfessionalAgenda(
    int ProfessionalId,
    IReadOnlyList<WeeklyWindow> WorkingHours,
    IReadOnlyList<WeeklyWindow> Breaks,
    IReadOnlyList<TimeRange> TimeOff,
    IReadOnlyList<BusyAppointment> Appointments);

public sealed record AvailableSlot(int ProfessionalId, DateTimeOffset StartsAt, DateTimeOffset EndsAt);
