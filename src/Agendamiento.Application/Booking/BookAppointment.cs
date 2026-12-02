using Agendamiento.Application.Abstractions;
using Agendamiento.Application.Common;
using Agendamiento.Domain.Enums;
using Agendamiento.Domain.ValueObjects;
using FluentValidation;

namespace Agendamiento.Application.Booking;

/// <summary>
/// Book an appointment. The business is NOT part of the command: it comes from <see cref="ITenantContext"/>,
/// so a caller cannot book into another business by changing an id.
/// </summary>
public sealed record BookAppointmentCommand(
    int ProfessionalId,
    int ServiceId,
    DateTimeOffset StartsAt,
    string CustomerFullName,
    string CustomerPhone,
    string? CustomerEmail,
    AppointmentSource Source);

public sealed class BookAppointmentValidator : AbstractValidator<BookAppointmentCommand>
{
    public BookAppointmentValidator()
    {
        RuleFor(c => c.ProfessionalId).GreaterThan(0).WithMessage("Elige un profesional.");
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
    ICurrentUser currentUser)
{
    public async Task<Result<BookingConfirmation>> HandleAsync(BookAppointmentCommand command, CancellationToken cancellationToken = default)
    {
        if (!tenant.HasTenant)
        {
            return BookingErrors.NoTenant;
        }

        var validation = await validator.ValidateAsync(command, cancellationToken);
        if (!validation.IsValid)
        {
            return BookingErrors.Validation(validation.Errors[0].ErrorMessage);
        }

        // Stored in the business offset so the persisted LocalDate/LocalHour columns are local.
        var startsAt = TimeZoneInfo.ConvertTime(command.StartsAt, tenant.TimeZone);
        var phone = PhoneNumber.Parse(command.CustomerPhone);
        var token = AppointmentToken.Generate();
        var isPanel = command.Source == AppointmentSource.Panel;

        var request = new CreateAppointmentRequest(
            tenant.BusinessId,
            command.ProfessionalId,
            command.ServiceId,
            startsAt,
            command.CustomerFullName.Trim(),
            phone.Value,
            string.IsNullOrWhiteSpace(command.CustomerEmail) ? null : command.CustomerEmail.Trim(),
            command.Source,
            token.Hash,
            isPanel ? ActorType.User : ActorType.CustomerToken,
            isPanel ? currentUser.UserId : null,
            isPanel ? currentUser.UserName : command.CustomerFullName.Trim());

        var created = await store.CreateAsync(request, cancellationToken);
        return created.IsSuccess
            ? Result.Success(new BookingConfirmation(created.Value, token.PlainValue, startsAt))
            : created.Error;
    }
}
