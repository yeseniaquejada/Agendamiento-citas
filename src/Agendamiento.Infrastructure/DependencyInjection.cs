using Agendamiento.Application.Abstractions;
using Agendamiento.Infrastructure.Booking;
using Agendamiento.Infrastructure.Email;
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
        var connectionString = configuration.GetConnectionString("DefaultConnection");
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException("Connection string 'DefaultConnection' not found.");
        }

        services.TryAddSingleton(TimeProvider.System);
        services.AddScoped<AppointmentAuditInterceptor>();

        // Scoped context for Identity and the seed; IAppDbContextFactory for everything else (one context per operation).
        services.AddDbContext<AppDbContext>((sp, options) => options
            .UseSqlServer(connectionString, sql => sql.EnableRetryOnFailure())
            .AddInterceptors(sp.GetRequiredService<AppointmentAuditInterceptor>()));
        services.AddScoped<IAppDbContextFactory, AppDbContextFactory>();

        services.AddScoped<IAppointmentBookingStore, AppointmentBookingStore>();
        services.AddScoped<IHolidayProvider, HolidayProvider>();
        services.AddScoped<DemoDataSeeder>();

        services.Configure<SmtpOptions>(configuration.GetSection(SmtpOptions.Section));
        services.Configure<AppOptions>(configuration.GetSection(AppOptions.Section));
        services.AddSingleton<IEmailSender, SmtpEmailSender>();
        services.AddSingleton<IPublicLinks, PublicLinks>();
        return services;
    }
}
