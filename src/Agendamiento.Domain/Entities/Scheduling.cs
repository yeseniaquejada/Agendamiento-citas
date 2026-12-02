using Agendamiento.Domain.Common;

namespace Agendamiento.Domain.Entities;

/// <summary>Weekly working window. A day can have several windows (split shift 8-12 and 14-19).</summary>
public class WorkingHours : ITenantOwned
{
    public int Id { get; set; }

    public int BusinessId { get; set; }

    public int ProfessionalId { get; set; }

    public DayOfWeek DayOfWeek { get; set; }

    public TimeOnly StartTime { get; set; }

    public TimeOnly EndTime { get; set; }
}

/// <summary>Fixed weekly break, such as lunch from 12:30 to 13:30.</summary>
public class BreakTime : ITenantOwned
{
    public int Id { get; set; }

    public int BusinessId { get; set; }

    public int ProfessionalId { get; set; }

    public DayOfWeek DayOfWeek { get; set; }

    public TimeOnly StartTime { get; set; }

    public TimeOnly EndTime { get; set; }
}

/// <summary>Blocked period: vacation, medical appointment, closed day. ProfessionalId null blocks the whole business.</summary>
public class TimeOff : ITenantOwned
{
    public int Id { get; set; }

    public int BusinessId { get; set; }

    public int? ProfessionalId { get; set; }

    public DateTimeOffset StartsAt { get; set; }

    public DateTimeOffset EndsAt { get; set; }

    public string? Reason { get; set; }
}

/// <summary>Public holiday. Global table (no BusinessId), filled from <see cref="Holidays.ColombianHolidayCalculator"/>.</summary>
public class Holiday
{
    public DateOnly Date { get; set; }

    public required string CountryCode { get; set; }

    public required string Name { get; set; }
}
