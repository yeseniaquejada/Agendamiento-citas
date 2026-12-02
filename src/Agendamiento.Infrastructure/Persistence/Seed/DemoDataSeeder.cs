using Agendamiento.Application.Availability;
using Agendamiento.Domain.Entities;
using Agendamiento.Domain.Enums;
using Agendamiento.Domain.Rules;
using Agendamiento.Domain.ValueObjects;
using Agendamiento.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Agendamiento.Infrastructure.Persistence.Seed;

/// <summary>
/// Demo data: "Barbería El Poblado" (fictitious) in Medellín with 3 professionals, 6 services,
/// ~40 customers and about two months of appointments (45 days back, 15 ahead) with realistic statuses.
/// Idempotent: does nothing if the business already exists. Development only.
/// </summary>
public sealed class DemoDataSeeder(
    AppDbContext db,
    UserManager<ApplicationUser> userManager,
    TimeProvider clock,
    ILogger<DemoDataSeeder> logger)
{
    public const string BusinessSlug = "barberia-el-poblado";
    public const string AdminEmail = "admin@barberia-el-poblado.test";

    private const int DaysBack = 45;
    private const int DaysAhead = 15;

    // Fixed seed: the same data on every machine.
    private readonly Random _random = new(20260301);

    public async Task SeedAsync(string demoPassword, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(demoPassword);

        if (await db.Businesses.AnyAsync(b => b.Slug == BusinessSlug, cancellationToken))
        {
            logger.LogInformation("Demo data already present; skipping seed.");
            return;
        }

        var business = new Business
        {
            Name = "Barbería El Poblado",
            Slug = BusinessSlug,
            BufferMinutes = 10,
            SlotIntervalMinutes = 15,
            CancellationNoticeMinutes = 120,
            MinBookingNoticeMinutes = 60,
            MaxAdvanceDays = 30,
            OpensOnHolidays = false,
            RequiresApproval = false,
            Phone = "+576045550100",
            Email = "hola@barberia-el-poblado.test",
        };
        db.Businesses.Add(business);
        await db.SaveChangesAsync(cancellationToken);

        var services = CreateServices(business.Id);
        var professionals = CreateProfessionals(business.Id);
        db.Services.AddRange(services);
        db.Professionals.AddRange(professionals);
        await db.SaveChangesAsync(cancellationToken);

        AssignServices(business.Id, professionals, services);
        AddSchedules(business.Id, professionals);
        var timeOff = AddTimeOff(business.Id, professionals);
        var customers = CreateCustomers(business.Id);
        db.Customers.AddRange(customers);
        await db.SaveChangesAsync(cancellationToken);

        await CreateUsersAsync(business, professionals, demoPassword);

        var holidays = await db.Holidays.AsNoTracking().Select(h => h.Date).ToListAsync(cancellationToken);
        var appointments = CreateAppointments(business, professionals, services, customers, timeOff, holidays.ToHashSet());
        db.Appointments.AddRange(appointments);
        await db.SaveChangesAsync(cancellationToken);

        logger.LogInformation(
            "Demo data created: {Professionals} professionals, {Services} services, {Customers} customers, {Appointments} appointments.",
            professionals.Count, services.Count, customers.Count, appointments.Count);
    }

    private static List<Service> CreateServices(int businessId) =>
    [
        new() { BusinessId = businessId, Name = "Corte clásico", DurationMinutes = 30, PriceCop = 35000, ColorHex = "#2563EB" },
        new() { BusinessId = businessId, Name = "Corte + barba", DurationMinutes = 60, PriceCop = 55000, ColorHex = "#7C3AED" },
        new() { BusinessId = businessId, Name = "Arreglo de barba", DurationMinutes = 30, PriceCop = 25000, ColorHex = "#059669" },
        new() { BusinessId = businessId, Name = "Corte infantil", DurationMinutes = 30, PriceCop = 28000, ColorHex = "#F59E0B" },
        new() { BusinessId = businessId, Name = "Afeitado con toalla caliente", DurationMinutes = 45, PriceCop = 40000, ColorHex = "#DC2626" },
        new() { BusinessId = businessId, Name = "Tinte de barba", DurationMinutes = 45, PriceCop = 45000, ColorHex = "#0891B2" },
    ];

    private static List<Professional> CreateProfessionals(int businessId) =>
    [
        new() { BusinessId = businessId, DisplayName = "Carlos Restrepo", ColorHex = "#1D4ED8" },
        new() { BusinessId = businessId, DisplayName = "Andrés Gómez", ColorHex = "#B45309" },
        new() { BusinessId = businessId, DisplayName = "Valentina Ríos", ColorHex = "#BE185D" },
    ];

    private void AssignServices(int businessId, List<Professional> professionals, List<Service> services)
    {
        int[][] offered =
        [
            [0, 1, 2, 3, 4, 5],  // Carlos: everything
            [0, 1, 2, 4],        // Andrés
            [0, 2, 3, 5],        // Valentina
        ];

        for (var p = 0; p < professionals.Count; p++)
        {
            foreach (var s in offered[p])
            {
                db.ProfessionalServices.Add(new ProfessionalService
                {
                    BusinessId = businessId,
                    ProfessionalId = professionals[p].Id,
                    ServiceId = services[s].Id,
                });
            }
        }
    }

    private void AddSchedules(int businessId, List<Professional> professionals)
    {
        var weekdays = new[] { DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday };

        // Carlos: Monday to Saturday 9:00-19:00, lunch 12:30-13:30.
        foreach (var day in weekdays.Append(DayOfWeek.Saturday))
        {
            AddWorking(professionals[0], day, 9, 0, 19, 0);
            AddBreak(professionals[0], day, 12, 30, 13, 30);
        }

        // Andrés: Tuesday to Saturday, split shift 8:00-12:00 and 14:00-20:00.
        foreach (var day in weekdays.Skip(1).Append(DayOfWeek.Saturday))
        {
            AddWorking(professionals[1], day, 8, 0, 12, 0);
            AddWorking(professionals[1], day, 14, 0, 20, 0);
        }

        // Valentina: Monday to Friday 10:00-19:00 with lunch 13:00-14:00, Saturday 9:00-14:00.
        foreach (var day in weekdays)
        {
            AddWorking(professionals[2], day, 10, 0, 19, 0);
            AddBreak(professionals[2], day, 13, 0, 14, 0);
        }

        AddWorking(professionals[2], DayOfWeek.Saturday, 9, 0, 14, 0);

        void AddWorking(Professional p, DayOfWeek day, int h1, int m1, int h2, int m2) =>
            db.WorkingHours.Add(new WorkingHours
            {
                BusinessId = businessId, ProfessionalId = p.Id, DayOfWeek = day,
                StartTime = new TimeOnly(h1, m1), EndTime = new TimeOnly(h2, m2),
            });

        void AddBreak(Professional p, DayOfWeek day, int h1, int m1, int h2, int m2) =>
            db.BreakTimes.Add(new BreakTime
            {
                BusinessId = businessId, ProfessionalId = p.Id, DayOfWeek = day,
                StartTime = new TimeOnly(h1, m1), EndTime = new TimeOnly(h2, m2),
            });
    }

    private List<TimeOff> AddTimeOff(int businessId, List<Professional> professionals)
    {
        var today = Today();
        var timeOff = new List<TimeOff>
        {
            // Valentina on vacation for two days next week.
            new()
            {
                BusinessId = businessId, ProfessionalId = professionals[2].Id,
                StartsAt = Local(today.AddDays(8), 0, 0), EndsAt = Local(today.AddDays(10), 0, 0),
                Reason = "Vacaciones",
            },
            // The whole business closes for a training morning in the past.
            new()
            {
                BusinessId = businessId, ProfessionalId = null,
                StartsAt = Local(today.AddDays(-20), 8, 0), EndsAt = Local(today.AddDays(-20), 12, 0),
                Reason = "Capacitación del equipo",
            },
        };

        db.TimeOffs.AddRange(timeOff);
        return timeOff;
    }

    private static List<Customer> CreateCustomers(int businessId)
    {
        string[] firstNames = ["Juan", "Santiago", "Mateo", "Sebastián", "Daniel", "Alejandro", "Samuel", "Tomás", "Nicolás", "Felipe",
                               "Camila", "Valeria", "Mariana", "Sofía", "Isabella", "Laura", "Daniela", "Sara", "Juliana", "Manuela"];
        string[] lastNames = ["García", "Rodríguez", "Martínez", "López", "Hernández", "Gómez", "Ramírez", "Torres", "Álvarez", "Zapata",
                              "Restrepo", "Ospina", "Cardona", "Henao", "Montoya", "Arango", "Vélez", "Jaramillo", "Correa", "Uribe"];

        return Enumerable.Range(0, 40)
            .Select(i => new Customer
            {
                BusinessId = businessId,
                FullName = $"{firstNames[i % firstNames.Length]} {lastNames[(i * 7) % lastNames.Length]}",
                PhoneE164 = $"+57300555{i + 1:D4}",
                Email = i % 3 == 0 ? null : $"cliente{i + 1:D2}@correo.test",
            })
            .ToList();
    }

    private async Task CreateUsersAsync(Business business, List<Professional> professionals, string password)
    {
        await CreateUserAsync(AdminEmail, "Laura Mejía", Roles.Admin);

        string[] emails = ["carlos@barberia-el-poblado.test", "andres@barberia-el-poblado.test", "valentina@barberia-el-poblado.test"];
        for (var i = 0; i < professionals.Count; i++)
        {
            professionals[i].UserId = await CreateUserAsync(emails[i], professionals[i].DisplayName, Roles.Professional);
        }

        async Task<string> CreateUserAsync(string email, string fullName, string role)
        {
            var user = new ApplicationUser
            {
                UserName = email,
                Email = email,
                EmailConfirmed = true,
                FullName = fullName,
                BusinessId = business.Id,
            };

            var created = await userManager.CreateAsync(user, password);
            if (!created.Succeeded)
            {
                throw new InvalidOperationException("Could not create demo user: " + string.Join("; ", created.Errors.Select(e => e.Description)));
            }

            await userManager.AddToRoleAsync(user, role);
            return user.Id;
        }
    }

    private List<Appointment> CreateAppointments(
        Business business,
        List<Professional> professionals,
        List<Service> services,
        List<Customer> customers,
        List<TimeOff> timeOff,
        IReadOnlySet<DateOnly> holidays)
    {
        var timeZone = TimeZoneInfo.FindSystemTimeZoneById(business.TimeZoneId);
        // No notice and a wide window: the seed fills past days too.
        var rules = new BookingRules(timeZone, business.BufferMinutes, business.SlotIntervalMinutes, 0, 400, business.OpensOnHolidays);
        var now = clock.GetUtcNow();
        var today = Today();
        var appointments = new List<Appointment>();

        foreach (var professional in professionals)
        {
            var offered = db.ProfessionalServices.Local
                .Where(ps => ps.ProfessionalId == professional.Id)
                .Select(ps => services.Single(s => s.Id == ps.ServiceId))
                .ToList();
            var working = db.WorkingHours.Local.Where(w => w.ProfessionalId == professional.Id)
                .Select(w => new WeeklyWindow(w.DayOfWeek, w.StartTime, w.EndTime)).ToList();
            var breaks = db.BreakTimes.Local.Where(b => b.ProfessionalId == professional.Id)
                .Select(b => new WeeklyWindow(b.DayOfWeek, b.StartTime, b.EndTime)).ToList();
            var blocks = timeOff.Where(t => t.ProfessionalId is null || t.ProfessionalId == professional.Id)
                .Select(t => new TimeRange(t.StartsAt, t.EndsAt)).ToList();
            var busy = new List<BusyAppointment>();

            for (var date = today.AddDays(-DaysBack); date <= today.AddDays(DaysAhead); date = date.AddDays(1))
            {
                var dayIsPast = date < today;
                // Future days are less full than past ones, like a real agenda.
                var targetPerDay = dayIsPast ? _random.Next(6, 12) : _random.Next(2, 8);
                var seedNow = new DateTimeOffset(date.AddDays(-1).ToDateTime(TimeOnly.MinValue), timeZone.BaseUtcOffset);

                for (var attempt = 0; attempt < targetPerDay; attempt++)
                {
                    var service = offered[_random.Next(offered.Count)];
                    var agenda = new ProfessionalAgenda(professional.Id, working, breaks, blocks, busy);
                    var slots = AvailabilityCalculator.GetSlots(date, agenda, service.DurationMinutes, rules, holidays, seedNow);
                    if (slots.Count == 0)
                    {
                        break;
                    }

                    var slot = slots[_random.Next(slots.Count)];
                    var status = PickStatus(slot.StartsAt < now);
                    var createdAt = Min(now, slot.StartsAt.AddHours(-_random.Next(2, 240)));
                    var appointment = Appointment.Create(
                        business.Id,
                        professional.Id,
                        service.Id,
                        customers[_random.Next(customers.Count)].Id,
                        slot.StartsAt,
                        service.DurationMinutes,
                        business.BufferMinutes,
                        service.PriceCop,
                        status,
                        _random.Next(10) < 7 ? AppointmentSource.Public : AppointmentSource.Panel,
                        AppointmentToken.Generate().Hash,
                        createdAt,
                        "seed");

                    appointments.Add(appointment);
                    if (status.OccupiesAgenda())
                    {
                        busy.Add(new BusyAppointment(appointment.StartsAt, appointment.BlockedUntil, status));
                    }
                }
            }
        }

        return appointments;
    }

    private AppointmentStatus PickStatus(bool isPast)
    {
        var roll = _random.Next(100);
        return isPast
            ? roll switch { < 78 => AppointmentStatus.Completed, < 88 => AppointmentStatus.NoShow, _ => AppointmentStatus.Cancelled }
            : roll switch { < 75 => AppointmentStatus.Confirmed, < 90 => AppointmentStatus.Pending, _ => AppointmentStatus.Cancelled };
    }

    private DateOnly Today()
    {
        var timeZone = TimeZoneInfo.FindSystemTimeZoneById(Business.DefaultTimeZoneId);
        return DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), timeZone).DateTime);
    }

    private static DateTimeOffset Local(DateOnly date, int hour, int minute) =>
        new(date.ToDateTime(new TimeOnly(hour, minute)), TimeSpan.FromHours(-5));

    private static DateTimeOffset Min(DateTimeOffset a, DateTimeOffset b) => a < b ? a : b;
}
