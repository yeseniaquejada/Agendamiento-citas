namespace Agendamiento.Domain.Holidays;

public sealed record HolidayDate(DateOnly Date, string Name);

/// <summary>
/// Colombian public holidays for any Gregorian year.
/// <list type="bullet">
/// <item>Fixed dates (Ley 51 de 1983 does not move them): Jan 1, May 1, Jul 20, Aug 7, Dec 8, Dec 25.</item>
/// <item>"Ley Emiliani" dates move to the next Monday when they do not fall on a Monday:
/// Jan 6, Mar 19, Jun 29, Aug 15, Oct 12, Nov 1, Nov 11.</item>
/// <item>Easter based: Holy Thursday and Good Friday (not moved), and Ascension (+43 days),
/// Corpus Christi (+64) and Sacred Heart (+71), which already land on a Monday.</item>
/// </list>
/// Two holidays can fall on the same Monday (for example 2025-06-30); they are returned as one date
/// with both names, because the date is what matters for the agenda.
/// </summary>
public static class ColombianHolidayCalculator
{
    public const string CountryCode = "CO";

    public static IReadOnlyList<HolidayDate> GetHolidays(int year)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(year, 1984);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(year, 9999);

        var easter = GetEasterSunday(year);
        var holidays = new List<HolidayDate>
        {
            new(new DateOnly(year, 1, 1), "Año Nuevo"),
            new(NextMonday(new DateOnly(year, 1, 6)), "Día de los Reyes Magos"),
            new(NextMonday(new DateOnly(year, 3, 19)), "Día de San José"),
            new(easter.AddDays(-3), "Jueves Santo"),
            new(easter.AddDays(-2), "Viernes Santo"),
            new(new DateOnly(year, 5, 1), "Día del Trabajo"),
            new(easter.AddDays(43), "Ascensión del Señor"),
            new(easter.AddDays(64), "Corpus Christi"),
            new(easter.AddDays(71), "Sagrado Corazón de Jesús"),
            new(NextMonday(new DateOnly(year, 6, 29)), "San Pedro y San Pablo"),
            new(new DateOnly(year, 7, 20), "Día de la Independencia"),
            new(new DateOnly(year, 8, 7), "Batalla de Boyacá"),
            new(NextMonday(new DateOnly(year, 8, 15)), "La Asunción de la Virgen"),
            new(NextMonday(new DateOnly(year, 10, 12)), "Día de la Raza"),
            new(NextMonday(new DateOnly(year, 11, 1)), "Día de Todos los Santos"),
            new(NextMonday(new DateOnly(year, 11, 11)), "Independencia de Cartagena"),
            new(new DateOnly(year, 12, 8), "Día de la Inmaculada Concepción"),
            new(new DateOnly(year, 12, 25), "Navidad"),
        };

        return holidays
            .GroupBy(h => h.Date)
            .Select(g => new HolidayDate(g.Key, string.Join(" / ", g.Select(h => h.Name))))
            .OrderBy(h => h.Date)
            .ToList();
    }

    public static IReadOnlyList<HolidayDate> GetHolidays(int fromYear, int toYear) =>
        Enumerable.Range(fromYear, toYear - fromYear + 1).SelectMany(year => GetHolidays(year)).ToList();

    public static bool IsHoliday(DateOnly date) => GetHolidays(date.Year).Any(h => h.Date == date);

    /// <summary>Anonymous Gregorian algorithm (Meeus/Jones/Butcher).</summary>
    public static DateOnly GetEasterSunday(int year)
    {
        var a = year % 19;
        var b = year / 100;
        var c = year % 100;
        var d = b / 4;
        var e = b % 4;
        var f = (b + 8) / 25;
        var g = (b - f + 1) / 3;
        var h = ((19 * a) + b - d - g + 15) % 30;
        var i = c / 4;
        var k = c % 4;
        var l = (32 + (2 * e) + (2 * i) - h - k) % 7;
        var m = (a + (11 * h) + (22 * l)) / 451;
        var month = (h + l - (7 * m) + 114) / 31;
        var day = ((h + l - (7 * m) + 114) % 31) + 1;
        return new DateOnly(year, month, day);
    }

    private static DateOnly NextMonday(DateOnly date)
    {
        var daysUntilMonday = ((int)DayOfWeek.Monday - (int)date.DayOfWeek + 7) % 7;
        return date.AddDays(daysUntilMonday);
    }
}
