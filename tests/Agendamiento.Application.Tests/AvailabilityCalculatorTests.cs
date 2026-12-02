using System.Globalization;
using Agendamiento.Application.Availability;
using Agendamiento.Domain.Enums;
using Agendamiento.Domain.Holidays;
using Agendamiento.Domain.ValueObjects;

namespace Agendamiento.Application.Tests;

public class AvailabilityCalculatorTests
{
    private static readonly TimeZoneInfo Bogota = TimeZoneInfo.FindSystemTimeZoneById("America/Bogota");
    private static readonly TimeSpan Offset = TimeSpan.FromHours(-5);

    // Tuesday, not a holiday.
    private static readonly DateOnly Tuesday = new(2026, 3, 10);
    private static readonly DateTimeOffset LongBefore = new(2026, 3, 1, 8, 0, 0, Offset);

    private static readonly IReadOnlySet<DateOnly> Holidays =
        ColombianHolidayCalculator.GetHolidays(2025, 2030).Select(h => h.Date).ToHashSet();

    // ---------- Basic grid ----------

    [Fact]
    public void Generates_slots_on_the_interval_grid()
    {
        var slots = Slots(Tuesday, Agenda(Work(Tuesday, "09:00", "12:00")), duration: 30, Rules(interval: 30));

        Assert.Equal(["09:00", "09:30", "10:00", "10:30", "11:00", "11:30"], slots);
    }

    [Fact]
    public void Slot_end_is_start_plus_service_duration()
    {
        var slot = AvailabilityCalculator.GetSlots(Tuesday, Agenda(Work(Tuesday, "09:00", "10:00")), 45, Rules(interval: 15), Holidays, LongBefore)[0];

        Assert.Equal(At(Tuesday, "09:00"), slot.StartsAt);
        Assert.Equal(At(Tuesday, "09:45"), slot.EndsAt);
        Assert.Equal(Offset, slot.StartsAt.Offset);
    }

    [Fact]
    public void Grid_is_anchored_to_local_midnight_not_to_the_opening_time()
    {
        var slots = Slots(Tuesday, Agenda(Work(Tuesday, "09:10", "10:30")), duration: 30, Rules(interval: 15));

        Assert.Equal(["09:15", "09:30", "09:45", "10:00"], slots);
    }

    [Fact]
    public void Day_without_working_hours_has_no_slots()
    {
        var wednesday = Tuesday.AddDays(1);

        Assert.Empty(Slots(wednesday, Agenda(Work(Tuesday, "09:00", "12:00")), duration: 30, Rules()));
    }

    // ---------- Overlap with existing appointments ----------

    [Theory]
    [InlineData("10:15", "10:45", "starts inside the candidate")]
    [InlineData("09:45", "10:15", "ends inside the candidate")]
    [InlineData("09:30", "11:00", "wraps the candidate")]
    [InlineData("10:10", "10:20", "is inside the candidate")]
    public void Candidate_overlapping_an_appointment_is_not_offered(string start, string end, string reason)
    {
        var agenda = Agenda(Work(Tuesday, "09:00", "12:00"), appointments: [Busy(Tuesday, start, end)]);

        var slots = Slots(Tuesday, agenda, duration: 30, Rules(interval: 30));

        Assert.DoesNotContain("10:00", slots);
        Assert.False(string.IsNullOrEmpty(reason));
    }

    [Fact]
    public void Adjacent_appointment_without_buffer_does_not_block()
    {
        var agenda = Agenda(Work(Tuesday, "09:00", "12:00"), appointments: [Busy(Tuesday, "10:00", "10:30")]);

        var slots = Slots(Tuesday, agenda, duration: 30, Rules(interval: 30));

        Assert.Equal(["09:00", "09:30", "10:30", "11:00", "11:30"], slots);
    }

    [Fact]
    public void Buffer_applies_before_and_after_existing_appointments()
    {
        // Existing 10:00-10:30 created with a 10 minute buffer: it blocks until 10:40.
        var agenda = Agenda(Work(Tuesday, "09:00", "12:00"), appointments: [Busy(Tuesday, "10:00", "10:40")]);

        var slots = Slots(Tuesday, agenda, duration: 30, Rules(interval: 10, buffer: 10));

        // Before: 9:20 + 30 + 10 = 10:00 fits; 9:30 would end its buffer at 10:10.
        Assert.Contains("09:20", slots);
        Assert.DoesNotContain("09:30", slots);
        // After: first start is when the previous buffer ends.
        Assert.DoesNotContain("10:30", slots);
        Assert.Contains("10:40", slots);
    }

    [Theory]
    [InlineData(AppointmentStatus.Cancelled)]
    [InlineData(AppointmentStatus.NoShow)]
    [InlineData(AppointmentStatus.Completed)]
    public void Inactive_appointments_do_not_occupy_the_agenda(AppointmentStatus status)
    {
        var agenda = Agenda(Work(Tuesday, "09:00", "11:00"), appointments: [Busy(Tuesday, "10:00", "10:30", status)]);

        Assert.Contains("10:00", Slots(Tuesday, agenda, duration: 30, Rules(interval: 30)));
    }

    [Fact]
    public void Pending_appointments_do_occupy_the_agenda()
    {
        var agenda = Agenda(Work(Tuesday, "09:00", "11:00"), appointments: [Busy(Tuesday, "10:00", "10:30", AppointmentStatus.Pending)]);

        Assert.DoesNotContain("10:00", Slots(Tuesday, agenda, duration: 30, Rules(interval: 30)));
    }

    // ---------- Breaks and split shifts ----------

    [Fact]
    public void Service_that_does_not_fit_before_the_break_is_not_offered()
    {
        var agenda = Agenda(Work(Tuesday, "09:00", "19:00"), breaks: [Window(Tuesday, "12:30", "13:30")]);

        var slots = Slots(Tuesday, agenda, duration: 60, Rules(interval: 30));

        Assert.Contains("11:30", slots);       // 11:30-12:30 ends exactly at the break
        Assert.DoesNotContain("12:00", slots); // 12:00-13:00 crosses the break
        Assert.DoesNotContain("13:00", slots);
        Assert.Contains("13:30", slots);
    }

    [Fact]
    public void Split_shift_offers_nothing_between_windows()
    {
        var agenda = Agenda([Window(Tuesday, "08:00", "12:00"), Window(Tuesday, "14:00", "19:00")]);

        var slots = Slots(Tuesday, agenda, duration: 60, Rules(interval: 60));

        Assert.Equal(["08:00", "09:00", "10:00", "11:00", "14:00", "15:00", "16:00", "17:00", "18:00"], slots);
    }

    // ---------- End of day ----------

    [Fact]
    public void Last_slot_ends_exactly_at_closing_time()
    {
        var slots = Slots(Tuesday, Agenda(Work(Tuesday, "17:00", "19:00")), duration: 45, Rules(interval: 15));

        Assert.Equal("18:15", slots[^1]);
    }

    [Fact]
    public void Buffer_must_also_fit_before_closing()
    {
        var slots = Slots(Tuesday, Agenda(Work(Tuesday, "17:00", "19:00")), duration: 45, Rules(interval: 15, buffer: 15));

        Assert.Equal("18:00", slots[^1]);
    }

    [Fact]
    public void Service_longer_than_the_remaining_window_is_not_offered()
    {
        Assert.Empty(Slots(Tuesday, Agenda(Work(Tuesday, "18:30", "19:00")), duration: 45, Rules(interval: 15)));
    }

    // ---------- Holidays ----------

    [Theory]
    [InlineData("2026-07-20")] // fixed holiday (Independence Day, Monday in 2026)
    [InlineData("2026-08-17")] // Assumption, moved by Ley Emiliani from Saturday the 15th
    [InlineData("2026-04-02")] // Holy Thursday (Easter based)
    [InlineData("2026-04-03")] // Good Friday (Easter based)
    public void Business_closed_on_holidays_has_no_slots(string isoDate)
    {
        var date = DateOnly.Parse(isoDate, CultureInfo.InvariantCulture);
        var now = date.AddDays(-10).ToDateTime(new TimeOnly(8, 0));

        Assert.Empty(Slots(date, Agenda(Work(date, "09:00", "12:00")), duration: 30, Rules(), new DateTimeOffset(now, Offset)));
    }

    [Fact]
    public void Business_that_opens_on_holidays_has_slots()
    {
        var holiday = new DateOnly(2026, 7, 20);
        var now = new DateTimeOffset(2026, 7, 10, 8, 0, 0, Offset);

        var slots = Slots(holiday, Agenda(Work(holiday, "09:00", "10:00")), duration: 30, Rules(interval: 30, opensOnHolidays: true), now);

        Assert.Equal(["09:00", "09:30"], slots);
    }

    [Fact]
    public void Day_after_an_emiliani_holiday_is_a_normal_day()
    {
        var date = new DateOnly(2026, 8, 18); // Tuesday after the Assumption Monday
        var now = new DateTimeOffset(2026, 8, 10, 8, 0, 0, Offset);

        Assert.NotEmpty(Slots(date, Agenda(Work(date, "09:00", "10:00")), duration: 30, Rules(), now));
    }

    // ---------- Time off ----------

    [Fact]
    public void Professional_day_off_blocks_the_whole_day()
    {
        var dayOff = new TimeRange(At(Tuesday, "00:00"), At(Tuesday.AddDays(1), "00:00"));
        var agenda = Agenda(Work(Tuesday, "09:00", "19:00"), timeOff: [dayOff]);

        Assert.Empty(Slots(Tuesday, agenda, duration: 30, Rules()));
    }

    [Fact]
    public void Business_wide_block_removes_only_its_hours()
    {
        var meeting = new TimeRange(At(Tuesday, "09:00"), At(Tuesday, "11:00"));
        var agenda = Agenda(Work(Tuesday, "09:00", "12:00"), timeOff: [meeting]);

        Assert.Equal(["11:00", "11:30"], Slots(Tuesday, agenda, duration: 30, Rules(interval: 30)));
    }

    [Fact]
    public void Time_off_that_spans_several_days_blocks_each_of_them()
    {
        var vacation = new TimeRange(At(Tuesday.AddDays(-2), "00:00"), At(Tuesday.AddDays(3), "00:00"));
        var agenda = Agenda(Work(Tuesday, "09:00", "12:00"), timeOff: [vacation]);

        Assert.Empty(Slots(Tuesday, agenda, duration: 30, Rules()));
    }

    // ---------- Now, minimum notice and booking window ----------

    [Fact]
    public void Past_slots_and_minimum_notice_are_discarded()
    {
        var now = At(Tuesday, "10:05");

        var slots = Slots(Tuesday, Agenda(Work(Tuesday, "09:00", "13:00")), duration: 30, Rules(interval: 15, minNotice: 60), now);

        // 10:05 + 60 min = 11:05, first grid point after that is 11:15.
        Assert.Equal("11:15", slots[0]);
    }

    [Fact]
    public void Days_before_today_have_no_slots()
    {
        var now = At(Tuesday, "08:00");

        Assert.Empty(Slots(Tuesday.AddDays(-7), Agenda(Work(Tuesday, "09:00", "12:00")), duration: 30, Rules(), now));
    }

    [Fact]
    public void Days_beyond_max_advance_have_no_slots()
    {
        var now = At(Tuesday, "08:00");
        var agenda = Agenda(Work(Tuesday, "09:00", "12:00"));

        Assert.NotEmpty(Slots(Tuesday.AddDays(14), agenda, duration: 30, Rules(maxAdvanceDays: 14), now));
        Assert.Empty(Slots(Tuesday.AddDays(21), agenda, duration: 30, Rules(maxAdvanceDays: 14), now));
    }

    // ---------- Month and year changes ----------

    [Fact]
    public void Month_change_counts_advance_days_on_the_local_calendar()
    {
        var now = new DateTimeOffset(2026, 1, 31, 20, 0, 0, Offset);
        var agenda = Agenda(EveryDay("09:00", "12:00"));

        Assert.NotEmpty(Slots(new DateOnly(2026, 2, 1), agenda, duration: 30, Rules(maxAdvanceDays: 1), now));
        Assert.Empty(Slots(new DateOnly(2026, 2, 2), agenda, duration: 30, Rules(maxAdvanceDays: 1), now));
    }

    [Fact]
    public void Year_change_uses_the_business_time_zone_for_today()
    {
        // 01:00 UTC on Jan 1 is still Dec 31 at 20:00 in Bogota.
        var nowUtc = new DateTimeOffset(2027, 1, 1, 1, 0, 0, TimeSpan.Zero);
        var agenda = Agenda(EveryDay("09:00", "12:00"));

        // Dec 31: the whole day is already in the past.
        Assert.Empty(Slots(new DateOnly(2026, 12, 31), agenda, duration: 30, Rules(maxAdvanceDays: 2), nowUtc));
        // Jan 1 is a holiday.
        Assert.Empty(Slots(new DateOnly(2027, 1, 1), agenda, duration: 30, Rules(maxAdvanceDays: 2), nowUtc));
        Assert.NotEmpty(Slots(new DateOnly(2027, 1, 1), agenda, duration: 30, Rules(maxAdvanceDays: 2, opensOnHolidays: true), nowUtc));
        // Jan 2 is within 2 days of Dec 31 (local), Jan 3 is not.
        Assert.NotEmpty(Slots(new DateOnly(2027, 1, 2), agenda, duration: 30, Rules(maxAdvanceDays: 2), nowUtc));
        Assert.Empty(Slots(new DateOnly(2027, 1, 3), agenda, duration: 30, Rules(maxAdvanceDays: 2), nowUtc));
    }

    [Fact]
    public void Appointments_written_in_utc_are_compared_correctly()
    {
        // 10:00 local == 15:00 UTC.
        var utcAppointment = new BusyAppointment(
            new DateTimeOffset(2026, 3, 10, 15, 0, 0, TimeSpan.Zero),
            new DateTimeOffset(2026, 3, 10, 15, 30, 0, TimeSpan.Zero),
            AppointmentStatus.Confirmed);
        var agenda = Agenda(Work(Tuesday, "09:00", "11:00"), appointments: [utcAppointment]);

        Assert.DoesNotContain("10:00", Slots(Tuesday, agenda, duration: 30, Rules(interval: 30)));
    }

    // ---------- Any professional ----------

    [Fact]
    public void Any_professional_is_the_union_and_prefers_the_least_busy()
    {
        var carlos = Agenda(Work(Tuesday, "09:00", "11:00"), appointments: [Busy(Tuesday, "09:00", "09:30")], professionalId: 1);
        var andres = Agenda(Work(Tuesday, "10:00", "12:00"), professionalId: 2);

        var slots = AvailabilityCalculator.GetSlotsForAnyProfessional(Tuesday, [carlos, andres], 30, Rules(interval: 30), Holidays, LongBefore);

        Assert.Equal(
            ["09:30:1", "10:00:2", "10:30:2", "11:00:2", "11:30:2"],
            slots.Select(s => $"{s.StartsAt:HH:mm}:{s.ProfessionalId}"));
    }

    // ---------- Helpers ----------

    private static List<string> Slots(DateOnly date, ProfessionalAgenda agenda, int duration, BookingRules rules, DateTimeOffset? now = null) =>
        AvailabilityCalculator.GetSlots(date, agenda, duration, rules, Holidays, now ?? LongBefore)
            .Select(s => TimeZoneInfo.ConvertTime(s.StartsAt, Bogota).ToString("HH:mm", CultureInfo.InvariantCulture))
            .ToList();

    private static BookingRules Rules(
        int interval = 15,
        int buffer = 0,
        int minNotice = 0,
        int maxAdvanceDays = 60,
        bool opensOnHolidays = false) =>
        new(Bogota, buffer, interval, minNotice, maxAdvanceDays, opensOnHolidays);

    private static ProfessionalAgenda Agenda(
        IReadOnlyList<WeeklyWindow> work,
        IReadOnlyList<WeeklyWindow>? breaks = null,
        IReadOnlyList<TimeRange>? timeOff = null,
        IReadOnlyList<BusyAppointment>? appointments = null,
        int professionalId = 1) =>
        new(professionalId, work, breaks ?? [], timeOff ?? [], appointments ?? []);

    private static WeeklyWindow[] Work(DateOnly date, string start, string end) => [Window(date, start, end)];

    private static WeeklyWindow[] EveryDay(string start, string end) =>
        Enum.GetValues<DayOfWeek>().Select(d => new WeeklyWindow(d, T(start), T(end))).ToArray();

    private static WeeklyWindow Window(DateOnly date, string start, string end) => new(date.DayOfWeek, T(start), T(end));

    private static BusyAppointment Busy(DateOnly date, string start, string blockedUntil, AppointmentStatus status = AppointmentStatus.Confirmed) =>
        new(At(date, start), At(date, blockedUntil), status);

    private static DateTimeOffset At(DateOnly date, string time) => new(date.ToDateTime(T(time)), Offset);

    private static TimeOnly T(string value) => TimeOnly.ParseExact(value, "HH:mm", CultureInfo.InvariantCulture);
}
