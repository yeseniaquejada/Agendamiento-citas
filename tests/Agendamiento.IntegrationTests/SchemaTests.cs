using Agendamiento.Domain.Entities;
using Agendamiento.Infrastructure.Persistence;
using Agendamiento.Infrastructure.Scheduling;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using static Agendamiento.IntegrationTests.TestData;

namespace Agendamiento.IntegrationTests;

[Collection(SqlServerCollection.Name)]
public class SchemaTests(SqlServerFixture fixture)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Database_rejects_appointment_with_professional_of_another_business()
    {
        // Even bypassing the SP and the application, the composite FK (BusinessId, ProfessionalId) refuses it.
        var mine = await CreateBusinessAsync(fixture);
        var other = await CreateBusinessAsync(fixture);
        var customerId = await CreateCustomerAsync(mine);

        var ex = await Assert.ThrowsAsync<SqlException>(() => InsertRawAppointmentAsync(mine.BusinessId, other.ProfessionalIds[0], mine.ServiceId, customerId, minutes: 30));

        Assert.Equal(547, ex.Number);
        Assert.Contains("FK_Appointment_Professional", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Database_rejects_appointment_that_blocks_more_than_12_hours()
    {
        var business = await CreateBusinessAsync(fixture);
        var customerId = await CreateCustomerAsync(business);

        var ex = await Assert.ThrowsAsync<SqlException>(() => InsertRawAppointmentAsync(business.BusinessId, business.ProfessionalIds[0], business.ServiceId, customerId, minutes: 721));

        Assert.Equal(547, ex.Number);
        Assert.Contains("CK_Appointment_MaxBlockedMinutes", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Tenant_filter_hides_other_businesses_unless_disabled_by_name()
    {
        var mine = await CreateBusinessAsync(fixture, professionals: 2);
        var other = await CreateBusinessAsync(fixture, professionals: 3);

        await using var db = fixture.CreateContext(mine.BusinessId);
        var visible = await db.Professionals.Select(p => p.Id).ToListAsync(Ct);
        var all = await db.Professionals.IgnoreQueryFilters([AppDbContext.TenantFilter])
            .Where(p => p.BusinessId == mine.BusinessId || p.BusinessId == other.BusinessId)
            .CountAsync(Ct);

        Assert.Equal(mine.ProfessionalIds.Order(), visible.Order());
        Assert.Equal(5, all);
    }

    [Fact]
    public async Task Without_tenant_nothing_is_visible()
    {
        await CreateBusinessAsync(fixture);

        await using var db = fixture.CreateContext(businessId: 0);

        Assert.Equal(0, await db.Professionals.CountAsync(Ct));
        Assert.Equal(0, await db.Appointments.CountAsync(Ct));
    }

    [Fact]
    public async Task Colombian_holidays_2025_to_2030_are_loaded()
    {
        await using var db = fixture.CreateContext(businessId: 0);
        var provider = new HolidayProvider(db);

        var holidays2025 = await provider.GetHolidaysAsync(new DateOnly(2025, 1, 1), new DateOnly(2025, 12, 31), Ct);
        var lastYear = await provider.GetHolidaysAsync(new DateOnly(2030, 1, 1), new DateOnly(2030, 12, 31), Ct);

        Assert.Equal(17, holidays2025.Count);
        Assert.Contains(new DateOnly(2025, 6, 30), holidays2025);
        Assert.NotEmpty(lastYear);
    }

    [Fact]
    public async Task Slug_check_rejects_uppercase_and_spaces()
    {
        await using var db = fixture.CreateContext(businessId: 0);
        db.Businesses.Add(new Business { Name = "Mal", Slug = "Mal Slug" });

        var ex = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync(Ct));

        Assert.Contains("CK_Business_Slug", ex.InnerException?.Message, StringComparison.Ordinal);
    }

    private async Task<int> CreateCustomerAsync(TestBusiness business)
    {
        await using var db = fixture.CreateContext(business.BusinessId);
        var customer = new Customer { BusinessId = business.BusinessId, FullName = "Cliente", PhoneE164 = "+573009990000" };
        db.Customers.Add(customer);
        await db.SaveChangesAsync(Ct);
        return customer.Id;
    }

    private async Task InsertRawAppointmentAsync(int businessId, int professionalId, int serviceId, int customerId, int minutes)
    {
        await using var db = fixture.CreateContext(businessId);
        var startsAt = At(10);
        var endsAt = startsAt.AddMinutes(minutes);
        await db.Database.ExecuteSqlAsync(
            $"""
            INSERT booking.Appointment (BusinessId, ProfessionalId, ServiceId, CustomerId, StartsAt, EndsAt, BlockedUntil,
                                        Status, Source, PriceCop, TokenHash, CreatedAt)
            VALUES ({businessId}, {professionalId}, {serviceId}, {customerId}, {startsAt}, {endsAt}, {endsAt},
                    1, 1, 0, CRYPT_GEN_RANDOM(32), SYSDATETIMEOFFSET())
            """,
            Ct);
    }
}
