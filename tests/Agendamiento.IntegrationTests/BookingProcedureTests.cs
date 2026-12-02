using Agendamiento.Application.Booking;
using Agendamiento.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using static Agendamiento.IntegrationTests.TestData;

namespace Agendamiento.IntegrationTests;

[Collection(SqlServerCollection.Name)]
public class BookingProcedureTests(SqlServerFixture fixture)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Creates_appointment_with_frozen_duration_buffer_and_price()
    {
        var business = await CreateBusinessAsync(fixture, bufferMinutes: 10);

        var result = await Store(fixture, business).CreateAsync(Request(business, At(10)), Ct);

        Assert.True(result.IsSuccess);
        await using var db = fixture.CreateContext(business.BusinessId);
        var appointment = await db.Appointments.SingleAsync(a => a.Id == result.Value, Ct);
        Assert.Equal(At(10, 30), appointment.EndsAt);
        Assert.Equal(At(10, 40), appointment.BlockedUntil);
        Assert.Equal(35000, appointment.PriceCop);
        Assert.Equal(AppointmentStatus.Confirmed, appointment.Status);
        Assert.Equal(new DateOnly(2026, 3, 10), appointment.LocalDate);
        Assert.Equal(10, appointment.LocalHour);

        var audit = await db.AppointmentAudits.SingleAsync(a => a.AppointmentId == result.Value, Ct);
        Assert.Equal(AuditAction.Created, audit.Action);
        Assert.Contains("\"professionalId\"", audit.Changes, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(10, 30, false)] // starts inside the previous buffer (10:30-10:40)
    [InlineData(10, 40, true)]  // starts when the buffer ends
    [InlineData(9, 30, false)]  // its own buffer (until 10:10) runs into the 10:00 appointment
    [InlineData(9, 20, true)]   // ends with its buffer exactly at 10:00
    [InlineData(9, 45, false)]  // wraps the start
    public async Task Buffer_applies_before_and_after(int hour, int minute, bool allowed)
    {
        var business = await CreateBusinessAsync(fixture, bufferMinutes: 10);
        var store = Store(fixture, business);
        Assert.True((await store.CreateAsync(Request(business, At(10)), Ct)).IsSuccess);

        var second = await store.CreateAsync(Request(business, At(hour, minute), phone: "+573001110001"), Ct);

        Assert.Equal(allowed, second.IsSuccess);
        if (!allowed)
        {
            Assert.Equal(BookingErrors.SlotTaken, second.Error);
        }
    }

    [Fact]
    public async Task Local_date_and_hour_use_the_business_offset_not_utc()
    {
        var business = await CreateBusinessAsync(fixture);

        // 20:30 in Bogota is already 01:30 of the next day in UTC.
        var result = await Store(fixture, business).CreateAsync(Request(business, At(20, 30)), Ct);

        await using var db = fixture.CreateContext(business.BusinessId);
        var appointment = await db.Appointments.SingleAsync(a => a.Id == result.Value, Ct);
        Assert.Equal(new DateOnly(2026, 3, 10), appointment.LocalDate);
        Assert.Equal(20, appointment.LocalHour);
    }

    [Fact]
    public async Task Public_booking_waits_for_approval_when_the_business_requires_it()
    {
        var business = await CreateBusinessAsync(fixture, requiresApproval: true);
        var store = Store(fixture, business);

        var fromPublicPage = await store.CreateAsync(Request(business, At(9)), Ct);
        var fromPanel = await store.CreateAsync(Request(business, At(11), source: AppointmentSource.Panel), Ct);

        await using var db = fixture.CreateContext(business.BusinessId);
        Assert.Equal(AppointmentStatus.Pending, (await db.Appointments.SingleAsync(a => a.Id == fromPublicPage.Value, Ct)).Status);
        Assert.Equal(AppointmentStatus.Confirmed, (await db.Appointments.SingleAsync(a => a.Id == fromPanel.Value, Ct)).Status);
    }

    [Fact]
    public async Task Same_phone_reuses_the_customer()
    {
        var business = await CreateBusinessAsync(fixture);
        var store = Store(fixture, business);

        await store.CreateAsync(Request(business, At(9), phone: "+573005550099"), Ct);
        await store.CreateAsync(Request(business, At(11), phone: "+573005550099"), Ct);

        await using var db = fixture.CreateContext(business.BusinessId);
        Assert.Equal(1, await db.Customers.CountAsync(Ct));
        Assert.Single(await db.Appointments.Select(a => a.CustomerId).Distinct().ToListAsync(Ct));
    }

    [Fact]
    public async Task Rejects_service_the_professional_does_not_offer()
    {
        var business = await CreateBusinessAsync(fixture);

        var result = await Store(fixture, business).CreateAsync(Request(business, At(10), serviceId: business.NotOfferedServiceId), Ct);

        Assert.Equal(BookingErrors.ServiceNotOffered, result.Error);
    }

    [Fact]
    public async Task Rejects_inactive_professional()
    {
        var business = await CreateBusinessAsync(fixture);
        await using (var db = fixture.CreateContext(business.BusinessId))
        {
            await db.Professionals.ExecuteUpdateAsync(s => s.SetProperty(p => p.IsActive, false), Ct);
        }

        var result = await Store(fixture, business).CreateAsync(Request(business, At(10)), Ct);

        Assert.Equal(BookingErrors.ProfessionalUnavailable, result.Error);
    }

    [Fact]
    public async Task Rejects_professional_of_another_business()
    {
        var mine = await CreateBusinessAsync(fixture);
        var other = await CreateBusinessAsync(fixture);

        var result = await Store(fixture, mine).CreateAsync(Request(mine, At(10), professionalId: other.ProfessionalIds[0]), Ct);

        Assert.Equal(BookingErrors.ProfessionalUnavailable, result.Error);
    }

    [Fact]
    public async Task Cancelled_appointment_frees_the_slot_and_is_audited()
    {
        var business = await CreateBusinessAsync(fixture);
        var store = Store(fixture, business);
        var first = await store.CreateAsync(Request(business, At(10)), Ct);

        await using (var db = fixture.CreateContext(business.BusinessId, userName: "admin@prueba.test"))
        {
            var appointment = await db.Appointments.SingleAsync(a => a.Id == first.Value, Ct);
            appointment.ChangeStatus(AppointmentStatus.Cancelled, DateTimeOffset.UtcNow, "admin@prueba.test");
            await db.SaveChangesAsync(Ct);
        }

        var again = await store.CreateAsync(Request(business, At(10), phone: "+573001110002"), Ct);

        Assert.True(again.IsSuccess);
        await using var check = fixture.CreateContext(business.BusinessId);
        var cancelled = await check.Appointments.SingleAsync(a => a.Id == first.Value, Ct);
        Assert.Equal("admin@prueba.test", cancelled.UpdatedBy);
        Assert.NotNull(cancelled.CancelledAt);
        var audit = await check.AppointmentAudits.SingleAsync(a => a.AppointmentId == first.Value && a.Action == AuditAction.Cancelled, Ct);
        Assert.Contains("Cancelled", audit.Changes, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Reschedule_ignores_its_own_slot_but_not_others()
    {
        var business = await CreateBusinessAsync(fixture, bufferMinutes: 10);
        var store = Store(fixture, business);
        var first = await store.CreateAsync(Request(business, At(10)), Ct);
        await store.CreateAsync(Request(business, At(11), phone: "+573001110003"), Ct);

        // 10:15 overlaps only its own old slot.
        var moved = await store.RescheduleAsync(Reschedule(business, first.Value, At(10, 15)), Ct);
        // 10:45 + 30 + 10 = 11:25 runs into the 11:00 appointment.
        var blocked = await store.RescheduleAsync(Reschedule(business, first.Value, At(10, 45)), Ct);

        Assert.True(moved.IsSuccess);
        Assert.Equal(BookingErrors.SlotTaken, blocked.Error);

        await using var db = fixture.CreateContext(business.BusinessId);
        var appointment = await db.Appointments.SingleAsync(a => a.Id == first.Value, Ct);
        Assert.Equal(At(10, 15), appointment.StartsAt);
        Assert.Equal(At(10, 45), appointment.EndsAt);
        Assert.Equal(At(10, 55), appointment.BlockedUntil);
        Assert.True(await db.AppointmentAudits.AnyAsync(a => a.AppointmentId == first.Value && a.Action == AuditAction.Rescheduled, Ct));
    }

    [Fact]
    public async Task Reschedule_of_a_cancelled_appointment_is_rejected()
    {
        var business = await CreateBusinessAsync(fixture);
        var store = Store(fixture, business);
        var first = await store.CreateAsync(Request(business, At(10)), Ct);
        await using (var db = fixture.CreateContext(business.BusinessId))
        {
            (await db.Appointments.SingleAsync(a => a.Id == first.Value, Ct)).ChangeStatus(AppointmentStatus.Cancelled, DateTimeOffset.UtcNow, null);
            await db.SaveChangesAsync(Ct);
        }

        var result = await store.RescheduleAsync(Reschedule(business, first.Value, At(12)), Ct);

        Assert.Equal(BookingErrors.AppointmentNotActive, result.Error);
    }

    [Fact]
    public async Task Reschedule_of_another_business_appointment_is_not_found()
    {
        var mine = await CreateBusinessAsync(fixture);
        var other = await CreateBusinessAsync(fixture);
        var theirs = await Store(fixture, other).CreateAsync(Request(other, At(10)), Ct);

        var result = await Store(fixture, mine).RescheduleAsync(Reschedule(mine, theirs.Value, At(12)), Ct);

        Assert.Equal(BookingErrors.AppointmentNotFound, result.Error);
    }

    private static RescheduleAppointmentRequest Reschedule(TestBusiness business, long appointmentId, DateTimeOffset newStart) =>
        new(appointmentId, business.BusinessId, newStart, null, ActorType.User, null, "test");
}
