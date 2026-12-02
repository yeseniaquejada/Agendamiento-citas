using Agendamiento.Application.Abstractions;
using Agendamiento.Application.Booking;
using Agendamiento.Application.Common;
using Agendamiento.Domain.Enums;
using Agendamiento.Domain.ValueObjects;

namespace Agendamiento.Application.Tests;

public class BookAppointmentHandlerTests
{
    private static readonly TimeZoneInfo Bogota = TimeZoneInfo.FindSystemTimeZoneById("America/Bogota");

    [Fact]
    public async Task Sends_tenant_business_local_offset_and_normalized_phone_to_the_store()
    {
        var store = new FakeStore(Result.Success(42L));
        var handler = Handler(store);

        // 15:00 UTC == 10:00 in Bogota.
        var command = Command(new DateTimeOffset(2026, 3, 10, 15, 0, 0, TimeSpan.Zero));
        var result = await handler.HandleAsync(command, TestContext.Current.CancellationToken);

        Assert.True(result.IsSuccess);
        Assert.Equal(42, result.Value.AppointmentId);
        var request = Assert.Single(store.Requests);
        Assert.Equal(7, request.BusinessId);
        Assert.Equal(new DateTimeOffset(2026, 3, 10, 10, 0, 0, TimeSpan.FromHours(-5)), request.StartsAt);
        Assert.Equal(TimeSpan.FromHours(-5), request.StartsAt.Offset);
        Assert.Equal("+573001234567", request.CustomerPhoneE164);
        Assert.Equal(ActorType.CustomerToken, request.ActorType);
    }

    [Fact]
    public async Task Only_the_hash_of_the_token_reaches_the_store()
    {
        var store = new FakeStore(Result.Success(1L));

        var result = await Handler(store).HandleAsync(Command(), TestContext.Current.CancellationToken);

        Assert.True(AppointmentToken.TryHash(result.Value.Token, out var hash));
        Assert.Equal(hash, store.Requests[0].TokenHash);
    }

    [Fact]
    public async Task Store_failure_is_returned_as_is()
    {
        var store = new FakeStore(Result.Failure<long>(BookingErrors.SlotTaken));

        var result = await Handler(store).HandleAsync(Command(), TestContext.Current.CancellationToken);

        Assert.True(result.IsFailure);
        Assert.Equal(BookingErrors.SlotTaken, result.Error);
    }

    [Fact]
    public async Task Invalid_command_never_reaches_the_store()
    {
        var store = new FakeStore(Result.Success(1L));

        var result = await Handler(store).HandleAsync(Command() with { CustomerPhone = "123" }, TestContext.Current.CancellationToken);

        Assert.True(result.IsFailure);
        Assert.Equal("booking.validation", result.Error.Code);
        Assert.Empty(store.Requests);
    }

    [Fact]
    public async Task Without_tenant_nothing_is_booked()
    {
        var store = new FakeStore(Result.Success(1L));
        var handler = new BookAppointmentHandler(store, new BookAppointmentValidator(), new FakeTenant(0), new FakeUser());

        var result = await handler.HandleAsync(Command(), TestContext.Current.CancellationToken);

        Assert.Equal(BookingErrors.NoTenant, result.Error);
        Assert.Empty(store.Requests);
    }

    [Theory]
    [InlineData("", "3001234567", null, false)]
    [InlineData("Ana", "3001234567", null, true)]
    [InlineData("Ana", "3001234567", "ana@correo.co", true)]
    [InlineData("Ana", "3001234567", "no-es-correo", false)]
    [InlineData("Ana", "abc", null, false)]
    public void Validator_rules(string name, string phone, string? email, bool valid)
    {
        var command = Command() with { CustomerFullName = name, CustomerPhone = phone, CustomerEmail = email };

        Assert.Equal(valid, new BookAppointmentValidator().Validate(command).IsValid);
    }

    [Fact]
    public void Validator_rejects_start_times_off_the_five_minute_grid() =>
        Assert.False(new BookAppointmentValidator().Validate(Command(new DateTimeOffset(2026, 3, 10, 10, 7, 0, TimeSpan.FromHours(-5)))).IsValid);

    private static BookAppointmentHandler Handler(FakeStore store) =>
        new(store, new BookAppointmentValidator(), new FakeTenant(7), new FakeUser());

    private static BookAppointmentCommand Command(DateTimeOffset? startsAt = null) => new(
        ProfessionalId: 3,
        ServiceId: 5,
        StartsAt: startsAt ?? new DateTimeOffset(2026, 3, 10, 10, 0, 0, TimeSpan.FromHours(-5)),
        CustomerFullName: " Ana Gómez ",
        CustomerPhone: "300 123 4567",
        CustomerEmail: null,
        Source: AppointmentSource.Public);

    private sealed class FakeStore(Result<long> result) : IAppointmentBookingStore
    {
        public List<CreateAppointmentRequest> Requests { get; } = [];

        public Task<Result<long>> CreateAsync(CreateAppointmentRequest request, CancellationToken cancellationToken = default)
        {
            Requests.Add(request);
            return Task.FromResult(result);
        }

        public Task<Result> RescheduleAsync(RescheduleAppointmentRequest request, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }

    private sealed class FakeTenant(int businessId) : ITenantContext
    {
        public int BusinessId => businessId;

        public TimeZoneInfo TimeZone => Bogota;
    }

    private sealed class FakeUser : ICurrentUser
    {
        public string? UserId => null;

        public string? UserName => null;
    }
}
