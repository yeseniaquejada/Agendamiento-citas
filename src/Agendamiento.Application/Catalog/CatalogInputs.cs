using System.Text.RegularExpressions;
using Agendamiento.Application.Availability;
using FluentValidation;

namespace Agendamiento.Application.Catalog;

public sealed record ServiceInput(int? Id, string Name, int DurationMinutes, decimal PriceCop, string ColorHex, bool IsActive, IReadOnlyList<int> ProfessionalIds);

public sealed record ProfessionalInput(int? Id, string DisplayName, string ColorHex, bool IsActive, IReadOnlyList<int> ServiceIds);

public sealed record ScheduleInput(IReadOnlyList<WeeklyWindow> WorkingHours, IReadOnlyList<WeeklyWindow> Breaks);

/// <param name="ProfessionalId">Null blocks the whole business.</param>
public sealed record TimeOffInput(int? ProfessionalId, DateTimeOffset StartsAt, DateTimeOffset EndsAt, string? Reason);

public sealed record BusinessSettingsInput(
    string Name,
    string? Phone,
    string? Email,
    int BufferMinutes,
    int SlotIntervalMinutes,
    int CancellationNoticeMinutes,
    int MinBookingNoticeMinutes,
    int MaxAdvanceDays,
    bool OpensOnHolidays,
    bool RequiresApproval);

internal static partial class Rules
{
    public static readonly int[] SlotIntervals = [5, 10, 15, 20, 30, 60];

    [GeneratedRegex("^#[0-9A-Fa-f]{6}$")]
    public static partial Regex ColorHex();
}

public sealed class ServiceInputValidator : AbstractValidator<ServiceInput>
{
    public ServiceInputValidator()
    {
        RuleFor(s => s.Name).NotEmpty().WithMessage("Escribe el nombre del servicio.").MaximumLength(80).WithMessage("Máximo 80 caracteres.");
        RuleFor(s => s.DurationMinutes).InclusiveBetween(5, 480).WithMessage("La duración va de 5 a 480 minutos.")
            .Must(d => d % 5 == 0).WithMessage("La duración debe ser múltiplo de 5 minutos.");
        RuleFor(s => s.PriceCop).GreaterThanOrEqualTo(0).WithMessage("El precio no puede ser negativo.")
            .LessThan(1_000_000_000).WithMessage("El precio es demasiado alto.")
            .Must(p => decimal.Truncate(p) == p).WithMessage("El precio va sin decimales.");
        RuleFor(s => s.ColorHex).Matches(Rules.ColorHex()).WithMessage("Elige un color válido.");
    }
}

public sealed class ProfessionalInputValidator : AbstractValidator<ProfessionalInput>
{
    public ProfessionalInputValidator()
    {
        RuleFor(p => p.DisplayName).NotEmpty().WithMessage("Escribe el nombre.").MaximumLength(80).WithMessage("Máximo 80 caracteres.");
        RuleFor(p => p.ColorHex).Matches(Rules.ColorHex()).WithMessage("Elige un color válido.");
    }
}

public sealed class ScheduleInputValidator : AbstractValidator<ScheduleInput>
{
    public ScheduleInputValidator()
    {
        RuleForEach(s => s.WorkingHours).Must(w => w.End > w.Start).WithMessage("En cada franja la hora final debe ser mayor que la inicial.");
        RuleForEach(s => s.Breaks).Must(w => w.End > w.Start).WithMessage("En cada descanso la hora final debe ser mayor que la inicial.");
        RuleFor(s => s.WorkingHours).Must(NotOverlap).WithMessage("Hay franjas de trabajo que se cruzan el mismo día.");
        RuleFor(s => s.Breaks).Must(NotOverlap).WithMessage("Hay descansos que se cruzan el mismo día.");
        RuleFor(s => s).Must(s => s.Breaks.All(b => s.WorkingHours.Any(w => w.Day == b.Day && w.Start <= b.Start && b.End <= w.End)))
            .WithMessage("Cada descanso debe quedar dentro de una franja de trabajo.");
    }

    private static bool NotOverlap(IReadOnlyList<WeeklyWindow> windows) =>
        windows.GroupBy(w => w.Day).All(day =>
        {
            var ordered = day.OrderBy(w => w.Start).ToList();
            return ordered.Zip(ordered.Skip(1)).All(pair => pair.First.End <= pair.Second.Start);
        });
}

public sealed class TimeOffInputValidator : AbstractValidator<TimeOffInput>
{
    public TimeOffInputValidator()
    {
        RuleFor(t => t.EndsAt).GreaterThan(t => t.StartsAt).WithMessage("El fin del bloqueo debe ser posterior al inicio.");
        RuleFor(t => t).Must(t => (t.EndsAt - t.StartsAt).TotalDays <= 90).WithMessage("Un bloqueo puede durar máximo 90 días.");
        RuleFor(t => t.Reason).MaximumLength(200).WithMessage("El motivo admite máximo 200 caracteres.");
    }
}

public sealed class BusinessSettingsInputValidator : AbstractValidator<BusinessSettingsInput>
{
    public BusinessSettingsInputValidator()
    {
        RuleFor(b => b.Name).NotEmpty().WithMessage("Escribe el nombre del negocio.").MaximumLength(120);
        RuleFor(b => b.Phone).MaximumLength(16);
        RuleFor(b => b.Email).EmailAddress().WithMessage("Escribe un correo válido.").MaximumLength(254)
            .When(b => !string.IsNullOrWhiteSpace(b.Email));
        RuleFor(b => b.BufferMinutes).InclusiveBetween(0, 120).WithMessage("El margen va de 0 a 120 minutos.");
        RuleFor(b => b.SlotIntervalMinutes).Must(v => Rules.SlotIntervals.Contains(v)).WithMessage("Elige un intervalo de la lista.");
        RuleFor(b => b.CancellationNoticeMinutes).InclusiveBetween(0, 10080).WithMessage("El aviso para cancelar va de 0 minutos a 7 días.");
        RuleFor(b => b.MinBookingNoticeMinutes).InclusiveBetween(0, 10080).WithMessage("El aviso mínimo va de 0 minutos a 7 días.");
        RuleFor(b => b.MaxAdvanceDays).InclusiveBetween(1, 365).WithMessage("Se puede reservar de 1 a 365 días antes.");
    }
}
