using Agendamiento.Application.Abstractions;
using Agendamiento.Domain.Entities;
using Agendamiento.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Agendamiento.Application.Notifications;

public interface IBookingNotifier
{
    /// <param name="token">Plain link token. It only exists right after booking; the database keeps the hash.</param>
    Task SendConfirmationAsync(int businessId, long appointmentId, string token, CancellationToken cancellationToken = default);

    Task SendRescheduledAsync(int businessId, long appointmentId, CancellationToken cancellationToken = default);

    Task SendCancelledAsync(int businessId, long appointmentId, CancellationToken cancellationToken = default);
}

/// <summary>
/// Sends the customer e-mails and records each attempt in booking.NotificationLog.
/// A failing mail server never breaks a booking: errors are logged and stored, not thrown.
/// </summary>
public sealed class BookingNotifier(
    IAppDbContextFactory dbFactory,
    IEmailSender emailSender,
    IPublicLinks links,
    TimeProvider clock,
    ILogger<BookingNotifier> logger) : IBookingNotifier
{
    public Task SendConfirmationAsync(int businessId, long appointmentId, string token, CancellationToken cancellationToken = default) =>
        SendAsync(businessId, appointmentId, NotificationType.Confirmation, d => EmailTemplates.Confirmation(d, links.ManageAppointment(token)), cancellationToken);

    public Task SendRescheduledAsync(int businessId, long appointmentId, CancellationToken cancellationToken = default) =>
        SendAsync(businessId, appointmentId, NotificationType.Confirmation, EmailTemplates.Rescheduled, cancellationToken);

    public Task SendCancelledAsync(int businessId, long appointmentId, CancellationToken cancellationToken = default) =>
        SendAsync(businessId, appointmentId, NotificationType.Cancellation, d => EmailTemplates.Cancelled(d, links.Booking(d.BusinessSlug)), cancellationToken);

    private async Task SendAsync(
        int businessId,
        long appointmentId,
        NotificationType type,
        Func<EmailDetails, (string Subject, string Html, string Text)> render,
        CancellationToken ct)
    {
        try
        {
            await using var db = dbFactory.CreateForBusiness(businessId);
            var appointment = await db.Appointments.AsNoTracking()
                .Where(a => a.Id == appointmentId)
                .Select(a => new
                {
                    a.Customer!.FullName,
                    a.Customer.Email,
                    Service = a.Service!.Name,
                    Professional = a.Professional!.DisplayName,
                    a.StartsAt,
                    a.PriceCop,
                })
                .FirstOrDefaultAsync(ct);

            if (appointment?.Email is not { Length: > 0 } email)
            {
                return; // Customers may book with phone only.
            }

            var business = await db.Businesses.AsNoTracking()
                .Where(b => b.Id == businessId)
                .Select(b => new { b.Name, b.Slug, b.Phone })
                .FirstAsync(ct);
            var details = new EmailDetails(
                appointment.FullName, email, business.Name, business.Slug, business.Phone,
                appointment.Service, appointment.Professional, appointment.StartsAt, appointment.PriceCop);

            var log = new NotificationLog
            {
                AppointmentId = appointmentId,
                BusinessId = businessId,
                Type = type,
                Channel = NotificationChannel.Email,
                Status = NotificationStatus.Pending,
                Attempts = 1,
            };
            db.NotificationLogs.Add(log);

            try
            {
                var (subject, html, text) = render(details);
                await emailSender.SendAsync(new EmailMessage(email, details.CustomerName, subject, html, text), ct);
                log.Status = NotificationStatus.Sent;
                log.SentAt = clock.GetUtcNow();
            }
#pragma warning disable CA1031 // Any SMTP failure must be recorded, not thrown.
            catch (Exception ex) when (ex is not OperationCanceledException)
#pragma warning restore CA1031
            {
                logger.LogWarning(ex, "E-mail {Type} for appointment {AppointmentId} failed.", type, appointmentId);
                log.Status = NotificationStatus.Failed;
                log.Error = ex.Message.Length > 1000 ? ex.Message[..1000] : ex.Message;
            }

            await db.SaveChangesAsync(ct);
        }
#pragma warning disable CA1031 // Notifications are best effort.
        catch (Exception ex) when (ex is not OperationCanceledException)
#pragma warning restore CA1031
        {
            logger.LogError(ex, "Could not record notification {Type} for appointment {AppointmentId}.", type, appointmentId);
        }
    }
}

public sealed record EmailDetails(
    string CustomerName,
    string? CustomerEmail,
    string BusinessName,
    string BusinessSlug,
    string? BusinessPhone,
    string ServiceName,
    string ProfessionalName,
    DateTimeOffset StartsAt,
    decimal PriceCop);
