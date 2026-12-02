using Agendamiento.Domain.Common;

namespace Agendamiento.Domain.Entities;

/// <summary>A person who attends appointments (barber, stylist, therapist...).</summary>
public class Professional : ITenantOwned
{
    public int Id { get; set; }

    public int BusinessId { get; set; }

    /// <summary>Login of the professional, when they have one.</summary>
    public string? UserId { get; set; }

    public required string DisplayName { get; set; }

    /// <summary>#RRGGBB used in the panel calendar.</summary>
    public string ColorHex { get; set; } = "#4F46E5";

    public bool IsActive { get; set; } = true;

    public Business? Business { get; set; }

    public ICollection<ProfessionalService> Services { get; } = [];

    public ICollection<WorkingHours> WorkingHours { get; } = [];

    public ICollection<BreakTime> BreakTimes { get; } = [];
}

/// <summary>Something the business sells, with a fixed duration and price.</summary>
public class Service : ITenantOwned
{
    public int Id { get; set; }

    public int BusinessId { get; set; }

    public required string Name { get; set; }

    /// <summary>5-480, multiple of 5.</summary>
    public short DurationMinutes { get; set; }

    /// <summary>Price in COP, no decimals.</summary>
    public decimal PriceCop { get; set; }

    public string ColorHex { get; set; } = "#0EA5E9";

    public bool IsActive { get; set; } = true;

    public ICollection<ProfessionalService> Professionals { get; } = [];
}

/// <summary>Which professional offers which service. BusinessId is part of the key so both sides belong to the same business.</summary>
public class ProfessionalService : ITenantOwned
{
    public int BusinessId { get; set; }

    public int ProfessionalId { get; set; }

    public int ServiceId { get; set; }

    public Professional? Professional { get; set; }

    public Service? Service { get; set; }
}
