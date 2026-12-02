using Agendamiento.Application.Booking;
using Agendamiento.Application.Common;
using Agendamiento.Domain.Enums;
using Agendamiento.Infrastructure.Booking;
using Microsoft.EntityFrameworkCore;
using static Agendamiento.IntegrationTests.TestData;

namespace Agendamiento.IntegrationTests;

/// <summary>
/// Proof that booking.usp_CreateAppointment never creates double bookings, even when
/// many requests hit the same professional at the same instant (see docs/concurrencia.md).
/// </summary>
[Collection(SqlServerCollection.Name)]
public class ConcurrencyTests(SqlServerFixture fixture)
{
    private const int Parallel = 20;

    [Fact]
    public async Task Twenty_simultaneous_bookings_of_the_same_slot_create_exactly_one()
    {
        var business = await CreateBusinessAsync(fixture);

        var results = await RunSimultaneouslyAsync(business, i => Request(business, At(10), phone: Phone(i)));

        Assert.Single(results, r => r.IsSuccess);
        Assert.All(results.Where(r => r.IsFailure), r => Assert.Equal(BookingErrors.SlotTaken, r.Error));
        Assert.Equal(1, await CountActiveAsync(business));
    }

    [Fact]
    public async Task Twenty_simultaneous_overlapping_bookings_with_different_starts_create_exactly_one()
    {
        // 10:00, 10:01 ... 10:19: every pair overlaps (30 min service + 10 min buffer), but none starts at the same time,
        // so a unique index could never catch them. The key-range lock does.
        var business = await CreateBusinessAsync(fixture);

        var results = await RunSimultaneouslyAsync(business, i => Request(business, At(10, i), phone: Phone(i)));

        Assert.Single(results, r => r.IsSuccess);
        Assert.Equal(Parallel - 1, results.Count(r => r.Error == BookingErrors.SlotTaken));
        Assert.Equal(1, await CountActiveAsync(business));
    }

    [Fact]
    public async Task Simultaneous_bookings_for_different_professionals_do_not_block_each_other()
    {
        var business = await CreateBusinessAsync(fixture, professionals: 4);

        var results = await RunSimultaneouslyAsync(
            business,
            i => Request(business, At(10), professionalId: business.ProfessionalIds[i % 4], phone: Phone(i)));

        Assert.Equal(4, results.Count(r => r.IsSuccess));
        Assert.Equal(4, await CountActiveAsync(business));
    }

    /// <summary>
    /// Starts <see cref="Parallel"/> bookings, each on its own open connection, released at the same moment.
    /// A deadlock (error 1205) would surface as an exception and fail the test.
    /// </summary>
    private async Task<IReadOnlyList<Result<long>>> RunSimultaneouslyAsync(TestBusiness business, Func<int, CreateAppointmentRequest> requestFor)
    {
        var contexts = Enumerable.Range(0, Parallel).Select(_ => fixture.CreateContext(business.BusinessId)).ToList();
        try
        {
            foreach (var db in contexts)
            {
                await db.Database.OpenConnectionAsync(TestContext.Current.CancellationToken);
            }

            var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var tasks = contexts.Select((db, i) => Task.Run(async () =>
            {
                await gate.Task;
                return await new AppointmentBookingStore(db).CreateAsync(requestFor(i));
            })).ToList();

            gate.SetResult();
            return await Task.WhenAll(tasks);
        }
        finally
        {
            foreach (var db in contexts)
            {
                await db.DisposeAsync();
            }
        }
    }

    private async Task<int> CountActiveAsync(TestBusiness business)
    {
        await using var db = fixture.CreateContext(business.BusinessId);
        return await db.Appointments.CountAsync(
            a => a.Status == AppointmentStatus.Pending || a.Status == AppointmentStatus.Confirmed,
            TestContext.Current.CancellationToken);
    }

    private static string Phone(int i) => $"+57300222{i:D4}";
}
