namespace Agendamiento.Domain.Entities;

/// <summary>A business that uses the platform (tenant). Everything else hangs from it.</summary>
public class Business
{
    public const string DefaultTimeZoneId = "America/Bogota";

    public int Id { get; set; }

    public required string Name { get; set; }

    /// <summary>Public URL segment: /reservar/{Slug}.</summary>
    public required string Slug { get; set; }

    /// <summary>IANA time zone id. Colombia has no daylight saving time (always -05:00).</summary>
    public string TimeZoneId { get; set; } = DefaultTimeZoneId;

    /// <summary>Minutes kept free after each appointment (cleaning, preparation). 0-120.</summary>
    public short BufferMinutes { get; set; }

    /// <summary>Grid for the offered start times: 5, 10, 15, 20, 30 or 60.</summary>
    public short SlotIntervalMinutes { get; set; } = 15;

    /// <summary>Customers may cancel or reschedule up to this many minutes before the appointment.</summary>
    public short CancellationNoticeMinutes { get; set; } = 120;

    /// <summary>Minimum minutes between "now" and the first bookable slot.</summary>
    public short MinBookingNoticeMinutes { get; set; } = 60;

    /// <summary>How far ahead customers can book. 1-365.</summary>
    public short MaxAdvanceDays { get; set; } = 30;

    public bool OpensOnHolidays { get; set; }

    /// <summary>When false, public bookings are born Confirmed; when true, they start as Pending.</summary>
    public bool RequiresApproval { get; set; }

    public string? Phone { get; set; }

    public string? Email { get; set; }

    public bool IsActive { get; set; } = true;
}
