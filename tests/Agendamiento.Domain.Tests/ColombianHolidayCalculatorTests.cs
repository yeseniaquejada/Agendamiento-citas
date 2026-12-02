using System.Globalization;
using Agendamiento.Domain.Holidays;

namespace Agendamiento.Domain.Tests;

public class ColombianHolidayCalculatorTests
{
    [Theory]
    [InlineData(2024, 3, 31)]
    [InlineData(2025, 4, 20)]
    [InlineData(2026, 4, 5)]
    [InlineData(2027, 3, 28)]
    [InlineData(2030, 4, 21)]
    public void Easter_sunday_matches_known_dates(int year, int month, int day) =>
        Assert.Equal(new DateOnly(year, month, day), ColombianHolidayCalculator.GetEasterSunday(year));

    [Fact]
    public void Holidays_2025_match_official_calendar()
    {
        // Official 2025 calendar: 18 holidays on 17 dates (Sacred Heart and Saint Peter both on June 30).
        string[] expected =
        [
            "2025-01-01", "2025-01-06", "2025-03-24", "2025-04-17", "2025-04-18", "2025-05-01",
            "2025-06-02", "2025-06-23", "2025-06-30", "2025-07-20", "2025-08-07", "2025-08-18",
            "2025-10-13", "2025-11-03", "2025-11-17", "2025-12-08", "2025-12-25",
        ];

        var actual = ColombianHolidayCalculator.GetHolidays(2025).Select(h => h.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)).ToArray();

        Assert.Equal(expected, actual);
    }

    [Fact]
    public void Holidays_2026_match_official_calendar()
    {
        string[] expected =
        [
            "2026-01-01", "2026-01-12", "2026-03-23", "2026-04-02", "2026-04-03", "2026-05-01",
            "2026-05-18", "2026-06-08", "2026-06-15", "2026-06-29", "2026-07-20", "2026-08-07",
            "2026-08-17", "2026-10-12", "2026-11-02", "2026-11-16", "2026-12-08", "2026-12-25",
        ];

        var actual = ColombianHolidayCalculator.GetHolidays(2026).Select(h => h.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)).ToArray();

        Assert.Equal(expected, actual);
    }

    [Fact]
    public void Two_holidays_on_the_same_monday_become_one_date_with_both_names()
    {
        var june30 = ColombianHolidayCalculator.GetHolidays(2025).Single(h => h.Date == new DateOnly(2025, 6, 30));

        Assert.Contains("Sagrado Corazón", june30.Name, StringComparison.Ordinal);
        Assert.Contains("San Pedro", june30.Name, StringComparison.Ordinal);
    }

    [Fact]
    public void Fixed_holiday_is_not_moved_even_on_a_weekend()
    {
        // July 20, 2025 was a Sunday and stays on Sunday.
        Assert.True(ColombianHolidayCalculator.IsHoliday(new DateOnly(2025, 7, 20)));
        Assert.False(ColombianHolidayCalculator.IsHoliday(new DateOnly(2025, 7, 21)));
    }

    [Fact]
    public void Emiliani_holiday_already_on_monday_stays()
    {
        // October 12, 2026 is a Monday.
        Assert.True(ColombianHolidayCalculator.IsHoliday(new DateOnly(2026, 10, 12)));
        Assert.False(ColombianHolidayCalculator.IsHoliday(new DateOnly(2026, 10, 19)));
    }

    [Fact]
    public void Every_moved_or_easter_based_monday_holiday_is_a_monday()
    {
        var mondayNames = new[] { "Reyes", "San José", "Ascensión", "Corpus", "Sagrado", "San Pedro", "Asunción", "Raza", "Todos los Santos", "Cartagena" };

        foreach (var holiday in ColombianHolidayCalculator.GetHolidays(2025, 2030))
        {
            if (mondayNames.Any(n => holiday.Name.Contains(n, StringComparison.Ordinal)))
            {
                Assert.Equal(DayOfWeek.Monday, holiday.Date.DayOfWeek);
            }
        }
    }

    [Fact]
    public void Range_2025_2030_has_no_duplicate_dates() =>
        Assert.Equal(
            ColombianHolidayCalculator.GetHolidays(2025, 2030).Count,
            ColombianHolidayCalculator.GetHolidays(2025, 2030).Select(h => h.Date).Distinct().Count());
}
