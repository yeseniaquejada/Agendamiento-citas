using Agendamiento.Domain.Rules;
using Agendamiento.Domain.ValueObjects;

namespace Agendamiento.Application.Availability;

/// <summary>
/// Pure function that turns schedules, blocks and existing appointments into free start times.
/// No database, no clock: "now" is a parameter, so every rule is unit-testable.
/// </summary>
/// <remarks>
/// A candidate start S is valid when [S, S + duration + buffer) fits completely inside a free gap.
/// Existing appointments block [StartsAt, BlockedUntil), where BlockedUntil already includes their own buffer.
/// This is the same overlap rule the stored procedure enforces under lock.
/// </remarks>
public static class AvailabilityCalculator
{
    public static IReadOnlyList<AvailableSlot> GetSlots(
        DateOnly date,
        ProfessionalAgenda agenda,
        int serviceDurationMinutes,
        BookingRules rules,
        IReadOnlySet<DateOnly> holidays,
        DateTimeOffset now)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(serviceDurationMinutes);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(rules.SlotIntervalMinutes);
        ArgumentOutOfRangeException.ThrowIfNegative(rules.BufferMinutes);

        // 1. Holidays.
        if (!rules.OpensOnHolidays && holidays.Contains(date))
        {
            return [];
        }

        // 5a. Booking window in days (local calendar of the business).
        var localNow = TimeZoneInfo.ConvertTime(now, rules.TimeZone);
        var today = DateOnly.FromDateTime(localNow.DateTime);
        if (date < today || date > today.AddDays(rules.MaxAdvanceDays))
        {
            return [];
        }

        // 2. Working windows of that weekday.
        var free = agenda.WorkingHours
            .Where(w => w.Day == date.DayOfWeek && w.End > w.Start)
            .Select(w => ToRange(date, w, rules.TimeZone))
            .OrderBy(r => r.Start)
            .ToList();
        if (free.Count == 0)
        {
            return [];
        }

        // 3. Subtract breaks, time off and active appointments.
        var busy = agenda.Breaks
            .Where(b => b.Day == date.DayOfWeek && b.End > b.Start)
            .Select(b => ToRange(date, b, rules.TimeZone))
            .Concat(agenda.TimeOff)
            .Concat(agenda.Appointments
                .Where(a => a.Status.OccupiesAgenda() && a.BlockedUntil > a.StartsAt)
                .Select(a => new TimeRange(a.StartsAt, a.BlockedUntil)));
        foreach (var block in busy)
        {
            free = Subtract(free, block);
        }

        // 4. Candidates on the slot grid. 5b. Minimum notice.
        var earliest = now.AddMinutes(rules.MinBookingNoticeMinutes);
        var occupied = TimeSpan.FromMinutes(serviceDurationMinutes + rules.BufferMinutes);
        var duration = TimeSpan.FromMinutes(serviceDurationMinutes);
        var dayStart = LocalMidnight(date, rules.TimeZone);
        var interval = TimeSpan.FromMinutes(rules.SlotIntervalMinutes);

        var slots = new List<AvailableSlot>();
        foreach (var gap in free)
        {
            for (var start = AlignUp(gap.Start, dayStart, interval); start + occupied <= gap.End; start += interval)
            {
                if (start >= earliest)
                {
                    slots.Add(new AvailableSlot(agenda.ProfessionalId, start, start + duration));
                }
            }
        }

        return slots;
    }

    /// <summary>
    /// "Any professional": union of the slots of every agenda. When several professionals are free at the same time,
    /// the one with fewer active appointments that day is offered, then the lowest id (deterministic).
    /// </summary>
    public static IReadOnlyList<AvailableSlot> GetSlotsForAnyProfessional(
        DateOnly date,
        IEnumerable<ProfessionalAgenda> agendas,
        int serviceDurationMinutes,
        BookingRules rules,
        IReadOnlySet<DateOnly> holidays,
        DateTimeOffset now)
    {
        var dayStart = LocalMidnight(date, rules.TimeZone);
        var dayEnd = LocalMidnight(date.AddDays(1), rules.TimeZone);

        return agendas
            .Select(agenda => new
            {
                Load = agenda.Appointments.Count(a => a.Status.OccupiesAgenda() && a.StartsAt >= dayStart && a.StartsAt < dayEnd),
                Slots = GetSlots(date, agenda, serviceDurationMinutes, rules, holidays, now),
            })
            .SelectMany(x => x.Slots.Select(s => (Slot: s, x.Load)))
            .GroupBy(x => x.Slot.StartsAt)
            .Select(g => g.OrderBy(x => x.Load).ThenBy(x => x.Slot.ProfessionalId).First().Slot)
            .OrderBy(s => s.StartsAt)
            .ToList();
    }

    private static TimeRange ToRange(DateOnly date, WeeklyWindow window, TimeZoneInfo timeZone) =>
        new(ToLocal(date, window.Start, timeZone), ToLocal(date, window.End, timeZone));

    private static DateTimeOffset LocalMidnight(DateOnly date, TimeZoneInfo timeZone) =>
        ToLocal(date, TimeOnly.MinValue, timeZone);

    private static DateTimeOffset ToLocal(DateOnly date, TimeOnly time, TimeZoneInfo timeZone)
    {
        var local = date.ToDateTime(time, DateTimeKind.Unspecified);
        return new DateTimeOffset(local, timeZone.GetUtcOffset(local));
    }

    /// <summary>First grid point (multiple of the interval counted from local midnight) at or after <paramref name="value"/>.</summary>
    private static DateTimeOffset AlignUp(DateTimeOffset value, DateTimeOffset dayStart, TimeSpan interval)
    {
        var elapsed = value - dayStart;
        var remainder = elapsed.Ticks % interval.Ticks;
        if (remainder < 0)
        {
            remainder += interval.Ticks;
        }

        return remainder == 0 ? value : value.AddTicks(interval.Ticks - remainder);
    }

    private static List<TimeRange> Subtract(List<TimeRange> free, TimeRange block)
    {
        var result = new List<TimeRange>(free.Count + 1);
        foreach (var gap in free)
        {
            if (!gap.Overlaps(block))
            {
                result.Add(gap);
                continue;
            }

            if (block.Start > gap.Start)
            {
                result.Add(new TimeRange(gap.Start, block.Start));
            }

            if (block.End < gap.End)
            {
                result.Add(new TimeRange(block.End, gap.End));
            }
        }

        return result;
    }
}
