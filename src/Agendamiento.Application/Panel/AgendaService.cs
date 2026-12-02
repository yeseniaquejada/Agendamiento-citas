using Agendamiento.Application.Abstractions;
using Agendamiento.Application.Booking;
using Agendamiento.Application.Common;
using Agendamiento.Application.Notifications;
using Agendamiento.Domain.Common;
using Agendamiento.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace Agendamiento.Application.Panel;

public sealed record CalendarItem(
    long Id,
    DateTimeOffset StartsAt,
    DateTimeOffset EndsAt,
    AppointmentStatus Status,
    AppointmentSource Source,
    int ProfessionalId,
    string ProfessionalName,
    string ProfessionalColor,
    int ServiceId,
    string ServiceName,
    string ServiceColor,
    int CustomerId,
    string CustomerName,
    string CustomerPhone,
    decimal PriceCop);

public sealed record AgendaResource(int Id, string Name, string ColorHex, bool IsActive);

public sealed record ServiceOption(int Id, string Name, int DurationMinutes, decimal PriceCop, string ColorHex, IReadOnlyList<int> ProfessionalIds);

public sealed record AuditEntry(DateTimeOffset ChangedAt, AuditAction Action, ActorType ActorType, string Changes);

public sealed record AppointmentDetail(CalendarItem Item, string? CustomerEmail, string? CreatedBy, DateTimeOffset CreatedAt, IReadOnlyList<AuditEntry> History);

/// <summary>
/// Panel agenda. Admins see the whole business; professionals only their own appointments.
/// The tenant filter already limits every query to the signed-in user's business.
/// </summary>
public sealed class AgendaService(
    IAppDbContextFactory dbFactory,
    ICurrentUser currentUser,
    ITenantContext tenant,
    IAppointmentBookingStore store,
    IBookingNotifier notifier,
    TimeProvider clock)
{
    public TimeZoneInfo TimeZone => tenant.TimeZone;

    public DateOnly Today => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), tenant.TimeZone).DateTime);

    /// <summary>Appointments whose local date is in [from, toExclusive). Uses IX_Appointment_BusinessId_LocalDate.</summary>
    public async Task<IReadOnlyList<CalendarItem>> GetRangeAsync(DateOnly from, DateOnly toExclusive, int? professionalId, CancellationToken ct = default)
    {
        await using var db = dbFactory.Create();
        var query = db.Appointments.AsNoTracking().Where(a => a.LocalDate >= from && a.LocalDate < toExclusive);

        var scope = ScopeProfessional(professionalId);
        if (scope is not null)
        {
            query = query.Where(a => a.ProfessionalId == scope);
        }

        return await query
            .OrderBy(a => a.StartsAt)
            .Select(a => new CalendarItem(
                a.Id, a.StartsAt, a.EndsAt, a.Status, a.Source,
                a.ProfessionalId, a.Professional!.DisplayName, a.Professional.ColorHex,
                a.ServiceId, a.Service!.Name, a.Service.ColorHex,
                a.CustomerId, a.Customer!.FullName, a.Customer.PhoneE164,
                a.PriceCop))
            .ToListAsync(ct);
    }

    public async Task<IReadOnlyList<AgendaResource>> GetProfessionalsAsync(CancellationToken ct = default)
    {
        await using var db = dbFactory.Create();
        var query = db.Professionals.AsNoTracking();
        if (!currentUser.IsAdmin)
        {
            var own = currentUser.ProfessionalId ?? -1;
            query = query.Where(p => p.Id == own);
        }

        return await query.OrderBy(p => p.DisplayName)
            .Select(p => new AgendaResource(p.Id, p.DisplayName, p.ColorHex, p.IsActive))
            .ToListAsync(ct);
    }

    public async Task<IReadOnlyList<ServiceOption>> GetServicesAsync(CancellationToken ct = default)
    {
        await using var db = dbFactory.Create();
        return await db.Services.AsNoTracking()
            .Where(s => s.IsActive)
            .OrderBy(s => s.Name)
            .Select(s => new ServiceOption(s.Id, s.Name, s.DurationMinutes, s.PriceCop, s.ColorHex,
                s.Professionals.Select(p => p.ProfessionalId).ToList()))
            .ToListAsync(ct);
    }

    public async Task<Result<AppointmentDetail>> GetDetailAsync(long id, CancellationToken ct = default)
    {
        await using var db = dbFactory.Create();
        var scope = ScopeProfessional(null);
        var row = await db.Appointments.AsNoTracking()
            .Where(a => a.Id == id && (scope == null || a.ProfessionalId == scope))
            .Select(a => new
            {
                Item = new CalendarItem(
                    a.Id, a.StartsAt, a.EndsAt, a.Status, a.Source,
                    a.ProfessionalId, a.Professional!.DisplayName, a.Professional.ColorHex,
                    a.ServiceId, a.Service!.Name, a.Service.ColorHex,
                    a.CustomerId, a.Customer!.FullName, a.Customer.PhoneE164,
                    a.PriceCop),
                a.Customer.Email,
                a.CreatedBy,
                a.CreatedAt,
            })
            .FirstOrDefaultAsync(ct);
        if (row is null)
        {
            return Result.Failure<AppointmentDetail>(CommonErrors.NotFound);
        }

        var history = await db.AppointmentAudits.AsNoTracking()
            .Where(h => h.AppointmentId == id)
            .OrderBy(h => h.ChangedAt)
            .Select(h => new AuditEntry(h.ChangedAt, h.Action, h.ActorType, h.Changes))
            .ToListAsync(ct);

        return new AppointmentDetail(row.Item, row.Email, row.CreatedBy, row.CreatedAt, history);
    }

    public async Task<Result> ChangeStatusAsync(long id, AppointmentStatus newStatus, CancellationToken ct = default)
    {
        await using (var db = dbFactory.Create())
        {
            var appointment = await db.Appointments.FirstOrDefaultAsync(a => a.Id == id, ct);
            if (appointment is null)
            {
                return CommonErrors.NotFound;
            }

            if (!CanManage(appointment.ProfessionalId))
            {
                return CommonErrors.Forbidden;
            }

            try
            {
                appointment.ChangeStatus(newStatus, clock.GetUtcNow(), currentUser.UserName);
            }
            catch (DomainException)
            {
                return CommonErrors.Validation($"Una cita {Display.Status(appointment.Status).ToLowerInvariant()} no puede pasar a {Display.Status(newStatus).ToLowerInvariant()}.");
            }

            await db.SaveChangesAsync(ct);
        }

        if (newStatus == AppointmentStatus.Cancelled)
        {
            await notifier.SendCancelledAsync(tenant.BusinessId, id, ct);
        }

        return Result.Success();
    }

    public async Task<Result> RescheduleAsync(long id, DateTimeOffset newStartsAt, int? newProfessionalId, CancellationToken ct = default)
    {
        int currentProfessional;
        await using (var db = dbFactory.Create())
        {
            var found = await db.Appointments.AsNoTracking().Where(a => a.Id == id).Select(a => (int?)a.ProfessionalId).FirstOrDefaultAsync(ct);
            if (found is null)
            {
                return CommonErrors.NotFound;
            }

            currentProfessional = found.Value;
        }

        if (!CanManage(currentProfessional) || (newProfessionalId is { } target && !CanManage(target)))
        {
            return CommonErrors.Forbidden;
        }

        var local = TimeZoneInfo.ConvertTime(newStartsAt, tenant.TimeZone);
        var moved = await store.RescheduleAsync(
            new RescheduleAppointmentRequest(id, tenant.BusinessId, local, newProfessionalId, ActorType.User, currentUser.UserId, currentUser.UserName),
            ct);
        if (moved.IsSuccess)
        {
            await notifier.SendRescheduledAsync(tenant.BusinessId, id, ct);
        }

        return moved;
    }

    /// <summary>Professionals are always limited to their own agenda, whatever the filter says.</summary>
    private int? ScopeProfessional(int? requested) =>
        currentUser.IsAdmin ? requested : currentUser.ProfessionalId ?? -1;

    private bool CanManage(int professionalId) =>
        currentUser.IsAdmin || currentUser.ProfessionalId == professionalId;
}
