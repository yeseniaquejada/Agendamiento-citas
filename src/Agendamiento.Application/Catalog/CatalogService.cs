using Agendamiento.Application.Abstractions;
using Agendamiento.Application.Availability;
using Agendamiento.Application.Common;
using Agendamiento.Domain.Entities;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace Agendamiento.Application.Catalog;

public sealed record ServiceRow(int Id, string Name, int DurationMinutes, decimal PriceCop, string ColorHex, bool IsActive, IReadOnlyList<int> ProfessionalIds);

public sealed record ProfessionalRow(int Id, string DisplayName, string ColorHex, bool IsActive, bool HasLogin, IReadOnlyList<int> ServiceIds, int WorkingDays);

public sealed record TimeOffRow(int Id, int? ProfessionalId, string? ProfessionalName, DateTimeOffset StartsAt, DateTimeOffset EndsAt, string? Reason);

/// <summary>
/// Business configuration (Admin only). Every method re-checks the role: the page attribute is not the only guard.
/// </summary>
public sealed class CatalogService(
    IAppDbContextFactory dbFactory,
    ICurrentUser currentUser,
    ITenantContext tenant,
    IValidator<ServiceInput> serviceValidator,
    IValidator<ProfessionalInput> professionalValidator,
    IValidator<ScheduleInput> scheduleValidator,
    IValidator<TimeOffInput> timeOffValidator,
    IValidator<BusinessSettingsInput> settingsValidator,
    TimeProvider clock)
{
    // ---------- Services ----------

    public async Task<IReadOnlyList<ServiceRow>> GetServicesAsync(CancellationToken ct = default)
    {
        await using var db = dbFactory.Create();
        return await db.Services.AsNoTracking()
            .OrderByDescending(s => s.IsActive).ThenBy(s => s.Name)
            .Select(s => new ServiceRow(s.Id, s.Name, s.DurationMinutes, s.PriceCop, s.ColorHex, s.IsActive,
                s.Professionals.Select(p => p.ProfessionalId).ToList()))
            .ToListAsync(ct);
    }

    public async Task<Result<int>> SaveServiceAsync(ServiceInput input, CancellationToken ct = default)
    {
        if (await CheckAsync(serviceValidator, input, ct) is { } error)
        {
            return Result.Failure<int>(error);
        }

        await using var db = dbFactory.Create();
        var name = input.Name.Trim();
        if (await db.Services.AnyAsync(s => s.Name == name && s.Id != (input.Id ?? 0), ct))
        {
            return Result.Failure<int>(CommonErrors.Validation("Ya existe un servicio con ese nombre."));
        }

        Service service;
        if (input.Id is { } id)
        {
            var found = await db.Services.Include(s => s.Professionals).FirstOrDefaultAsync(s => s.Id == id, ct);
            if (found is null)
            {
                return Result.Failure<int>(CommonErrors.NotFound);
            }

            service = found;
        }
        else
        {
            service = new Service { BusinessId = tenant.BusinessId, Name = name };
            db.Services.Add(service);
        }

        service.Name = name;
        service.DurationMinutes = (short)input.DurationMinutes;
        service.PriceCop = input.PriceCop;
        service.ColorHex = input.ColorHex.ToUpperInvariant();
        service.IsActive = input.IsActive;
        await db.SaveChangesAsync(ct);

        // Only professionals of this business are accepted (the tenant filter hides the rest).
        var validIds = await db.Professionals.Where(p => input.ProfessionalIds.Contains(p.Id)).Select(p => p.Id).ToListAsync(ct);
        SyncLinks(
            db, service.Professionals.Select(l => l.ProfessionalId).ToList(), validIds,
            add: pid => new ProfessionalService { BusinessId = tenant.BusinessId, ProfessionalId = pid, ServiceId = service.Id },
            remove: pid => service.Professionals.First(l => l.ProfessionalId == pid));
        await db.SaveChangesAsync(ct);
        return service.Id;
    }

    // ---------- Professionals ----------

    public async Task<IReadOnlyList<ProfessionalRow>> GetProfessionalsAsync(CancellationToken ct = default)
    {
        await using var db = dbFactory.Create();
        return await db.Professionals.AsNoTracking()
            .OrderByDescending(p => p.IsActive).ThenBy(p => p.DisplayName)
            .Select(p => new ProfessionalRow(p.Id, p.DisplayName, p.ColorHex, p.IsActive, p.UserId != null,
                p.Services.Select(s => s.ServiceId).ToList(),
                p.WorkingHours.Select(w => w.DayOfWeek).Distinct().Count()))
            .ToListAsync(ct);
    }

    public async Task<Result<int>> SaveProfessionalAsync(ProfessionalInput input, CancellationToken ct = default)
    {
        if (await CheckAsync(professionalValidator, input, ct) is { } error)
        {
            return Result.Failure<int>(error);
        }

        await using var db = dbFactory.Create();
        Professional professional;
        if (input.Id is { } id)
        {
            var found = await db.Professionals.Include(p => p.Services).FirstOrDefaultAsync(p => p.Id == id, ct);
            if (found is null)
            {
                return Result.Failure<int>(CommonErrors.NotFound);
            }

            professional = found;
        }
        else
        {
            professional = new Professional { BusinessId = tenant.BusinessId, DisplayName = input.DisplayName.Trim() };
            db.Professionals.Add(professional);
        }

        professional.DisplayName = input.DisplayName.Trim();
        professional.ColorHex = input.ColorHex.ToUpperInvariant();
        professional.IsActive = input.IsActive;
        await db.SaveChangesAsync(ct);

        var validIds = await db.Services.Where(s => input.ServiceIds.Contains(s.Id)).Select(s => s.Id).ToListAsync(ct);
        SyncLinks(
            db, professional.Services.Select(l => l.ServiceId).ToList(), validIds,
            add: sid => new ProfessionalService { BusinessId = tenant.BusinessId, ProfessionalId = professional.Id, ServiceId = sid },
            remove: sid => professional.Services.First(l => l.ServiceId == sid));
        await db.SaveChangesAsync(ct);
        return professional.Id;
    }

    // ---------- Weekly schedule ----------

    public async Task<ScheduleInput?> GetScheduleAsync(int professionalId, CancellationToken ct = default)
    {
        await using var db = dbFactory.Create();
        if (!await db.Professionals.AnyAsync(p => p.Id == professionalId, ct))
        {
            return null;
        }

        var working = await db.WorkingHours.AsNoTracking().Where(w => w.ProfessionalId == professionalId)
            .OrderBy(w => w.DayOfWeek).ThenBy(w => w.StartTime)
            .Select(w => new WeeklyWindow(w.DayOfWeek, w.StartTime, w.EndTime)).ToListAsync(ct);
        var breaks = await db.BreakTimes.AsNoTracking().Where(b => b.ProfessionalId == professionalId)
            .OrderBy(b => b.DayOfWeek).ThenBy(b => b.StartTime)
            .Select(b => new WeeklyWindow(b.DayOfWeek, b.StartTime, b.EndTime)).ToListAsync(ct);
        return new ScheduleInput(working, breaks);
    }

    /// <summary>Replaces the whole weekly schedule in one SaveChanges (one transaction). Existing appointments are not touched.</summary>
    public async Task<Result> SaveScheduleAsync(int professionalId, ScheduleInput input, CancellationToken ct = default)
    {
        if (await CheckAsync(scheduleValidator, input, ct) is { } error)
        {
            return error;
        }

        await using var db = dbFactory.Create();
        if (!await db.Professionals.AnyAsync(p => p.Id == professionalId, ct))
        {
            return CommonErrors.NotFound;
        }

        db.WorkingHours.RemoveRange(await db.WorkingHours.Where(w => w.ProfessionalId == professionalId).ToListAsync(ct));
        db.BreakTimes.RemoveRange(await db.BreakTimes.Where(b => b.ProfessionalId == professionalId).ToListAsync(ct));
        db.WorkingHours.AddRange(input.WorkingHours.Select(w => new WorkingHours
        {
            BusinessId = tenant.BusinessId, ProfessionalId = professionalId, DayOfWeek = w.Day, StartTime = w.Start, EndTime = w.End,
        }));
        db.BreakTimes.AddRange(input.Breaks.Select(b => new BreakTime
        {
            BusinessId = tenant.BusinessId, ProfessionalId = professionalId, DayOfWeek = b.Day, StartTime = b.Start, EndTime = b.End,
        }));
        await db.SaveChangesAsync(ct);
        return Result.Success();
    }

    // ---------- Time off ----------

    public async Task<IReadOnlyList<TimeOffRow>> GetUpcomingTimeOffAsync(CancellationToken ct = default)
    {
        if (!currentUser.IsAdmin)
        {
            return [];
        }

        var now = clock.GetUtcNow();
        await using var db = dbFactory.Create();
        var names = await db.Professionals.AsNoTracking().ToDictionaryAsync(p => p.Id, p => p.DisplayName, ct);
        var rows = await db.TimeOffs.AsNoTracking()
            .Where(t => t.EndsAt > now)
            .OrderBy(t => t.StartsAt)
            .ToListAsync(ct);
        return rows.Select(t => new TimeOffRow(t.Id, t.ProfessionalId,
                t.ProfessionalId is { } pid ? names.GetValueOrDefault(pid) : null, t.StartsAt, t.EndsAt, t.Reason))
            .ToList();
    }

    public async Task<Result> AddTimeOffAsync(TimeOffInput input, CancellationToken ct = default)
    {
        if (await CheckAsync(timeOffValidator, input, ct) is { } error)
        {
            return error;
        }

        await using var db = dbFactory.Create();
        if (input.ProfessionalId is { } pid && !await db.Professionals.AnyAsync(p => p.Id == pid, ct))
        {
            return CommonErrors.NotFound;
        }

        db.TimeOffs.Add(new TimeOff
        {
            BusinessId = tenant.BusinessId,
            ProfessionalId = input.ProfessionalId,
            StartsAt = TimeZoneInfo.ConvertTime(input.StartsAt, tenant.TimeZone),
            EndsAt = TimeZoneInfo.ConvertTime(input.EndsAt, tenant.TimeZone),
            Reason = string.IsNullOrWhiteSpace(input.Reason) ? null : input.Reason.Trim(),
        });
        await db.SaveChangesAsync(ct);
        return Result.Success();
    }

    public async Task<Result> DeleteTimeOffAsync(int id, CancellationToken ct = default)
    {
        if (!currentUser.IsAdmin)
        {
            return CommonErrors.Forbidden;
        }

        await using var db = dbFactory.Create();
        var deleted = await db.TimeOffs.Where(t => t.Id == id).ExecuteDeleteAsync(ct);
        return deleted == 1 ? Result.Success() : CommonErrors.NotFound;
    }

    // ---------- Business settings ----------

    public async Task<BusinessSettingsInput?> GetSettingsAsync(CancellationToken ct = default)
    {
        await using var db = dbFactory.Create();
        return await db.Businesses.AsNoTracking()
            .Where(b => b.Id == tenant.BusinessId)
            .Select(b => new BusinessSettingsInput(b.Name, b.Phone, b.Email, b.BufferMinutes, b.SlotIntervalMinutes,
                b.CancellationNoticeMinutes, b.MinBookingNoticeMinutes, b.MaxAdvanceDays, b.OpensOnHolidays, b.RequiresApproval))
            .FirstOrDefaultAsync(ct);
    }

    public async Task<string?> GetSlugAsync(CancellationToken ct = default)
    {
        await using var db = dbFactory.Create();
        return await db.Businesses.Where(b => b.Id == tenant.BusinessId).Select(b => b.Slug).FirstOrDefaultAsync(ct);
    }

    public async Task<Result> SaveSettingsAsync(BusinessSettingsInput input, CancellationToken ct = default)
    {
        if (await CheckAsync(settingsValidator, input, ct) is { } error)
        {
            return error;
        }

        await using var db = dbFactory.Create();
        var business = await db.Businesses.FirstOrDefaultAsync(b => b.Id == tenant.BusinessId, ct);
        if (business is null)
        {
            return CommonErrors.NotFound;
        }

        business.Name = input.Name.Trim();
        business.Phone = string.IsNullOrWhiteSpace(input.Phone) ? null : input.Phone.Trim();
        business.Email = string.IsNullOrWhiteSpace(input.Email) ? null : input.Email.Trim();
        business.BufferMinutes = (short)input.BufferMinutes;
        business.SlotIntervalMinutes = (short)input.SlotIntervalMinutes;
        business.CancellationNoticeMinutes = (short)input.CancellationNoticeMinutes;
        business.MinBookingNoticeMinutes = (short)input.MinBookingNoticeMinutes;
        business.MaxAdvanceDays = (short)input.MaxAdvanceDays;
        business.OpensOnHolidays = input.OpensOnHolidays;
        business.RequiresApproval = input.RequiresApproval;
        await db.SaveChangesAsync(ct);
        return Result.Success();
    }

    // ---------- Helpers ----------

    private async Task<Error?> CheckAsync<T>(IValidator<T> validator, T input, CancellationToken ct)
    {
        if (!currentUser.IsAdmin || !tenant.HasTenant)
        {
            return CommonErrors.Forbidden;
        }

        var result = await validator.ValidateAsync(input, ct);
        return result.IsValid ? null : CommonErrors.Validation(result.Errors[0].ErrorMessage);
    }

    private static void SyncLinks(
        IAppDbContext db,
        IReadOnlyCollection<int> current,
        IReadOnlyCollection<int> wanted,
        Func<int, ProfessionalService> add,
        Func<int, ProfessionalService> remove)
    {
        foreach (var id in current.Except(wanted))
        {
            db.ProfessionalServices.Remove(remove(id));
        }

        foreach (var id in wanted.Except(current))
        {
            db.ProfessionalServices.Add(add(id));
        }
    }
}
