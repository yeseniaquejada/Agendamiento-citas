using Agendamiento.Application.Abstractions;
using Agendamiento.Domain.Enums;
using Agendamiento.Domain.Holidays;
using Agendamiento.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;

namespace Agendamiento.Application.Availability;

/// <param name="ProfessionalId">Null means "any professional who offers the service".</param>
/// <param name="ExcludeAppointmentId">Ignore this appointment (it is the one being rescheduled).</param>
public sealed record SlotQuery(int BusinessId, int ServiceId, int? ProfessionalId, DateOnly Date, long? ExcludeAppointmentId = null);

public interface IAvailabilityService
{
    Task<IReadOnlyList<AvailableSlot>> GetSlotsAsync(SlotQuery query, CancellationToken cancellationToken = default);

    /// <summary>First date from <c>query.Date</c> (inclusive) that has at least one slot, within the booking window.</summary>
    Task<DateOnly?> FindNextDateAsync(SlotQuery query, int maxDays, CancellationToken cancellationToken = default);

    /// <summary>Professionals free at exactly <paramref name="startsAt"/>, least busy that day first. Empty when the time is not offered.</summary>
    Task<IReadOnlyList<int>> GetCandidatesAsync(SlotQuery query, DateTimeOffset startsAt, CancellationToken cancellationToken = default);
}

/// <summary>Loads schedules, blocks, holidays and busy appointments in a few set-based queries and runs the pure calculator.</summary>
public sealed class AvailabilityService(IAppDbContextFactory dbFactory, TimeProvider clock) : IAvailabilityService
{
    public async Task<IReadOnlyList<AvailableSlot>> GetSlotsAsync(SlotQuery query, CancellationToken cancellationToken = default)
    {
        var snapshot = await LoadAsync(query, query.Date, query.Date, cancellationToken);
        return snapshot is null ? [] : snapshot.Slots(query.Date, clock.GetUtcNow());
    }

    public async Task<DateOnly?> FindNextDateAsync(SlotQuery query, int maxDays, CancellationToken cancellationToken = default)
    {
        var snapshot = await LoadAsync(query, query.Date, query.Date.AddDays(maxDays), cancellationToken);
        if (snapshot is null)
        {
            return null;
        }

        var now = clock.GetUtcNow();
        for (var date = query.Date; date <= query.Date.AddDays(maxDays); date = date.AddDays(1))
        {
            if (snapshot.Slots(date, now).Count > 0)
            {
                return date;
            }
        }

        return null;
    }

    public async Task<IReadOnlyList<int>> GetCandidatesAsync(SlotQuery query, DateTimeOffset startsAt, CancellationToken cancellationToken = default)
    {
        var snapshot = await LoadAsync(query, query.Date, query.Date, cancellationToken);
        if (snapshot is null)
        {
            return [];
        }

        var now = clock.GetUtcNow();
        return snapshot.Agendas
            .Where(agenda => AvailabilityCalculator
                .GetSlots(query.Date, agenda, snapshot.DurationMinutes, snapshot.Rules, snapshot.Holidays, now)
                .Any(s => s.StartsAt == startsAt))
            .OrderBy(agenda => agenda.Appointments.Count(a => a.StartsAt >= snapshot.RangeStart && a.StartsAt < snapshot.RangeEnd))
            .ThenBy(agenda => agenda.ProfessionalId)
            .Select(agenda => agenda.ProfessionalId)
            .ToList();
    }

    private async Task<Snapshot?> LoadAsync(SlotQuery query, DateOnly from, DateOnly to, CancellationToken ct)
    {
        await using var db = dbFactory.CreateForBusiness(query.BusinessId);

        var business = await db.Businesses.AsNoTracking()
            .Where(b => b.Id == query.BusinessId && b.IsActive)
            .Select(b => new { b.TimeZoneId, b.BufferMinutes, b.SlotIntervalMinutes, b.MinBookingNoticeMinutes, b.MaxAdvanceDays, b.OpensOnHolidays })
            .FirstOrDefaultAsync(ct);
        var duration = await db.Services.AsNoTracking()
            .Where(s => s.Id == query.ServiceId && s.IsActive)
            .Select(s => (int?)s.DurationMinutes)
            .FirstOrDefaultAsync(ct);
        if (business is null || duration is null)
        {
            return null;
        }

        var professionalIds = await db.ProfessionalServices.AsNoTracking()
            .Where(ps => ps.ServiceId == query.ServiceId && ps.Professional!.IsActive)
            .Where(ps => query.ProfessionalId == null || ps.ProfessionalId == query.ProfessionalId)
            .Select(ps => ps.ProfessionalId)
            .ToListAsync(ct);
        if (professionalIds.Count == 0)
        {
            return null;
        }

        var timeZone = TimeZoneInfo.FindSystemTimeZoneById(business.TimeZoneId);
        var rangeStart = LocalMidnight(from, timeZone);
        var rangeEnd = LocalMidnight(to.AddDays(1), timeZone);
        // CK_Appointment_MaxBlockedMinutes caps an appointment at 12 h, so this lower bound keeps the index seek short.
        var lowerBound = rangeStart.AddMinutes(-Domain.Entities.Appointment.MaxBlockedMinutes);

        var working = await db.WorkingHours.AsNoTracking()
            .Where(w => professionalIds.Contains(w.ProfessionalId))
            .Select(w => new { w.ProfessionalId, w.DayOfWeek, w.StartTime, w.EndTime })
            .ToListAsync(ct);
        var breaks = await db.BreakTimes.AsNoTracking()
            .Where(b => professionalIds.Contains(b.ProfessionalId))
            .Select(b => new { b.ProfessionalId, b.DayOfWeek, b.StartTime, b.EndTime })
            .ToListAsync(ct);
        var timeOff = await db.TimeOffs.AsNoTracking()
            .Where(t => (t.ProfessionalId == null || professionalIds.Contains(t.ProfessionalId.Value)) && t.StartsAt < rangeEnd && t.EndsAt > rangeStart)
            .Select(t => new { t.ProfessionalId, t.StartsAt, t.EndsAt })
            .ToListAsync(ct);
        var appointments = await db.Appointments.AsNoTracking()
            .Where(a => professionalIds.Contains(a.ProfessionalId)
                        && a.StartsAt >= lowerBound && a.StartsAt < rangeEnd && a.BlockedUntil > rangeStart
                        && (a.Status == AppointmentStatus.Pending || a.Status == AppointmentStatus.Confirmed)
                        && a.Id != (query.ExcludeAppointmentId ?? 0))
            .Select(a => new { a.ProfessionalId, a.StartsAt, a.BlockedUntil, a.Status })
            .ToListAsync(ct);
        var holidays = await db.Holidays.AsNoTracking()
            .Where(h => h.CountryCode == ColombianHolidayCalculator.CountryCode && h.Date >= from && h.Date <= to)
            .Select(h => h.Date)
            .ToListAsync(ct);

        var agendas = professionalIds.Select(id => new ProfessionalAgenda(
                id,
                working.Where(w => w.ProfessionalId == id).Select(w => new WeeklyWindow(w.DayOfWeek, w.StartTime, w.EndTime)).ToList(),
                breaks.Where(b => b.ProfessionalId == id).Select(b => new WeeklyWindow(b.DayOfWeek, b.StartTime, b.EndTime)).ToList(),
                timeOff.Where(t => t.ProfessionalId == null || t.ProfessionalId == id).Select(t => new TimeRange(t.StartsAt, t.EndsAt)).ToList(),
                appointments.Where(a => a.ProfessionalId == id).Select(a => new BusyAppointment(a.StartsAt, a.BlockedUntil, a.Status)).ToList()))
            .ToList();

        var rules = new BookingRules(timeZone, business.BufferMinutes, business.SlotIntervalMinutes, business.MinBookingNoticeMinutes, business.MaxAdvanceDays, business.OpensOnHolidays);
        return new Snapshot(agendas, rules, duration.Value, holidays.ToHashSet(), rangeStart, rangeEnd, query.ProfessionalId is null);
    }

    private static DateTimeOffset LocalMidnight(DateOnly date, TimeZoneInfo timeZone)
    {
        var local = date.ToDateTime(TimeOnly.MinValue, DateTimeKind.Unspecified);
        return new DateTimeOffset(local, timeZone.GetUtcOffset(local));
    }

    private sealed record Snapshot(
        IReadOnlyList<ProfessionalAgenda> Agendas,
        BookingRules Rules,
        int DurationMinutes,
        IReadOnlySet<DateOnly> Holidays,
        DateTimeOffset RangeStart,
        DateTimeOffset RangeEnd,
        bool AnyProfessional)
    {
        public IReadOnlyList<AvailableSlot> Slots(DateOnly date, DateTimeOffset now) => AnyProfessional
            ? AvailabilityCalculator.GetSlotsForAnyProfessional(date, Agendas, DurationMinutes, Rules, Holidays, now)
            : AvailabilityCalculator.GetSlots(date, Agendas[0], DurationMinutes, Rules, Holidays, now);
    }
}
