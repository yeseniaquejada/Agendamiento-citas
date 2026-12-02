using Agendamiento.Application.Abstractions;
using Agendamiento.Application.Availability;
using Agendamiento.Application.Booking;
using Agendamiento.Application.Common;
using Agendamiento.Application.Notifications;
using Agendamiento.Domain.Enums;
using Agendamiento.Domain.ValueObjects;

namespace Agendamiento.Application.Tests;

public class BookAppointmentHandlerTests
{
    private static readonly TimeZoneInfo Bogota = TimeZoneInfo.FindSystemTimeZoneById("America/Bogota");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Sends_tenant_business_local_offset_and_normalized_phone_to_the_store()
    {
        var store = new FakeStore(_ => Result.Success(42L));

        // 15:00 UTC == 10:00 in Bogota.
        var result = await Handler(store).HandleAsync(Command(new DateTimeOffset(2026, 3, 10, 15, 0, 0, TimeSpan.Zero)), Ct);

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
    public async Task Only_the_hash_of_the_token_reaches_the_store_and_the_plain_token_reaches_the_email()
    {
        var store = new FakeStore(_ => Result.Success(1L));
        var notifier = new FakeNotifier();

        var result = await Handler(store, notifier: notifier).HandleAsync(Command(), Ct);

        Assert.True(AppointmentToken.TryHash(result.Value.Token, out var hash));
        Assert.Equal(hash, store.Requests[0].TokenHash);
        Assert.Equal(result.Value.Token, Assert.Single(notifier.Confirmations).Token);
    }

    [Fact]
    public async Task Public_booking_of_a_time_that_is_not_offered_never_reaches_the_store()
    {
        var store = new FakeStore(_ => Result.Success(1L));

        var result = await Handler(store, candidates: []).HandleAsync(Command(), Ct);

        Assert.Equal(BookingErrors.SlotTaken, result.Error);
        Assert.Empty(store.Requests);
    }

    [Fact]
    public async Task Any_professional_falls_back_to_the_next_candidate_when_the_first_is_taken()
    {
        var store = new FakeStore(r => r.ProfessionalId == 1 ? Result.Failure<long>(BookingErrors.SlotTaken) : Result.Success(99L));

        var result = await Handler(store, candidates: [1, 2]).HandleAsync(Command() with { ProfessionalId = null }, Ct);

        Assert.True(result.IsSuccess);
        Assert.Equal(2, result.Value.ProfessionalId);
        Assert.Equal([1, 2], store.Requests.Select(r => r.ProfessionalId));
    }

    [Fact]
    public async Task Other_errors_stop_the_fallback()
    {
        var store = new FakeStore(_ => Result.Failure<long>(BookingErrors.ServiceUnavailable));

        var result = await Handler(store, candidates: [1, 2]).HandleAsync(Command() with { ProfessionalId = null }, Ct);

        Assert.Equal(BookingErrors.ServiceUnavailable, result.Error);
        Assert.Single(store.Requests);
    }

    [Fact]
    public async Task Panel_booking_skips_the_offered_slot_check_but_keeps_the_store_check()
    {
        var store = new FakeStore(_ => Result.Success(5L));
        var user = new FakeUser { IsAdmin = true };

        var result = await Handler(store, candidates: [], user: user).HandleAsync(Command() with { Source = AppointmentSource.Panel }, Ct);

        Assert.True(result.IsSuccess);
        Assert.Equal(ActorType.User, store.Requests[0].ActorType);
    }

    [Fact]
    public async Task Professional_cannot_book_into_another_professionals_agenda()
    {
        var store = new FakeStore(_ => Result.Success(5L));
        var user = new FakeUser { ProfessionalId = 8 };

        var result = await Handler(store, user: user).HandleAsync(Command() with { Source = AppointmentSource.Panel, ProfessionalId = 3 }, Ct);

        Assert.Equal(CommonErrors.Forbidden, result.Error);
        Assert.Empty(store.Requests);
    }

    [Fact]
    public async Task Store_failure_is_returned_as_is()
    {
        var store = new FakeStore(_ => Result.Failure<long>(BookingErrors.SlotTaken));

        var result = await Handler(store).HandleAsync(Command(), Ct);

        Assert.Equal(BookingErrors.SlotTaken, result.Error);
    }

    [Fact]
    public async Task Invalid_command_never_reaches_the_store()
    {
        var store = new FakeStore(_ => Result.Success(1L));

        var result = await Handler(store).HandleAsync(Command() with { CustomerPhone = "123" }, Ct);

        Assert.Equal("booking.validation", result.Error.Code);
        Assert.Empty(store.Requests);
    }

    [Fact]
    public async Task Without_tenant_nothing_is_booked()
    {
        var store = new FakeStore(_ => Result.Success(1L));
        var handler = new BookAppointmentHandler(store, new BookAppointmentValidator(), new FakeTenant(0), new FakeUser(), new FakeAvailability([3]), new FakeNotifier());

        var result = await handler.HandleAsync(Command(), Ct);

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

    private static BookAppointmentHandler Handler(FakeStore store, int[]? candidates = null, FakeUser? user = null, FakeNotifier? notifier = null) =>
        new(store, new BookAppointmentValidator(), new FakeTenant(7), user ?? new FakeUser(), new FakeAvailability(candidates ?? [3]), notifier ?? new FakeNotifier());

    private static BookAppointmentCommand Command(DateTimeOffset? startsAt = null) => new(
        ProfessionalId: 3,
        ServiceId: 5,
        StartsAt: startsAt ?? new DateTimeOffset(2026, 3, 10, 10, 0, 0, TimeSpan.FromHours(-5)),
        CustomerFullName: " Ana Gómez ",
        CustomerPhone: "300 123 4567",
        CustomerEmail: null,
        Source: AppointmentSource.Public);

    private sealed class FakeStore(Func<CreateAppointmentRequest, Result<long>> respond) : IAppointmentBookingStore
    {
        public List<CreateAppointmentRequest> Requests { get; } = [];

        public Task<Result<long>> CreateAsync(CreateAppointmentRequest request, CancellationToken cancellationToken = default)
        {
            Requests.Add(request);
            return Task.FromResult(respond(request));
        }

        public Task<Result> RescheduleAsync(RescheduleAppointmentRequest request, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }

    private sealed class FakeAvailability(int[] candidates) : IAvailabilityService
    {
        public Task<IReadOnlyList<AvailableSlot>> GetSlotsAsync(SlotQuery query, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<AvailableSlot>>([]);

        public Task<DateOnly?> FindNextDateAsync(SlotQuery query, int maxDays, CancellationToken cancellationToken = default) =>
            Task.FromResult<DateOnly?>(null);

        public Task<IReadOnlyList<int>> GetCandidatesAsync(SlotQuery query, DateTimeOffset startsAt, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<int>>(candidates);
    }

    private sealed class FakeNotifier : IBookingNotifier
    {
        public List<(long Id, string Token)> Confirmations { get; } = [];

        public Task SendConfirmationAsync(int businessId, long appointmentId, string token, CancellationToken cancellationToken = default)
        {
            Confirmations.Add((appointmentId, token));
            return Task.CompletedTask;
        }

        public Task SendRescheduledAsync(int businessId, long appointmentId, CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task SendCancelledAsync(int businessId, long appointmentId, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }

    private sealed class FakeTenant(int businessId) : ITenantContext
    {
        public int BusinessId => businessId;

        public TimeZoneInfo TimeZone => Bogota;
    }

    private sealed class FakeUser : ICurrentUser
    {
        public string? UserId => IsAdmin || ProfessionalId is not null ? "user-1" : null;

        public string? UserName => UserId;

        public bool IsAdmin { get; init; }

        public int? ProfessionalId { get; init; }
    }
}
