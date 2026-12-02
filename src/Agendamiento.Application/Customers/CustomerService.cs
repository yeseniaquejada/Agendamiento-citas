using Agendamiento.Application.Abstractions;
using Agendamiento.Application.Common;
using Agendamiento.Application.Panel;
using Agendamiento.Domain.Enums;
using Agendamiento.Domain.ValueObjects;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace Agendamiento.Application.Customers;

public sealed record CustomerRow(int Id, string FullName, string PhoneE164, string? Email, int Appointments, int NoShows, DateTimeOffset? LastVisit);

public sealed record PagedResult<T>(IReadOnlyList<T> Items, int Page, int PageSize, int Total)
{
    public int Pages => Math.Max(1, (int)Math.Ceiling(Total / (double)PageSize));
}

public sealed record CustomerDetail(
    int Id,
    string FullName,
    string PhoneE164,
    string? Email,
    string? Notes,
    int Completed,
    int NoShows,
    int Cancelled,
    decimal SpentCop,
    IReadOnlyList<CalendarItem> History);

public sealed record CustomerInput(string FullName, string? Email, string? Notes);

public sealed class CustomerInputValidator : AbstractValidator<CustomerInput>
{
    public CustomerInputValidator()
    {
        RuleFor(c => c.FullName).NotEmpty().WithMessage("Escribe el nombre.").MaximumLength(120);
        RuleFor(c => c.Email).EmailAddress().WithMessage("Escribe un correo válido.").MaximumLength(254)
            .When(c => !string.IsNullOrWhiteSpace(c.Email));
        RuleFor(c => c.Notes).MaximumLength(1000).WithMessage("Las notas admiten máximo 1.000 caracteres.");
    }
}

/// <summary>Customer list and file. No-shows are counted from appointments with status 4, never stored as a counter.</summary>
public sealed class CustomerService(IAppDbContextFactory dbFactory, IValidator<CustomerInput> validator)
{
    public const int DefaultPageSize = 20;

    public async Task<PagedResult<CustomerRow>> SearchAsync(string? term, int page, int pageSize = DefaultPageSize, CancellationToken ct = default)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 5, 100);

        await using var db = dbFactory.Create();
        var query = db.Customers.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(term))
        {
            var text = term.Trim();
            // A phone search uses the (BusinessId, PhoneE164) index as a prefix seek.
            if (PhoneNumber.TryParse(text, out var phone))
            {
                query = query.Where(c => c.PhoneE164.StartsWith(phone.Value));
            }
            else if (text.All(ch => char.IsAsciiDigit(ch) || ch == ' '))
            {
                var digits = text.Replace(" ", "", StringComparison.Ordinal);
                query = query.Where(c => c.PhoneE164.Contains(digits));
            }
            else
            {
                query = query.Where(c => c.FullName.Contains(text) || (c.Email != null && c.Email.Contains(text)));
            }
        }

        var total = await query.CountAsync(ct);
        var items = await query
            .OrderBy(c => c.FullName)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(c => new CustomerRow(
                c.Id,
                c.FullName,
                c.PhoneE164,
                c.Email,
                db.Appointments.Count(a => a.CustomerId == c.Id),
                db.Appointments.Count(a => a.CustomerId == c.Id && a.Status == AppointmentStatus.NoShow),
                db.Appointments.Where(a => a.CustomerId == c.Id && a.Status == AppointmentStatus.Completed).Max(a => (DateTimeOffset?)a.StartsAt)))
            .ToListAsync(ct);

        return new PagedResult<CustomerRow>(items, page, pageSize, total);
    }

    public async Task<CustomerDetail?> GetAsync(int id, CancellationToken ct = default)
    {
        await using var db = dbFactory.Create();
        var customer = await db.Customers.AsNoTracking().FirstOrDefaultAsync(c => c.Id == id, ct);
        if (customer is null)
        {
            return null;
        }

        var history = await db.Appointments.AsNoTracking()
            .Where(a => a.CustomerId == id)
            .OrderByDescending(a => a.StartsAt)
            .Select(a => new CalendarItem(
                a.Id, a.StartsAt, a.EndsAt, a.Status, a.Source,
                a.ProfessionalId, a.Professional!.DisplayName, a.Professional.ColorHex,
                a.ServiceId, a.Service!.Name, a.Service.ColorHex,
                a.CustomerId, customer.FullName, customer.PhoneE164, a.PriceCop))
            .ToListAsync(ct);

        return new CustomerDetail(
            customer.Id, customer.FullName, customer.PhoneE164, customer.Email, customer.Notes,
            history.Count(h => h.Status == AppointmentStatus.Completed),
            history.Count(h => h.Status == AppointmentStatus.NoShow),
            history.Count(h => h.Status == AppointmentStatus.Cancelled),
            history.Where(h => h.Status == AppointmentStatus.Completed).Sum(h => h.PriceCop),
            history);
    }

    public async Task<Result> UpdateAsync(int id, CustomerInput input, CancellationToken ct = default)
    {
        var validation = await validator.ValidateAsync(input, ct);
        if (!validation.IsValid)
        {
            return CommonErrors.Validation(validation.Errors[0].ErrorMessage);
        }

        await using var db = dbFactory.Create();
        var customer = await db.Customers.FirstOrDefaultAsync(c => c.Id == id, ct);
        if (customer is null)
        {
            return CommonErrors.NotFound;
        }

        customer.FullName = input.FullName.Trim();
        customer.Email = string.IsNullOrWhiteSpace(input.Email) ? null : input.Email.Trim();
        customer.Notes = string.IsNullOrWhiteSpace(input.Notes) ? null : input.Notes.Trim();
        await db.SaveChangesAsync(ct);
        return Result.Success();
    }
}
