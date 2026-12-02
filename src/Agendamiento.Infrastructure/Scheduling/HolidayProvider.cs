using Agendamiento.Application.Abstractions;
using Agendamiento.Domain.Holidays;
using Agendamiento.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Agendamiento.Infrastructure.Scheduling;

public sealed class HolidayProvider(AppDbContext db) : IHolidayProvider
{
    public async Task<IReadOnlySet<DateOnly>> GetHolidaysAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken = default)
    {
        var dates = await db.Holidays
            .AsNoTracking()
            .Where(h => h.CountryCode == ColombianHolidayCalculator.CountryCode && h.Date >= from && h.Date <= to)
            .Select(h => h.Date)
            .ToListAsync(cancellationToken);

        return dates.ToHashSet();
    }
}
