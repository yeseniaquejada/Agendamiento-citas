using Agendamiento.Application.Abstractions;
using Agendamiento.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;

namespace Agendamiento.Application.Booking;

public sealed record PublicService(int Id, string Name, int DurationMinutes, decimal PriceCop, string ColorHex, IReadOnlyList<int> ProfessionalIds);

public sealed record PublicProfessional(int Id, string DisplayName, string ColorHex);

public sealed record PublicBusiness(
    int Id,
    string Name,
    string Slug,
    string? Phone,
    TimeZoneInfo TimeZone,
    int MaxAdvanceDays,
    int CancellationNoticeMinutes,
    IReadOnlyList<PublicService> Services,
    IReadOnlyList<PublicProfessional> Professionals);

/// <summary>Read model of the public booking page (/reservar/{slug}). Only active, public data.</summary>
public sealed class PublicBookingService(IAppDbContextFactory dbFactory)
{
    public async Task<PublicBusiness?> GetBusinessAsync(string? slug, CancellationToken ct = default)
    {
        if (!Slug.IsValid(slug))
        {
            return null;
        }

        int businessId;
        await using (var lookup = dbFactory.CreateForBusiness(0))
        {
            // Business is not tenant-filtered: resolving the slug is how the public page finds its tenant.
            var id = await lookup.Businesses.AsNoTracking()
                .Where(b => b.Slug == slug && b.IsActive)
                .Select(b => (int?)b.Id)
                .FirstOrDefaultAsync(ct);
            if (id is null)
            {
                return null;
            }

            businessId = id.Value;
        }

        await using var db = dbFactory.CreateForBusiness(businessId);
        var business = await db.Businesses.AsNoTracking()
            .Where(b => b.Id == businessId)
            .Select(b => new { b.Name, b.Slug, b.Phone, b.TimeZoneId, b.MaxAdvanceDays, b.CancellationNoticeMinutes })
            .FirstAsync(ct);
        var services = await db.Services.AsNoTracking()
            .Where(s => s.IsActive && s.Professionals.Any(p => p.Professional!.IsActive))
            .OrderBy(s => s.Name)
            .Select(s => new PublicService(s.Id, s.Name, s.DurationMinutes, s.PriceCop, s.ColorHex,
                s.Professionals.Where(p => p.Professional!.IsActive).Select(p => p.ProfessionalId).ToList()))
            .ToListAsync(ct);
        var professionals = await db.Professionals.AsNoTracking()
            .Where(p => p.IsActive)
            .OrderBy(p => p.DisplayName)
            .Select(p => new PublicProfessional(p.Id, p.DisplayName, p.ColorHex))
            .ToListAsync(ct);

        return new PublicBusiness(businessId, business.Name, business.Slug, business.Phone,
            TimeZoneInfo.FindSystemTimeZoneById(business.TimeZoneId), business.MaxAdvanceDays, business.CancellationNoticeMinutes,
            services, professionals);
    }
}
