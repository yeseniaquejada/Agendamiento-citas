using Agendamiento.Application.Abstractions;
using Agendamiento.Application.Availability;
using Agendamiento.Application.Booking;
using Agendamiento.Application.Catalog;
using Agendamiento.Application.Common;
using Agendamiento.Application.Customers;
using Agendamiento.Application.Notifications;
using Agendamiento.Application.Panel;
using Agendamiento.Domain.Entities;
using Agendamiento.Domain.Enums;
using Agendamiento.Infrastructure.Booking;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using static Agendamiento.IntegrationTests.SqlServerFixture;

namespace Agendamiento.IntegrationTests;

/// <summary>Phase 2 use cases against SQL Server: public booking, e-mail link, panel agenda, customers and configuration.</summary>
[Collection(SqlServerCollection.Name)]
public class MvpFlowTests(SqlServerFixture fixture)
{
    private static readonly TimeZoneInfo Bogota = TimeZoneInfo.FindSystemTimeZoneById("America/Bogota");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // A weekday a few days ahead, never a holiday.
    private static readonly DateOnly Day = NextWorkingDay();

    [Fact]
    public async Task Public_booking_takes_an_offered_slot_sends_email_and_removes_the_slot()
    {
        var biz = await CreateBusinessAsync();
        var app = Services(biz.Id);

        var before = await app.Availability.GetSlotsAsync(new SlotQuery(biz.Id, biz.HaircutId, null, Day), Ct);
        var slot = before.First(s => s.StartsAt.Hour == 10);
        var result = await app.Booking.HandleForBusinessAsync(new BookingTarget(biz.Id, Bogota), Command(slot.StartsAt, null, "ana@correo.test"), Ct);

        Assert.True(result.IsSuccess);
        var email = Assert.Single(app.Email.Sent);
        Assert.Equal("ana@correo.test", email.To);
        Assert.Contains($"/cita/{result.Value.Token}", email.HtmlBody, StringComparison.Ordinal);

        var after = await app.Availability.GetSlotsAsync(new SlotQuery(biz.Id, biz.HaircutId, result.Value.ProfessionalId, Day), Ct);
        Assert.DoesNotContain(after, s => s.StartsAt == slot.StartsAt);

        await using var db = fixture.CreateContext(biz.Id);
        var log = await db.NotificationLogs.SingleAsync(n => n.AppointmentId == result.Value.AppointmentId, Ct);
        Assert.Equal(NotificationStatus.Sent, log.Status);
    }

    [Fact]
    public async Task Public_booking_outside_working_hours_is_rejected()
    {
        var biz = await CreateBusinessAsync();
        var app = Services(biz.Id);
        var threeAm = new DateTimeOffset(Day.ToDateTime(new TimeOnly(3, 0)), TimeSpan.FromHours(-5));

        var result = await app.Booking.HandleForBusinessAsync(new BookingTarget(biz.Id, Bogota), Command(threeAm, biz.ProfessionalIds[0]), Ct);

        Assert.Equal(BookingErrors.SlotTaken, result.Error);
    }

    [Fact]
    public async Task Any_professional_assigns_the_free_one()
    {
        var biz = await CreateBusinessAsync(professionals: 2);
        var app = Services(biz.Id);
        var ten = At(10);

        var first = await app.Booking.HandleForBusinessAsync(new BookingTarget(biz.Id, Bogota), Command(ten, null, phone: "3001000001"), Ct);
        var second = await app.Booking.HandleForBusinessAsync(new BookingTarget(biz.Id, Bogota), Command(ten, null, phone: "3001000002"), Ct);
        var third = await app.Booking.HandleForBusinessAsync(new BookingTarget(biz.Id, Bogota), Command(ten, null, phone: "3001000003"), Ct);

        Assert.True(first.IsSuccess);
        Assert.True(second.IsSuccess);
        Assert.NotEqual(first.Value.ProfessionalId, second.Value.ProfessionalId);
        Assert.Equal(BookingErrors.SlotTaken, third.Error);
    }

    [Fact]
    public async Task Holiday_has_no_slots_when_the_business_is_closed()
    {
        var biz = await CreateBusinessAsync();
        var app = Services(biz.Id);
        var holiday = Domain.Holidays.ColombianHolidayCalculator.GetHolidays(Day.Year + 1)[0].Date;

        Assert.Empty(await app.Availability.GetSlotsAsync(new SlotQuery(biz.Id, biz.HaircutId, null, holiday), Ct));
    }

    [Fact]
    public async Task Customer_link_cancels_within_policy_and_records_the_customer_as_actor()
    {
        var biz = await CreateBusinessAsync();
        var app = Services(biz.Id);
        var booked = await app.Booking.HandleForBusinessAsync(new BookingTarget(biz.Id, Bogota), Command(At(11), biz.ProfessionalIds[0], "luis@correo.test"), Ct);

        var view = await app.Customer.GetAsync(booked.Value.Token, Ct);
        var cancel = await app.Customer.CancelAsync(booked.Value.Token, Ct);
        var again = await app.Customer.CancelAsync(booked.Value.Token, Ct);

        Assert.True(view.Value.CanModify);
        Assert.True(cancel.IsSuccess);
        Assert.Equal(CustomerLinkErrors.OutsidePolicy, again.Error);
        await using var db = fixture.CreateContext(biz.Id);
        var audit = await db.AppointmentAudits.SingleAsync(a => a.AppointmentId == booked.Value.AppointmentId && a.Action == AuditAction.Cancelled, Ct);
        Assert.Equal(ActorType.CustomerToken, audit.ActorType);
        Assert.Contains(app.Email.Sent, m => m.Subject.Contains("cancelada", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Customer_link_is_blocked_after_the_cancellation_deadline()
    {
        var biz = await CreateBusinessAsync(cancellationNotice: 20 * 24 * 60);
        var app = Services(biz.Id);
        var booked = await app.Booking.HandleForBusinessAsync(new BookingTarget(biz.Id, Bogota), Command(At(9), biz.ProfessionalIds[0]), Ct);

        var view = await app.Customer.GetAsync(booked.Value.Token, Ct);
        var cancel = await app.Customer.CancelAsync(booked.Value.Token, Ct);

        Assert.False(view.Value.CanModify);
        Assert.Equal(CustomerLinkErrors.OutsidePolicy, cancel.Error);
    }

    [Fact]
    public async Task Customer_link_reschedules_to_an_offered_slot()
    {
        var biz = await CreateBusinessAsync();
        var app = Services(biz.Id);
        var booked = await app.Booking.HandleForBusinessAsync(new BookingTarget(biz.Id, Bogota), Command(At(9), biz.ProfessionalIds[0]), Ct);

        var slots = await app.Customer.GetRescheduleSlotsAsync(booked.Value.Token, Day, Ct);
        var moved = await app.Customer.RescheduleAsync(booked.Value.Token, At(15), Ct);
        var bad = await app.Customer.RescheduleAsync(booked.Value.Token, At(23), Ct);

        Assert.Contains(slots.Value, s => s.StartsAt == At(9)); // its own slot is offered back
        Assert.True(moved.IsSuccess);
        Assert.Equal(BookingErrors.SlotTaken, bad.Error);
        Assert.Equal(At(15), (await app.Customer.GetAsync(booked.Value.Token, Ct)).Value.StartsAt);
    }

    [Fact]
    public async Task Malformed_or_unknown_link_is_rejected()
    {
        var app = Services(0);

        Assert.Equal(CustomerLinkErrors.InvalidLink, (await app.Customer.GetAsync("nada", Ct)).Error);
        Assert.Equal(CustomerLinkErrors.InvalidLink, (await app.Customer.GetAsync(Domain.ValueObjects.AppointmentToken.Generate().PlainValue, Ct)).Error);
    }

    [Fact]
    public async Task Professional_sees_and_manages_only_their_own_agenda()
    {
        var biz = await CreateBusinessAsync(professionals: 2);
        var admin = Services(biz.Id, new TestCurrentUser("admin", isAdmin: true));
        var mine = await admin.Booking.HandleAsync(Command(At(9), biz.ProfessionalIds[0]) with { Source = AppointmentSource.Panel }, Ct);
        var theirs = await admin.Booking.HandleAsync(Command(At(9), biz.ProfessionalIds[1], phone: "3001000009") with { Source = AppointmentSource.Panel }, Ct);

        var pro = Services(biz.Id, new TestCurrentUser("pro", professionalId: biz.ProfessionalIds[0]));
        var visible = await pro.Agenda.GetRangeAsync(Day, Day.AddDays(1), professionalId: null, Ct);
        var forbidden = await pro.Agenda.ChangeStatusAsync(theirs.Value.AppointmentId, AppointmentStatus.Completed, Ct);
        var allowed = await pro.Agenda.ChangeStatusAsync(mine.Value.AppointmentId, AppointmentStatus.Completed, Ct);
        var adminSees = await admin.Agenda.GetRangeAsync(Day, Day.AddDays(1), professionalId: null, Ct);

        Assert.Equal([mine.Value.AppointmentId], visible.Select(v => v.Id));
        Assert.Equal(CommonErrors.Forbidden, forbidden.Error);
        Assert.True(allowed.IsSuccess);
        Assert.Equal(2, adminSees.Count);
    }

    [Fact]
    public async Task Invalid_status_transition_is_a_friendly_error()
    {
        var biz = await CreateBusinessAsync();
        var admin = Services(biz.Id, new TestCurrentUser("admin", isAdmin: true));
        var booked = await admin.Booking.HandleAsync(Command(At(9), biz.ProfessionalIds[0]) with { Source = AppointmentSource.Panel }, Ct);
        await admin.Agenda.ChangeStatusAsync(booked.Value.AppointmentId, AppointmentStatus.Cancelled, Ct);

        var result = await admin.Agenda.ChangeStatusAsync(booked.Value.AppointmentId, AppointmentStatus.Completed, Ct);

        Assert.Equal("common.validation", result.Error.Code);
    }

    [Fact]
    public async Task Customer_list_counts_no_shows_from_appointments()
    {
        var biz = await CreateBusinessAsync();
        var admin = Services(biz.Id, new TestCurrentUser("admin", isAdmin: true));
        var a = await admin.Booking.HandleAsync(Command(At(9), biz.ProfessionalIds[0], phone: "3005550123") with { Source = AppointmentSource.Panel }, Ct);
        await admin.Agenda.ChangeStatusAsync(a.Value.AppointmentId, AppointmentStatus.NoShow, Ct);

        var page = await admin.Customers.SearchAsync("300 555 0123", 1, ct: Ct);
        var byName = await admin.Customers.SearchAsync("Cliente", 1, ct: Ct);

        var row = Assert.Single(page.Items);
        Assert.Equal(1, row.NoShows);
        Assert.Equal(1, byName.Total);
    }

    [Fact]
    public async Task Admin_configures_schedule_and_it_drives_availability()
    {
        var biz = await CreateBusinessAsync();
        var admin = Services(biz.Id, new TestCurrentUser("admin", isAdmin: true));
        var pid = biz.ProfessionalIds[0];

        var overlapping = await admin.Catalog.SaveScheduleAsync(pid, new ScheduleInput(
            [new WeeklyWindow(Day.DayOfWeek, new TimeOnly(8, 0), new TimeOnly(12, 0)), new WeeklyWindow(Day.DayOfWeek, new TimeOnly(11, 0), new TimeOnly(13, 0))], []), Ct);
        var saved = await admin.Catalog.SaveScheduleAsync(pid, new ScheduleInput(
            [new WeeklyWindow(Day.DayOfWeek, new TimeOnly(14, 0), new TimeOnly(15, 0))], []), Ct);
        var slots = await admin.Availability.GetSlotsAsync(new SlotQuery(biz.Id, biz.HaircutId, pid, Day), Ct);

        Assert.Equal("common.validation", overlapping.Error.Code);
        Assert.True(saved.IsSuccess);
        Assert.All(slots, s => Assert.Equal(14, s.StartsAt.Hour));
    }

    [Fact]
    public async Task Configuration_requires_the_admin_role()
    {
        var biz = await CreateBusinessAsync();
        var pro = Services(biz.Id, new TestCurrentUser("pro", professionalId: biz.ProfessionalIds[0]));

        var result = await pro.Catalog.SaveServiceAsync(new ServiceInput(null, "Hackeo", 30, 0, "#000000", true, []), Ct);

        Assert.Equal(CommonErrors.Forbidden, result.Error);
    }

    [Fact]
    public async Task Admin_saves_a_service_and_rejects_duplicate_names()
    {
        var biz = await CreateBusinessAsync();
        var admin = Services(biz.Id, new TestCurrentUser("admin", isAdmin: true));

        var created = await admin.Catalog.SaveServiceAsync(new ServiceInput(null, "Barba", 20, 20000, "#123456", true, biz.ProfessionalIds), Ct);
        var duplicate = await admin.Catalog.SaveServiceAsync(new ServiceInput(null, "Barba", 20, 20000, "#123456", true, []), Ct);
        var services = await admin.Catalog.GetServicesAsync(Ct);

        Assert.True(created.IsSuccess);
        Assert.Equal("common.validation", duplicate.Error.Code);
        Assert.Equal(biz.ProfessionalIds, services.Single(s => s.Name == "Barba").ProfessionalIds.Order());
    }

    // ---------- Setup ----------

    private sealed record Biz(int Id, int HaircutId, int[] ProfessionalIds);

    private sealed record App(
        BookAppointmentHandler Booking,
        IAvailabilityService Availability,
        CustomerAppointmentService Customer,
        AgendaService Agenda,
        CustomerService Customers,
        CatalogService Catalog,
        FakeEmail Email);

    private App Services(int businessId, ICurrentUser? user = null)
    {
        user ??= new TestCurrentUser(null);
        var tenant = new TestTenant(businessId);
        var factory = fixture.CreateFactory(businessId, user);
        var store = new AppointmentBookingStore(fixture.CreateContext(businessId));
        var email = new FakeEmail();
        var availability = new AvailabilityService(factory, TimeProvider.System);
        var notifier = new BookingNotifier(factory, email, new FakeLinks(), TimeProvider.System, NullLogger<BookingNotifier>.Instance);
        return new App(
            new BookAppointmentHandler(store, new BookAppointmentValidator(), tenant, user, availability, notifier),
            availability,
            new CustomerAppointmentService(factory, store, availability, notifier, TimeProvider.System),
            new AgendaService(factory, user, tenant, store, notifier, TimeProvider.System),
            new CustomerService(factory, new CustomerInputValidator()),
            new CatalogService(factory, user, tenant, new ServiceInputValidator(), new ProfessionalInputValidator(),
                new ScheduleInputValidator(), new TimeOffInputValidator(), new BusinessSettingsInputValidator(), TimeProvider.System),
            email);
    }

    private async Task<Biz> CreateBusinessAsync(int professionals = 1, short cancellationNotice = 60)
    {
        await using var db = fixture.CreateContext(0);
        var business = new Business
        {
            Name = "Negocio MVP",
            Slug = "mvp-" + Guid.NewGuid().ToString("N")[..12],
            BufferMinutes = 0,
            SlotIntervalMinutes = 30,
            MinBookingNoticeMinutes = 0,
            MaxAdvanceDays = 60,
            CancellationNoticeMinutes = cancellationNotice,
        };
        db.Businesses.Add(business);
        await db.SaveChangesAsync(Ct);

        var haircut = new Service { BusinessId = business.Id, Name = "Corte", DurationMinutes = 30, PriceCop = 30000 };
        var staff = Enumerable.Range(1, professionals).Select(i => new Professional { BusinessId = business.Id, DisplayName = $"Pro {i}" }).ToList();
        db.Services.Add(haircut);
        db.Professionals.AddRange(staff);
        await db.SaveChangesAsync(Ct);

        foreach (var p in staff)
        {
            db.ProfessionalServices.Add(new ProfessionalService { BusinessId = business.Id, ProfessionalId = p.Id, ServiceId = haircut.Id });
            foreach (var day in Enum.GetValues<DayOfWeek>())
            {
                db.WorkingHours.Add(new WorkingHours { BusinessId = business.Id, ProfessionalId = p.Id, DayOfWeek = day, StartTime = new TimeOnly(8, 0), EndTime = new TimeOnly(20, 0) });
            }
        }

        await db.SaveChangesAsync(Ct);
        _haircutId = haircut.Id;
        return new Biz(business.Id, haircut.Id, staff.Select(p => p.Id).ToArray());
    }

    private int _haircutId;

    private BookAppointmentCommand Command(DateTimeOffset startsAt, int? professionalId, string? email = null, string phone = "3001112233") =>
        new(professionalId, _haircutId, startsAt, "Cliente Prueba", phone, email, AppointmentSource.Public);

    private static DateTimeOffset At(int hour) => new(Day.ToDateTime(new TimeOnly(hour, 0)), TimeSpan.FromHours(-5));

    private static DateOnly NextWorkingDay()
    {
        var holidays = Domain.Holidays.ColombianHolidayCalculator.GetHolidays(DateTime.UtcNow.Year, DateTime.UtcNow.Year + 1).Select(h => h.Date).ToHashSet();
        var day = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, Bogota).DateTime).AddDays(10);
        while (holidays.Contains(day) || day.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday)
        {
            day = day.AddDays(1);
        }

        return day;
    }

    private sealed class FakeEmail : IEmailSender
    {
        public List<EmailMessage> Sent { get; } = [];

        public Task SendAsync(EmailMessage message, CancellationToken cancellationToken = default)
        {
            lock (Sent)
            {
                Sent.Add(message);
            }

            return Task.CompletedTask;
        }
    }

    private sealed class FakeLinks : IPublicLinks
    {
        public string ManageAppointment(string token) => $"https://test/cita/{token}";

        public string Booking(string slug) => $"https://test/reservar/{slug}";
    }
}
