using Agendamiento.Application.Common;
using Agendamiento.Domain.Enums;

namespace Agendamiento.Application.Booking;

/// <summary>Parameters of booking.usp_CreateAppointment. Duration, price and buffer are read by the SP, not trusted from the caller.</summary>
public sealed record CreateAppointmentRequest(
    int BusinessId,
    int ProfessionalId,
    int ServiceId,
    DateTimeOffset StartsAt,
    string CustomerFullName,
    string CustomerPhoneE164,
    string? CustomerEmail,
    AppointmentSource Source,
    byte[] TokenHash,
    ActorType ActorType,
    string? ActorUserId,
    string? CreatedBy);

/// <summary>Parameters of booking.usp_RescheduleAppointment. Duration and buffer stay frozen.</summary>
public sealed record RescheduleAppointmentRequest(
    long AppointmentId,
    int BusinessId,
    DateTimeOffset NewStartsAt,
    int? NewProfessionalId,
    ActorType ActorType,
    string? ActorUserId,
    string? UpdatedBy);

/// <summary>Errors returned by the booking stored procedures (THROW 5000x) and by the use cases.</summary>
public static class BookingErrors
{
    public static readonly Error SlotTaken = new("booking.slot_taken", "Ese horario acaba de ser tomado. Elige otro, por favor.");
    public static readonly Error ProfessionalUnavailable = new("booking.professional_unavailable", "El profesional no está disponible en este negocio.");
    public static readonly Error ServiceNotOffered = new("booking.service_not_offered", "El profesional no presta ese servicio.");
    public static readonly Error ServiceUnavailable = new("booking.service_unavailable", "El servicio no está disponible.");
    public static readonly Error BusinessUnavailable = new("booking.business_unavailable", "El negocio no está recibiendo reservas.");
    public static readonly Error AppointmentNotFound = new("booking.appointment_not_found", "No encontramos la cita.");
    public static readonly Error AppointmentNotActive = new("booking.appointment_not_active", "La cita ya no está activa y no se puede reprogramar.");
    public static readonly Error NoTenant = new("booking.no_tenant", "No se pudo identificar el negocio.");

    public static Error Validation(string message) => new("booking.validation", message);
}

public sealed record BookingConfirmation(long AppointmentId, string Token, DateTimeOffset StartsAt, int ProfessionalId);
