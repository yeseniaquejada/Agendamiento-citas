using Agendamiento.Application.Abstractions;
using Agendamiento.Application.Availability;
using Agendamiento.Application.Common;
using Agendamiento.Application.Notifications;
using Agendamiento.Domain.Enums;
using Agendamiento.Domain.ValueObjects;
using FluentValidation;

namespace Agendamiento.Application.Booking;

/// <summary>
/// Book an appointment. The business is NOT part of the command: the panel takes it from <see cref="ITenantContext"/>
/// and the public page from the URL slug (<see cref="BookingTarget"/>), so a caller cannot book into another business by changing an id.
/// </summary>
/// <param name="ProfessionalId">Null means "any professional".</param>
public sealed record BookAppointmentCommand(
    int? ProfessionalId,
    int ServiceId,
    DateTimeOffset StartsAt,
    string CustomerFullName,
    string CustomerPhone,
    string? CustomerEmail,
    AppointmentSource Source);

/// <summary>Business resolved by the caller from a trusted source (claim or slug).</summary>
public sealed record BookingTarget(int BusinessId, TimeZoneInfo TimeZone);

public sealed class BookAppointmentValidator : AbstractValidator<BookAppointmentCommand>
{
    public BookAppointmentValidator()
    {
        RuleFor(c => c.ProfessionalId).GreaterThan(0).When(c => c.ProfessionalId is not null).WithMessage("Elige un profesional.");
        RuleFor(c => c.ServiceId).GreaterThan(0).WithMessage("Elige un servicio.");
        RuleFor(c => c.StartsAt)
            .Must(s => s.Second == 0 && s.Millisecond == 0 && s.Minute % 5 == 0)
            .WithMessage("La hora de inicio no es válida.");
        RuleFor(c => c.CustomerFullName)
            .Cascade(CascadeMode.Stop)
            .NotEmpty().WithMessage("Escribe tu nombre.")
            .MaximumLength(120).WithMessage("El nombre admite máximo 120 caracteres.");
        RuleFor(c => c.CustomerPhone)
            .Must(p => PhoneNumber.TryParse(p, out _))
            .WithMessage("Escribe un celular válido, por ejemplo 300 123 4567.");
        RuleFor(c => c.CustomerEmail)
            .MaximumLength(254).WithMessage("El correo es demasiado largo.")
            .EmailAddress().WithMessage("Escribe un correo válido.")
            .When(c => !string.IsNullOrWhiteSpace(c.CustomerEmail));
        RuleFor(c => c.Source).IsInEnum();
    }
}

public sealed class BookAppointmentHandler(
    IAppointmentBookingStore store,
    IValidator<BookAppointmentCommand> validator,
    ITenantContext tenant,
    ICurrentUser currentUser,
    IAvailabilityService availability,
    IBookingNotifier notifier)
{
    /// <summary>Panel: the business comes from the signed-in user.</summary>
    public Task<Result<BookingConfirmation>> HandleAsync(BookAppointmentCommand command, CancellationToken cancellationToken = default) =>
        tenant.HasTenant
            ? HandleForBusinessAsync(new BookingTarget(tenant.BusinessId, tenant.TimeZone), command, cancellationToken)
            : Task.FromResult<Result<BookingConfirmation>>(BookingErrors.NoTenant);

    /// <summary>Public page: the business comes from the slug.</summary>
    public async Task<Result<BookingConfirmation>> HandleForBusinessAsync(
        BookingTarget target,
        BookAppointmentCommand command,
        CancellationToken cancellationToken = default)
    {
        var validation = await validator.ValidateAsync(command, cancellationToken);
        if (!validation.IsValid)
        {
            return BookingErrors.Validation(validation.Errors[0].ErrorMessage);
        }

        var isPanel = command.Source == AppointmentSource.Panel;

        // A professional can only book into their own agenda.
        if (isPanel && !currentUser.IsAdmin && currentUser.ProfessionalId is { } own && command.ProfessionalId != own)
        {
            return CommonErrors.Forbidden;
        }

        // Stored in the business offset so the persisted LocalDate/LocalHour columns are local.
        var startsAt = TimeZoneInfo.ConvertTime(command.StartsAt, target.TimeZone);

        // Public bookings must match an offered slot (working hours, breaks, holidays, notice).
        // The panel may book outside the offered slots (walk-ins, extra hours); the SP still forbids overlaps.
        IReadOnlyList<int> candidates = !isPanel || command.ProfessionalId is null
            ? await availability.GetCandidatesAsync(
                new SlotQuery(target.BusinessId, command.ServiceId, command.ProfessionalId, DateOnly.FromDateTime(startsAt.DateTime)),
                startsAt,
                cancellationToken)
            : [command.ProfessionalId.Value];
        if (candidates.Count == 0)
        {
            return BookingErrors.SlotTaken;
        }

        var phone = PhoneNumber.Parse(command.CustomerPhone);
        var token = AppointmentToken.Generate();
        var name = command.CustomerFullName.Trim();
        var email = string.IsNullOrWhiteSpace(command.CustomerEmail) ? null : command.CustomerEmail.Trim();

        // "Any professional": try the least busy first; if someone takes that slot meanwhile, try the next one.
        foreach (var professionalId in candidates)
        {
            var request = new CreateAppointmentRequest(
                target.BusinessId,
                professionalId,
                command.ServiceId,
                startsAt,
                name,
                phone.Value,
                email,
                command.Source,
                token.Hash,
                isPanel ? ActorType.User : ActorType.CustomerToken,
                isPanel ? currentUser.UserId : null,
                isPanel ? currentUser.UserName : name);

            var created = await store.CreateAsync(request, cancellationToken);
            if (created.IsSuccess)
            {
                await notifier.SendConfirmationAsync(target.BusinessId, created.Value, token.PlainValue, cancellationToken);
                return Result.Success(new BookingConfirmation(created.Value, token.PlainValue, startsAt, professionalId));
            }

            if (created.Error != BookingErrors.SlotTaken)
            {
                return created.Error;
            }
        }

        return BookingErrors.SlotTaken;
    }
}
