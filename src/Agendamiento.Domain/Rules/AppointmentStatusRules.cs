using Agendamiento.Domain.Enums;

namespace Agendamiento.Domain.Rules;

public static class AppointmentStatusRules
{
    /// <summary>Only pending and confirmed appointments take up time in the agenda.</summary>
    public static bool OccupiesAgenda(this AppointmentStatus status) =>
        status is AppointmentStatus.Pending or AppointmentStatus.Confirmed;

    public static bool IsFinal(this AppointmentStatus status) =>
        status is AppointmentStatus.Completed or AppointmentStatus.Cancelled or AppointmentStatus.NoShow;

    /// <summary>
    /// Allowed transitions:
    /// Pending -> Confirmed | Cancelled;
    /// Confirmed -> Completed | NoShow | Cancelled.
    /// Completed, Cancelled and NoShow are final.
    /// </summary>
    public static bool CanTransition(AppointmentStatus from, AppointmentStatus to) => (from, to) switch
    {
        (AppointmentStatus.Pending, AppointmentStatus.Confirmed) => true,
        (AppointmentStatus.Pending, AppointmentStatus.Cancelled) => true,
        (AppointmentStatus.Confirmed, AppointmentStatus.Completed) => true,
        (AppointmentStatus.Confirmed, AppointmentStatus.NoShow) => true,
        (AppointmentStatus.Confirmed, AppointmentStatus.Cancelled) => true,
        _ => false,
    };
}
