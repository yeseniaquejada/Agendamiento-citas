using Agendamiento.Application.Abstractions;
using Agendamiento.Infrastructure.Booking;
using Agendamiento.Infrastructure.Persistence;
using Agendamiento.Infrastructure.Persistence.Seed;
using Agendamiento.Infrastructure.Scheduling;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Agendamiento.Infrastructure;

public static class DependencyInjection
{
    /// <summary>
    /// Registers persistence and infrastructure services.
    /// The host must also register <see cref="ITenantContext"/> and <see cref="ICurrentUser"/>.
    /// </summary>
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("DefaultConnection")
            ?? throw new InvalidOperationException("Connection string 'DefaultConnection' not found.");

        services.TryAddSingleton(TimeProvider.System);
        services.AddScoped<AppointmentAuditInterceptor>();
        services.AddDbContext<AppDbContext>((sp, options) => options
            .UseSqlServer(connectionString, sql => sql.EnableRetryOnFailure())
            .AddInterceptors(sp.GetRequiredService<AppointmentAuditInterceptor>()));

        services.AddScoped<IAppointmentBookingStore, AppointmentBookingStore>();
        services.AddScoped<IHolidayProvider, HolidayProvider>();
        services.AddScoped<DemoDataSeeder>();
        return services;
    }
}
