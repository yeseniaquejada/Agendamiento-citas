using Agendamiento.Application.Booking;
using FluentValidation;
using Microsoft.Extensions.DependencyInjection;

namespace Agendamiento.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddValidatorsFromAssemblyContaining<BookAppointmentValidator>(ServiceLifetime.Singleton);
        services.AddScoped<BookAppointmentHandler>();
        return services;
    }
}
