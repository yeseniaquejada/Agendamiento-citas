using Agendamiento.Application.Availability;
using Agendamiento.Application.Booking;
using Agendamiento.Application.Catalog;
using Agendamiento.Application.Customers;
using Agendamiento.Application.Notifications;
using Agendamiento.Application.Panel;
using FluentValidation;
using Microsoft.Extensions.DependencyInjection;

namespace Agendamiento.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddValidatorsFromAssemblyContaining<BookAppointmentValidator>(ServiceLifetime.Singleton);

        services.AddScoped<IAvailabilityService, AvailabilityService>();
        services.AddScoped<IBookingNotifier, BookingNotifier>();
        services.AddScoped<BookAppointmentHandler>();
        services.AddScoped<CustomerAppointmentService>();
        services.AddScoped<PublicBookingService>();
        services.AddScoped<AgendaService>();
        services.AddScoped<CustomerService>();
        services.AddScoped<CatalogService>();
        return services;
    }
}
