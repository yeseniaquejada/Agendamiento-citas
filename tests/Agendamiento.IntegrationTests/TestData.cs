using Agendamiento.Application.Booking;
using Agendamiento.Domain.Entities;
using Agendamiento.Domain.Enums;
using Agendamiento.Domain.ValueObjects;
using Agendamiento.Infrastructure.Booking;

namespace Agendamiento.IntegrationTests;

/// <summary>A fresh business per test, so tests never see each other's data.</summary>
public sealed record TestBusiness(int BusinessId, int[] ProfessionalIds, int ServiceId, int NotOfferedServiceId);

public static class TestData
{
    public static readonly TimeSpan Bogota = TimeSpan.FromHours(-5);

    /// <summary>Tuesday, March 10 2026, at the given local time.</summary>
    public static DateTimeOffset At(int hour, int minute = 0) => new(2026, 3, 10, hour, minute, 0, Bogota);

    public static async Task<TestBusiness> CreateBusinessAsync(
        SqlServerFixture fixture,
        int professionals = 1,
        short bufferMinutes = 10,
        bool requiresApproval = false)
    {
        await using var db = fixture.CreateContext(businessId: 0);

        var business = new Business
        {
            Name = "Negocio de prueba",
            Slug = "prueba-" + Guid.NewGuid().ToString("N")[..12],
            BufferMinutes = bufferMinutes,
            RequiresApproval = requiresApproval,
        };
        db.Businesses.Add(business);
        await db.SaveChangesAsync();

        var haircut = new Service { BusinessId = business.Id, Name = "Corte", DurationMinutes = 30, PriceCop = 35000 };
        var dye = new Service { BusinessId = business.Id, Name = "Tinte", DurationMinutes = 45, PriceCop = 45000 };
        var staff = Enumerable.Range(1, professionals)
            .Select(i => new Professional { BusinessId = business.Id, DisplayName = $"Profesional {i}" })
            .ToList();
        db.AddRange(haircut, dye);
        db.AddRange(staff);
        await db.SaveChangesAsync();

        // Every professional offers the haircut; nobody offers the dye.
        db.AddRange(staff.Select(p => new ProfessionalService { BusinessId = business.Id, ProfessionalId = p.Id, ServiceId = haircut.Id }));
        await db.SaveChangesAsync();

        return new TestBusiness(business.Id, staff.Select(p => p.Id).ToArray(), haircut.Id, dye.Id);
    }

    public static CreateAppointmentRequest Request(
        TestBusiness business,
        DateTimeOffset startsAt,
        int? professionalId = null,
        int? serviceId = null,
        string phone = "+573001110000",
        AppointmentSource source = AppointmentSource.Public) =>
        new(
            business.BusinessId,
            professionalId ?? business.ProfessionalIds[0],
            serviceId ?? business.ServiceId,
            startsAt,
            "Cliente de prueba",
            phone,
            null,
            source,
            AppointmentToken.Generate().Hash,
            ActorType.CustomerToken,
            null,
            "test");

    public static AppointmentBookingStore Store(SqlServerFixture fixture, TestBusiness business) =>
        new(fixture.CreateContext(business.BusinessId));
}
