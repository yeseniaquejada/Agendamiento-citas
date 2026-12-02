using Agendamiento.Domain.Common;
using Agendamiento.Domain.Entities;
using Agendamiento.Domain.Enums;
using Agendamiento.Domain.Rules;

namespace Agendamiento.Domain.Tests;

public class AppointmentStatusRulesTests
{
    [Theory]
    [InlineData(AppointmentStatus.Pending, AppointmentStatus.Confirmed, true)]
    [InlineData(AppointmentStatus.Pending, AppointmentStatus.Cancelled, true)]
    [InlineData(AppointmentStatus.Confirmed, AppointmentStatus.Completed, true)]
    [InlineData(AppointmentStatus.Confirmed, AppointmentStatus.NoShow, true)]
    [InlineData(AppointmentStatus.Confirmed, AppointmentStatus.Cancelled, true)]
    [InlineData(AppointmentStatus.Pending, AppointmentStatus.Completed, false)]
    [InlineData(AppointmentStatus.Cancelled, AppointmentStatus.Completed, false)]
    [InlineData(AppointmentStatus.Cancelled, AppointmentStatus.Confirmed, false)]
    [InlineData(AppointmentStatus.Completed, AppointmentStatus.Cancelled, false)]
    [InlineData(AppointmentStatus.NoShow, AppointmentStatus.Completed, false)]
    [InlineData(AppointmentStatus.Confirmed, AppointmentStatus.Confirmed, false)]
    public void Transition_table(AppointmentStatus from, AppointmentStatus to, bool allowed) =>
        Assert.Equal(allowed, AppointmentStatusRules.CanTransition(from, to));

    [Theory]
    [InlineData(AppointmentStatus.Pending, true)]
    [InlineData(AppointmentStatus.Confirmed, true)]
    [InlineData(AppointmentStatus.Completed, false)]
    [InlineData(AppointmentStatus.Cancelled, false)]
    [InlineData(AppointmentStatus.NoShow, false)]
    public void Only_pending_and_confirmed_occupy_the_agenda(AppointmentStatus status, bool occupies) =>
        Assert.Equal(occupies, status.OccupiesAgenda());

    [Fact]
    public void Cancelling_sets_cancellation_columns()
    {
        var now = new DateTimeOffset(2026, 3, 10, 9, 0, 0, TimeSpan.FromHours(-5));
        var appointment = NewAppointment(AppointmentStatus.Confirmed);

        appointment.ChangeStatus(AppointmentStatus.Cancelled, now, "admin");

        Assert.Equal(AppointmentStatus.Cancelled, appointment.Status);
        Assert.Equal(now, appointment.CancelledAt);
        Assert.Equal("admin", appointment.CancelledBy);
    }

    [Fact]
    public void Cancelled_appointment_cannot_be_completed()
    {
        var appointment = NewAppointment(AppointmentStatus.Cancelled);

        Assert.Throws<DomainException>(() => appointment.ChangeStatus(AppointmentStatus.Completed, DateTimeOffset.UtcNow, null));
    }

    [Fact]
    public void Blocked_until_includes_the_buffer()
    {
        var appointment = NewAppointment(AppointmentStatus.Confirmed);

        Assert.Equal(appointment.StartsAt.AddMinutes(30), appointment.EndsAt);
        Assert.Equal(appointment.EndsAt.AddMinutes(10), appointment.BlockedUntil);
    }

    private static Appointment NewAppointment(AppointmentStatus status) => Appointment.Create(
        businessId: 1,
        professionalId: 1,
        serviceId: 1,
        customerId: 1,
        startsAt: new DateTimeOffset(2026, 3, 10, 10, 0, 0, TimeSpan.FromHours(-5)),
        durationMinutes: 30,
        bufferMinutes: 10,
        priceCop: 35000,
        status: status,
        source: AppointmentSource.Panel,
        tokenHash: new byte[32],
        createdAt: new DateTimeOffset(2026, 3, 1, 8, 0, 0, TimeSpan.FromHours(-5)));
}

public class CancellationPolicyTests
{
    private static readonly DateTimeOffset StartsAt = new(2026, 3, 10, 15, 0, 0, TimeSpan.FromHours(-5));

    [Theory]
    [InlineData(-180, true)]   // three hours before
    [InlineData(-120, true)]   // exactly at the limit
    [InlineData(-119, false)]  // one minute late
    [InlineData(10, false)]    // after the start
    public void Customer_can_modify_only_before_the_notice(int minutesFromStart, bool allowed) =>
        Assert.Equal(allowed, CancellationPolicy.CustomerCanModify(StartsAt, 120, StartsAt.AddMinutes(minutesFromStart)));
}
