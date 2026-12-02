using Agendamiento.Application.Abstractions;
using Agendamiento.Application.Availability;
using Agendamiento.Application.Common;
using Agendamiento.Application.Notifications;
using Agendamiento.Domain.Enums;
using Agendamiento.Domain.Rules;
using Agendamiento.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;

namespace Agendamiento.Application.Booking;

public sealed record CustomerAppointmentView(
    long Id,
    int BusinessId,
    string BusinessName,
    string BusinessSlug,
    string? BusinessPhone,
    TimeZoneInfo TimeZone,
    int ServiceId,
    string ServiceName,
    int ProfessionalId,
    string ProfessionalName,
    string CustomerName,
    DateTimeOffset StartsAt,
    DateTimeOffset EndsAt,
    AppointmentStatus Status,
    decimal PriceCop,
    bool CanModify,
    DateTimeOffset ModifyDeadline);

public static class CustomerLinkErrors
{
    public static readonly Error InvalidLink = new("link.invalid", "El enlace no es válido o la cita ya no existe.");
    public static readonly Error OutsidePolicy = new("link.outside_policy", "Ya no es posible cambiar esta cita en línea. Comunícate con el negocio.");
}

/// <summary>
/// What a customer can do with the secret link of the e-mail (/cita/{token}), without an account.
/// The token is hashed and looked up by its unique index; the cancellation policy is enforced here.
/// </summary>
public sealed class CustomerAppointmentService(
    IAppDbContextFactory dbFactory,
    IAppointmentBookingStore store,
    IAvailabilityService availability,
    IBookingNotifier notifier,
    TimeProvider clock)
{
    public async Task<Result<CustomerAppointmentView>> GetAsync(string? token, CancellationToken cancellationToken = default)
    {
        if (!AppointmentToken.TryHash(token, out var hash))
        {
            return CustomerLinkErrors.InvalidLink;
        }

        // No tenant yet: the token itself identifies the business, so this single lookup skips the tenant filter.
        await using var db = dbFactory.CreateForBusiness(0);
        var row = await db.Appointments.AsNoTracking()
            .IgnoreQueryFilters()
            .Where(a => a.TokenHash == hash)
            .Select(a => new
            {
                a.Id,
                a.BusinessId,
                a.ServiceId,
                Service = a.Service!.Name,
                a.ProfessionalId,
                Professional = a.Professional!.DisplayName,
                Customer = a.Customer!.FullName,
                a.StartsAt,
                a.EndsAt,
                a.Status,
                a.PriceCop,
            })
            .FirstOrDefaultAsync(cancellationToken);
        if (row is null)
        {
            return CustomerLinkErrors.InvalidLink;
        }

        var business = await db.Businesses.AsNoTracking()
            .Where(b => b.Id == row.BusinessId)
            .Select(b => new { b.Name, b.Slug, b.Phone, b.TimeZoneId, b.CancellationNoticeMinutes })
            .FirstAsync(cancellationToken);

        var deadline = row.StartsAt.AddMinutes(-business.CancellationNoticeMinutes);
        var canModify = row.Status.OccupiesAgenda()
                        && CancellationPolicy.CustomerCanModify(row.StartsAt, business.CancellationNoticeMinutes, clock.GetUtcNow());

        return new CustomerAppointmentView(
            row.Id, row.BusinessId, business.Name, business.Slug, business.Phone, TimeZoneInfo.FindSystemTimeZoneById(business.TimeZoneId),
            row.ServiceId, row.Service, row.ProfessionalId, row.Professional, row.Customer,
            row.StartsAt, row.EndsAt, row.Status, row.PriceCop, canModify, deadline);
    }

    public async Task<Result> CancelAsync(string? token, CancellationToken cancellationToken = default)
    {
        var found = await GetAsync(token, cancellationToken);
        if (found.IsFailure)
        {
            return found.Error;
        }

        var view = found.Value;
        if (!view.CanModify)
        {
            return CustomerLinkErrors.OutsidePolicy;
        }

        await using (var db = dbFactory.CreateForBusiness(view.BusinessId))
        {
            db.ActorTypeOverride = ActorType.CustomerToken;
            var appointment = await db.Appointments.FirstAsync(a => a.Id == view.Id, cancellationToken);
            appointment.ChangeStatus(AppointmentStatus.Cancelled, clock.GetUtcNow(), view.CustomerName);
            await db.SaveChangesAsync(cancellationToken);
        }

        await notifier.SendCancelledAsync(view.BusinessId, view.Id, cancellationToken);
        return Result.Success();
    }

    /// <summary>Slots offered to move the appointment: same professional and service, ignoring the appointment itself.</summary>
    public async Task<Result<IReadOnlyList<AvailableSlot>>> GetRescheduleSlotsAsync(string? token, DateOnly date, CancellationToken cancellationToken = default)
    {
        var found = await GetAsync(token, cancellationToken);
        if (found.IsFailure)
        {
            return Result.Failure<IReadOnlyList<AvailableSlot>>(found.Error);
        }

        var v = found.Value;
        if (!v.CanModify)
        {
            return Result.Failure<IReadOnlyList<AvailableSlot>>(CustomerLinkErrors.OutsidePolicy);
        }

        var slots = await availability.GetSlotsAsync(new SlotQuery(v.BusinessId, v.ServiceId, v.ProfessionalId, date, v.Id), cancellationToken);
        return Result.Success(slots);
    }

    public async Task<Result> RescheduleAsync(string? token, DateTimeOffset newStartsAt, CancellationToken cancellationToken = default)
    {
        var found = await GetAsync(token, cancellationToken);
        if (found.IsFailure)
        {
            return found.Error;
        }

        var v = found.Value;
        if (!v.CanModify)
        {
            return CustomerLinkErrors.OutsidePolicy;
        }

        var local = TimeZoneInfo.ConvertTime(newStartsAt, v.TimeZone);
        var offered = await availability.GetCandidatesAsync(
            new SlotQuery(v.BusinessId, v.ServiceId, v.ProfessionalId, DateOnly.FromDateTime(local.DateTime), v.Id),
            local,
            cancellationToken);
        if (offered.Count == 0)
        {
            return BookingErrors.SlotTaken;
        }

        var moved = await store.RescheduleAsync(
            new RescheduleAppointmentRequest(v.Id, v.BusinessId, local, null, ActorType.CustomerToken, null, v.CustomerName),
            cancellationToken);
        if (moved.IsSuccess)
        {
            await notifier.SendRescheduledAsync(v.BusinessId, v.Id, cancellationToken);
        }

        return moved;
    }
}
