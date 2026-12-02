using System.Globalization;
using Agendamiento.Domain.Enums;

namespace Agendamiento.Application.Common;

public static class CommonErrors
{
    public static readonly Error Forbidden = new("common.forbidden", "No tienes permiso para hacer esto.");
    public static readonly Error NotFound = new("common.not_found", "No encontramos lo que buscas.");

    public static Error Validation(string message) => new("common.validation", message);
}

/// <summary>Spanish (Colombia) display helpers shared by e-mails and pages.</summary>
public static class Display
{
    public static readonly CultureInfo Culture = CultureInfo.GetCultureInfo("es-CO");

    /// <summary>"martes 10 de marzo de 2026".</summary>
    public static string LongDate(DateTimeOffset value) => value.ToString("dddd d 'de' MMMM 'de' yyyy", Culture);

    /// <summary>"martes 10 de marzo".</summary>
    public static string DayAndMonth(DateOnly value) => value.ToString("dddd d 'de' MMMM", Culture);

    /// <summary>"10:30 a. m.".</summary>
    public static string Time(DateTimeOffset value) => value.ToString("h:mm tt", Culture);

    public static string Status(AppointmentStatus status) => status switch
    {
        AppointmentStatus.Pending => "Pendiente",
        AppointmentStatus.Confirmed => "Confirmada",
        AppointmentStatus.Completed => "Completada",
        AppointmentStatus.Cancelled => "Cancelada",
        AppointmentStatus.NoShow => "No asistió",
        _ => status.ToString(),
    };

    public static string Minutes(int minutes) => minutes switch
    {
        < 60 => $"{minutes} min",
        _ when minutes % 60 == 0 => $"{minutes / 60} h",
        _ => $"{minutes / 60} h {minutes % 60} min",
    };
}
