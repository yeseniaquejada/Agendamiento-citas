using System;
using Agendamiento.Infrastructure.Persistence.Sql;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace Agendamiento.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InitialCreate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "booking");

            migrationBuilder.EnsureSchema(
                name: "audit");

            migrationBuilder.EnsureSchema(
                name: "scheduling");

            migrationBuilder.EnsureSchema(
                name: "tenancy");

            migrationBuilder.EnsureSchema(
                name: "catalog");

            migrationBuilder.EnsureSchema(
                name: "auth");

            migrationBuilder.CreateTable(
                name: "Business",
                schema: "tenancy",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Name = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                    Slug = table.Column<string>(type: "varchar(80)", unicode: false, maxLength: 80, nullable: false),
                    TimeZoneId = table.Column<string>(type: "varchar(64)", unicode: false, maxLength: 64, nullable: false),
                    BufferMinutes = table.Column<short>(type: "smallint", nullable: false),
                    SlotIntervalMinutes = table.Column<short>(type: "smallint", nullable: false),
                    CancellationNoticeMinutes = table.Column<short>(type: "smallint", nullable: false),
                    MinBookingNoticeMinutes = table.Column<short>(type: "smallint", nullable: false),
                    MaxAdvanceDays = table.Column<short>(type: "smallint", nullable: false),
                    OpensOnHolidays = table.Column<bool>(type: "bit", nullable: false),
                    RequiresApproval = table.Column<bool>(type: "bit", nullable: false),
                    Phone = table.Column<string>(type: "varchar(16)", unicode: false, maxLength: 16, nullable: true),
                    Email = table.Column<string>(type: "varchar(254)", unicode: false, maxLength: 254, nullable: true),
                    IsActive = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Business", x => x.Id);
                    table.CheckConstraint("CK_Business_BufferMinutes", "[BufferMinutes] BETWEEN 0 AND 120");
                    table.CheckConstraint("CK_Business_CancellationNoticeMinutes", "[CancellationNoticeMinutes] >= 0");
                    table.CheckConstraint("CK_Business_MaxAdvanceDays", "[MaxAdvanceDays] BETWEEN 1 AND 365");
                    table.CheckConstraint("CK_Business_MinBookingNoticeMinutes", "[MinBookingNoticeMinutes] >= 0");
                    table.CheckConstraint("CK_Business_SlotIntervalMinutes", "[SlotIntervalMinutes] IN (5, 10, 15, 20, 30, 60)");
                    table.CheckConstraint("CK_Business_Slug", "LEN([Slug]) >= 3 AND [Slug] COLLATE Latin1_General_BIN2 NOT LIKE '%[^a-z0-9-]%'");
                });

            migrationBuilder.CreateTable(
                name: "Holiday",
                schema: "scheduling",
                columns: table => new
                {
                    Date = table.Column<DateOnly>(type: "date", nullable: false),
                    CountryCode = table.Column<string>(type: "char(2)", unicode: false, fixedLength: true, maxLength: 2, nullable: false),
                    Name = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Holiday", x => new { x.Date, x.CountryCode });
                });

            migrationBuilder.CreateTable(
                name: "Roles",
                schema: "auth",
                columns: table => new
                {
                    Id = table.Column<string>(type: "nvarchar(450)", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true),
                    NormalizedName = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true),
                    ConcurrencyStamp = table.Column<string>(type: "nvarchar(max)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Roles", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Customer",
                schema: "booking",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    BusinessId = table.Column<int>(type: "int", nullable: false),
                    FullName = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                    PhoneE164 = table.Column<string>(type: "varchar(16)", unicode: false, maxLength: 16, nullable: false),
                    Email = table.Column<string>(type: "nvarchar(254)", maxLength: 254, nullable: true),
                    Notes = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Customer", x => x.Id);
                    table.UniqueConstraint("UQ_Customer_BusinessId_Id", x => new { x.BusinessId, x.Id });
                    table.CheckConstraint("CK_Customer_PhoneE164", "[PhoneE164] LIKE '+[1-9]%' AND [PhoneE164] NOT LIKE '+%[^0-9]%'");
                    table.ForeignKey(
                        name: "FK_Customer_Business_BusinessId",
                        column: x => x.BusinessId,
                        principalSchema: "tenancy",
                        principalTable: "Business",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Service",
                schema: "catalog",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    BusinessId = table.Column<int>(type: "int", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false),
                    DurationMinutes = table.Column<short>(type: "smallint", nullable: false),
                    PriceCop = table.Column<decimal>(type: "decimal(12,0)", precision: 12, scale: 0, nullable: false),
                    ColorHex = table.Column<string>(type: "char(7)", unicode: false, fixedLength: true, maxLength: 7, nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Service", x => x.Id);
                    table.UniqueConstraint("UQ_Service_BusinessId_Id", x => new { x.BusinessId, x.Id });
                    table.CheckConstraint("CK_Service_ColorHex", "[ColorHex] LIKE '#[0-9A-Fa-f][0-9A-Fa-f][0-9A-Fa-f][0-9A-Fa-f][0-9A-Fa-f][0-9A-Fa-f]'");
                    table.CheckConstraint("CK_Service_DurationMinutes", "[DurationMinutes] BETWEEN 5 AND 480 AND [DurationMinutes] % 5 = 0");
                    table.CheckConstraint("CK_Service_PriceCop", "[PriceCop] >= 0");
                    table.ForeignKey(
                        name: "FK_Service_Business_BusinessId",
                        column: x => x.BusinessId,
                        principalSchema: "tenancy",
                        principalTable: "Business",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Users",
                schema: "auth",
                columns: table => new
                {
                    Id = table.Column<string>(type: "nvarchar(450)", nullable: false),
                    BusinessId = table.Column<int>(type: "int", nullable: true),
                    FullName = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                    UserName = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true),
                    NormalizedUserName = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true),
                    Email = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true),
                    NormalizedEmail = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true),
                    EmailConfirmed = table.Column<bool>(type: "bit", nullable: false),
                    PasswordHash = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    SecurityStamp = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    ConcurrencyStamp = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    PhoneNumber = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true),
                    PhoneNumberConfirmed = table.Column<bool>(type: "bit", nullable: false),
                    TwoFactorEnabled = table.Column<bool>(type: "bit", nullable: false),
                    LockoutEnd = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    LockoutEnabled = table.Column<bool>(type: "bit", nullable: false),
                    AccessFailedCount = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Users", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Users_Business_BusinessId",
                        column: x => x.BusinessId,
                        principalSchema: "tenancy",
                        principalTable: "Business",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "RoleClaims",
                schema: "auth",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    RoleId = table.Column<string>(type: "nvarchar(450)", nullable: false),
                    ClaimType = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    ClaimValue = table.Column<string>(type: "nvarchar(max)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RoleClaims", x => x.Id);
                    table.ForeignKey(
                        name: "FK_RoleClaims_Roles_RoleId",
                        column: x => x.RoleId,
                        principalSchema: "auth",
                        principalTable: "Roles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "Professional",
                schema: "catalog",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    BusinessId = table.Column<int>(type: "int", nullable: false),
                    UserId = table.Column<string>(type: "nvarchar(450)", nullable: true),
                    DisplayName = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false),
                    ColorHex = table.Column<string>(type: "char(7)", unicode: false, fixedLength: true, maxLength: 7, nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Professional", x => x.Id);
                    table.UniqueConstraint("UQ_Professional_BusinessId_Id", x => new { x.BusinessId, x.Id });
                    table.CheckConstraint("CK_Professional_ColorHex", "[ColorHex] LIKE '#[0-9A-Fa-f][0-9A-Fa-f][0-9A-Fa-f][0-9A-Fa-f][0-9A-Fa-f][0-9A-Fa-f]'");
                    table.ForeignKey(
                        name: "FK_Professional_Business_BusinessId",
                        column: x => x.BusinessId,
                        principalSchema: "tenancy",
                        principalTable: "Business",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Professional_Users_UserId",
                        column: x => x.UserId,
                        principalSchema: "auth",
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "UserClaims",
                schema: "auth",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    UserId = table.Column<string>(type: "nvarchar(450)", nullable: false),
                    ClaimType = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    ClaimValue = table.Column<string>(type: "nvarchar(max)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_UserClaims", x => x.Id);
                    table.ForeignKey(
                        name: "FK_UserClaims_Users_UserId",
                        column: x => x.UserId,
                        principalSchema: "auth",
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "UserLogins",
                schema: "auth",
                columns: table => new
                {
                    LoginProvider = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: false),
                    ProviderKey = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: false),
                    ProviderDisplayName = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    UserId = table.Column<string>(type: "nvarchar(450)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_UserLogins", x => new { x.LoginProvider, x.ProviderKey });
                    table.ForeignKey(
                        name: "FK_UserLogins_Users_UserId",
                        column: x => x.UserId,
                        principalSchema: "auth",
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "UserPasskeys",
                schema: "auth",
                columns: table => new
                {
                    CredentialId = table.Column<byte[]>(type: "varbinary(1024)", maxLength: 1024, nullable: false),
                    UserId = table.Column<string>(type: "nvarchar(450)", nullable: false),
                    Data = table.Column<string>(type: "nvarchar(max)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_UserPasskeys", x => x.CredentialId);
                    table.ForeignKey(
                        name: "FK_UserPasskeys_Users_UserId",
                        column: x => x.UserId,
                        principalSchema: "auth",
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "UserRoles",
                schema: "auth",
                columns: table => new
                {
                    UserId = table.Column<string>(type: "nvarchar(450)", nullable: false),
                    RoleId = table.Column<string>(type: "nvarchar(450)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_UserRoles", x => new { x.UserId, x.RoleId });
                    table.ForeignKey(
                        name: "FK_UserRoles_Roles_RoleId",
                        column: x => x.RoleId,
                        principalSchema: "auth",
                        principalTable: "Roles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_UserRoles_Users_UserId",
                        column: x => x.UserId,
                        principalSchema: "auth",
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "UserTokens",
                schema: "auth",
                columns: table => new
                {
                    UserId = table.Column<string>(type: "nvarchar(450)", nullable: false),
                    LoginProvider = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: false),
                    Name = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: false),
                    Value = table.Column<string>(type: "nvarchar(max)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_UserTokens", x => new { x.UserId, x.LoginProvider, x.Name });
                    table.ForeignKey(
                        name: "FK_UserTokens_Users_UserId",
                        column: x => x.UserId,
                        principalSchema: "auth",
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "Appointment",
                schema: "booking",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    BusinessId = table.Column<int>(type: "int", nullable: false),
                    ProfessionalId = table.Column<int>(type: "int", nullable: false),
                    ServiceId = table.Column<int>(type: "int", nullable: false),
                    CustomerId = table.Column<int>(type: "int", nullable: false),
                    StartsAt = table.Column<DateTimeOffset>(type: "datetimeoffset(0)", precision: 0, nullable: false),
                    EndsAt = table.Column<DateTimeOffset>(type: "datetimeoffset(0)", precision: 0, nullable: false),
                    BlockedUntil = table.Column<DateTimeOffset>(type: "datetimeoffset(0)", precision: 0, nullable: false),
                    Status = table.Column<byte>(type: "tinyint", nullable: false),
                    Source = table.Column<byte>(type: "tinyint", nullable: false),
                    PriceCop = table.Column<decimal>(type: "decimal(12,0)", precision: 12, scale: 0, nullable: false),
                    TokenHash = table.Column<byte[]>(type: "binary(32)", fixedLength: true, maxLength: 32, nullable: false),
                    LocalDate = table.Column<DateOnly>(type: "date", nullable: false, computedColumnSql: "CONVERT(date, [StartsAt])", stored: true),
                    LocalHour = table.Column<byte>(type: "tinyint", nullable: false, computedColumnSql: "CONVERT(tinyint, DATEPART(HOUR, [StartsAt]))", stored: true),
                    ReminderSentAt = table.Column<DateTimeOffset>(type: "datetimeoffset(3)", precision: 3, nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset(3)", precision: 3, nullable: false),
                    CreatedBy = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset(3)", precision: 3, nullable: true),
                    UpdatedBy = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true),
                    CancelledAt = table.Column<DateTimeOffset>(type: "datetimeoffset(3)", precision: 3, nullable: true),
                    CancelledBy = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Appointment", x => x.Id);
                    table.CheckConstraint("CK_Appointment_BlockedUntil", "[BlockedUntil] >= [EndsAt]");
                    table.CheckConstraint("CK_Appointment_CancelledAt", "[Status] <> 3 OR [CancelledAt] IS NOT NULL");
                    table.CheckConstraint("CK_Appointment_EndsAfterStart", "[EndsAt] > [StartsAt]");
                    table.CheckConstraint("CK_Appointment_MaxBlockedMinutes", "DATEDIFF(MINUTE, [StartsAt], [BlockedUntil]) <= 720");
                    table.CheckConstraint("CK_Appointment_PriceCop", "[PriceCop] >= 0");
                    table.CheckConstraint("CK_Appointment_Source", "[Source] BETWEEN 0 AND 1");
                    table.CheckConstraint("CK_Appointment_Status", "[Status] BETWEEN 0 AND 4");
                    table.CheckConstraint("CK_Appointment_TokenHash", "DATALENGTH([TokenHash]) = 32");
                    table.ForeignKey(
                        name: "FK_Appointment_Customer_BusinessId_CustomerId",
                        columns: x => new { x.BusinessId, x.CustomerId },
                        principalSchema: "booking",
                        principalTable: "Customer",
                        principalColumns: new[] { "BusinessId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Appointment_Professional_BusinessId_ProfessionalId",
                        columns: x => new { x.BusinessId, x.ProfessionalId },
                        principalSchema: "catalog",
                        principalTable: "Professional",
                        principalColumns: new[] { "BusinessId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Appointment_Service_BusinessId_ServiceId",
                        columns: x => new { x.BusinessId, x.ServiceId },
                        principalSchema: "catalog",
                        principalTable: "Service",
                        principalColumns: new[] { "BusinessId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "BreakTime",
                schema: "scheduling",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    BusinessId = table.Column<int>(type: "int", nullable: false),
                    ProfessionalId = table.Column<int>(type: "int", nullable: false),
                    DayOfWeek = table.Column<byte>(type: "tinyint", nullable: false),
                    StartTime = table.Column<TimeOnly>(type: "time(0)", nullable: false),
                    EndTime = table.Column<TimeOnly>(type: "time(0)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BreakTime", x => x.Id);
                    table.CheckConstraint("CK_BreakTime_DayOfWeek", "[DayOfWeek] BETWEEN 0 AND 6");
                    table.CheckConstraint("CK_BreakTime_Range", "[EndTime] > [StartTime]");
                    table.ForeignKey(
                        name: "FK_BreakTime_Professional_BusinessId_ProfessionalId",
                        columns: x => new { x.BusinessId, x.ProfessionalId },
                        principalSchema: "catalog",
                        principalTable: "Professional",
                        principalColumns: new[] { "BusinessId", "Id" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "ProfessionalService",
                schema: "catalog",
                columns: table => new
                {
                    BusinessId = table.Column<int>(type: "int", nullable: false),
                    ProfessionalId = table.Column<int>(type: "int", nullable: false),
                    ServiceId = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ProfessionalService", x => new { x.BusinessId, x.ProfessionalId, x.ServiceId });
                    table.ForeignKey(
                        name: "FK_ProfessionalService_Professional_BusinessId_ProfessionalId",
                        columns: x => new { x.BusinessId, x.ProfessionalId },
                        principalSchema: "catalog",
                        principalTable: "Professional",
                        principalColumns: new[] { "BusinessId", "Id" },
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_ProfessionalService_Service_BusinessId_ServiceId",
                        columns: x => new { x.BusinessId, x.ServiceId },
                        principalSchema: "catalog",
                        principalTable: "Service",
                        principalColumns: new[] { "BusinessId", "Id" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "TimeOff",
                schema: "scheduling",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    BusinessId = table.Column<int>(type: "int", nullable: false),
                    ProfessionalId = table.Column<int>(type: "int", nullable: true),
                    StartsAt = table.Column<DateTimeOffset>(type: "datetimeoffset(0)", precision: 0, nullable: false),
                    EndsAt = table.Column<DateTimeOffset>(type: "datetimeoffset(0)", precision: 0, nullable: false),
                    Reason = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TimeOff", x => x.Id);
                    table.CheckConstraint("CK_TimeOff_Range", "[EndsAt] > [StartsAt]");
                    table.ForeignKey(
                        name: "FK_TimeOff_Business_BusinessId",
                        column: x => x.BusinessId,
                        principalSchema: "tenancy",
                        principalTable: "Business",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_TimeOff_Professional_BusinessId_ProfessionalId",
                        columns: x => new { x.BusinessId, x.ProfessionalId },
                        principalSchema: "catalog",
                        principalTable: "Professional",
                        principalColumns: new[] { "BusinessId", "Id" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "WorkingHours",
                schema: "scheduling",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    BusinessId = table.Column<int>(type: "int", nullable: false),
                    ProfessionalId = table.Column<int>(type: "int", nullable: false),
                    DayOfWeek = table.Column<byte>(type: "tinyint", nullable: false),
                    StartTime = table.Column<TimeOnly>(type: "time(0)", nullable: false),
                    EndTime = table.Column<TimeOnly>(type: "time(0)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WorkingHours", x => x.Id);
                    table.CheckConstraint("CK_WorkingHours_DayOfWeek", "[DayOfWeek] BETWEEN 0 AND 6");
                    table.CheckConstraint("CK_WorkingHours_Range", "[EndTime] > [StartTime]");
                    table.ForeignKey(
                        name: "FK_WorkingHours_Professional_BusinessId_ProfessionalId",
                        columns: x => new { x.BusinessId, x.ProfessionalId },
                        principalSchema: "catalog",
                        principalTable: "Professional",
                        principalColumns: new[] { "BusinessId", "Id" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "AppointmentAudit",
                schema: "audit",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    AppointmentId = table.Column<long>(type: "bigint", nullable: false),
                    BusinessId = table.Column<int>(type: "int", nullable: false),
                    Action = table.Column<byte>(type: "tinyint", nullable: false),
                    ActorType = table.Column<byte>(type: "tinyint", nullable: false),
                    ActorUserId = table.Column<string>(type: "nvarchar(450)", nullable: true),
                    Changes = table.Column<string>(type: "nvarchar(4000)", maxLength: 4000, nullable: false),
                    ChangedAt = table.Column<DateTimeOffset>(type: "datetimeoffset(3)", precision: 3, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AppointmentAudit", x => x.Id);
                    table.CheckConstraint("CK_AppointmentAudit_Action", "[Action] BETWEEN 0 AND 3");
                    table.CheckConstraint("CK_AppointmentAudit_ActorType", "[ActorType] BETWEEN 0 AND 2");
                    table.CheckConstraint("CK_AppointmentAudit_Changes", "ISJSON([Changes]) = 1");
                    table.ForeignKey(
                        name: "FK_AppointmentAudit_Appointment_AppointmentId",
                        column: x => x.AppointmentId,
                        principalSchema: "booking",
                        principalTable: "Appointment",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_AppointmentAudit_Business_BusinessId",
                        column: x => x.BusinessId,
                        principalSchema: "tenancy",
                        principalTable: "Business",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_AppointmentAudit_Users_ActorUserId",
                        column: x => x.ActorUserId,
                        principalSchema: "auth",
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "NotificationLog",
                schema: "booking",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    AppointmentId = table.Column<long>(type: "bigint", nullable: false),
                    BusinessId = table.Column<int>(type: "int", nullable: false),
                    Type = table.Column<byte>(type: "tinyint", nullable: false),
                    Channel = table.Column<byte>(type: "tinyint", nullable: false),
                    Status = table.Column<byte>(type: "tinyint", nullable: false),
                    Attempts = table.Column<short>(type: "smallint", nullable: false),
                    SentAt = table.Column<DateTimeOffset>(type: "datetimeoffset(3)", precision: 3, nullable: true),
                    Error = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_NotificationLog", x => x.Id);
                    table.CheckConstraint("CK_NotificationLog_Attempts", "[Attempts] >= 0");
                    table.CheckConstraint("CK_NotificationLog_Status", "[Status] BETWEEN 0 AND 2");
                    table.CheckConstraint("CK_NotificationLog_Type", "[Type] BETWEEN 0 AND 2");
                    table.ForeignKey(
                        name: "FK_NotificationLog_Appointment_AppointmentId",
                        column: x => x.AppointmentId,
                        principalSchema: "booking",
                        principalTable: "Appointment",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_NotificationLog_Business_BusinessId",
                        column: x => x.BusinessId,
                        principalSchema: "tenancy",
                        principalTable: "Business",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.InsertData(
                schema: "scheduling",
                table: "Holiday",
                columns: new[] { "CountryCode", "Date", "Name" },
                values: new object[,]
                {
                    { "CO", new DateOnly(2025, 1, 1), "Año Nuevo" },
                    { "CO", new DateOnly(2025, 1, 6), "Día de los Reyes Magos" },
                    { "CO", new DateOnly(2025, 3, 24), "Día de San José" },
                    { "CO", new DateOnly(2025, 4, 17), "Jueves Santo" },
                    { "CO", new DateOnly(2025, 4, 18), "Viernes Santo" },
                    { "CO", new DateOnly(2025, 5, 1), "Día del Trabajo" },
                    { "CO", new DateOnly(2025, 6, 2), "Ascensión del Señor" },
                    { "CO", new DateOnly(2025, 6, 23), "Corpus Christi" },
                    { "CO", new DateOnly(2025, 6, 30), "Sagrado Corazón de Jesús / San Pedro y San Pablo" },
                    { "CO", new DateOnly(2025, 7, 20), "Día de la Independencia" },
                    { "CO", new DateOnly(2025, 8, 7), "Batalla de Boyacá" },
                    { "CO", new DateOnly(2025, 8, 18), "La Asunción de la Virgen" },
                    { "CO", new DateOnly(2025, 10, 13), "Día de la Raza" },
                    { "CO", new DateOnly(2025, 11, 3), "Día de Todos los Santos" },
                    { "CO", new DateOnly(2025, 11, 17), "Independencia de Cartagena" },
                    { "CO", new DateOnly(2025, 12, 8), "Día de la Inmaculada Concepción" },
                    { "CO", new DateOnly(2025, 12, 25), "Navidad" },
                    { "CO", new DateOnly(2026, 1, 1), "Año Nuevo" },
                    { "CO", new DateOnly(2026, 1, 12), "Día de los Reyes Magos" },
                    { "CO", new DateOnly(2026, 3, 23), "Día de San José" },
                    { "CO", new DateOnly(2026, 4, 2), "Jueves Santo" },
                    { "CO", new DateOnly(2026, 4, 3), "Viernes Santo" },
                    { "CO", new DateOnly(2026, 5, 1), "Día del Trabajo" },
                    { "CO", new DateOnly(2026, 5, 18), "Ascensión del Señor" },
                    { "CO", new DateOnly(2026, 6, 8), "Corpus Christi" },
                    { "CO", new DateOnly(2026, 6, 15), "Sagrado Corazón de Jesús" },
                    { "CO", new DateOnly(2026, 6, 29), "San Pedro y San Pablo" },
                    { "CO", new DateOnly(2026, 7, 20), "Día de la Independencia" },
                    { "CO", new DateOnly(2026, 8, 7), "Batalla de Boyacá" },
                    { "CO", new DateOnly(2026, 8, 17), "La Asunción de la Virgen" },
                    { "CO", new DateOnly(2026, 10, 12), "Día de la Raza" },
                    { "CO", new DateOnly(2026, 11, 2), "Día de Todos los Santos" },
                    { "CO", new DateOnly(2026, 11, 16), "Independencia de Cartagena" },
                    { "CO", new DateOnly(2026, 12, 8), "Día de la Inmaculada Concepción" },
                    { "CO", new DateOnly(2026, 12, 25), "Navidad" },
                    { "CO", new DateOnly(2027, 1, 1), "Año Nuevo" },
                    { "CO", new DateOnly(2027, 1, 11), "Día de los Reyes Magos" },
                    { "CO", new DateOnly(2027, 3, 22), "Día de San José" },
                    { "CO", new DateOnly(2027, 3, 25), "Jueves Santo" },
                    { "CO", new DateOnly(2027, 3, 26), "Viernes Santo" },
                    { "CO", new DateOnly(2027, 5, 1), "Día del Trabajo" },
                    { "CO", new DateOnly(2027, 5, 10), "Ascensión del Señor" },
                    { "CO", new DateOnly(2027, 5, 31), "Corpus Christi" },
                    { "CO", new DateOnly(2027, 6, 7), "Sagrado Corazón de Jesús" },
                    { "CO", new DateOnly(2027, 7, 5), "San Pedro y San Pablo" },
                    { "CO", new DateOnly(2027, 7, 20), "Día de la Independencia" },
                    { "CO", new DateOnly(2027, 8, 7), "Batalla de Boyacá" },
                    { "CO", new DateOnly(2027, 8, 16), "La Asunción de la Virgen" },
                    { "CO", new DateOnly(2027, 10, 18), "Día de la Raza" },
                    { "CO", new DateOnly(2027, 11, 1), "Día de Todos los Santos" },
                    { "CO", new DateOnly(2027, 11, 15), "Independencia de Cartagena" },
                    { "CO", new DateOnly(2027, 12, 8), "Día de la Inmaculada Concepción" },
                    { "CO", new DateOnly(2027, 12, 25), "Navidad" },
                    { "CO", new DateOnly(2028, 1, 1), "Año Nuevo" },
                    { "CO", new DateOnly(2028, 1, 10), "Día de los Reyes Magos" },
                    { "CO", new DateOnly(2028, 3, 20), "Día de San José" },
                    { "CO", new DateOnly(2028, 4, 13), "Jueves Santo" },
                    { "CO", new DateOnly(2028, 4, 14), "Viernes Santo" },
                    { "CO", new DateOnly(2028, 5, 1), "Día del Trabajo" },
                    { "CO", new DateOnly(2028, 5, 29), "Ascensión del Señor" },
                    { "CO", new DateOnly(2028, 6, 19), "Corpus Christi" },
                    { "CO", new DateOnly(2028, 6, 26), "Sagrado Corazón de Jesús" },
                    { "CO", new DateOnly(2028, 7, 3), "San Pedro y San Pablo" },
                    { "CO", new DateOnly(2028, 7, 20), "Día de la Independencia" },
                    { "CO", new DateOnly(2028, 8, 7), "Batalla de Boyacá" },
                    { "CO", new DateOnly(2028, 8, 21), "La Asunción de la Virgen" },
                    { "CO", new DateOnly(2028, 10, 16), "Día de la Raza" },
                    { "CO", new DateOnly(2028, 11, 6), "Día de Todos los Santos" },
                    { "CO", new DateOnly(2028, 11, 13), "Independencia de Cartagena" },
                    { "CO", new DateOnly(2028, 12, 8), "Día de la Inmaculada Concepción" },
                    { "CO", new DateOnly(2028, 12, 25), "Navidad" },
                    { "CO", new DateOnly(2029, 1, 1), "Año Nuevo" },
                    { "CO", new DateOnly(2029, 1, 8), "Día de los Reyes Magos" },
                    { "CO", new DateOnly(2029, 3, 19), "Día de San José" },
                    { "CO", new DateOnly(2029, 3, 29), "Jueves Santo" },
                    { "CO", new DateOnly(2029, 3, 30), "Viernes Santo" },
                    { "CO", new DateOnly(2029, 5, 1), "Día del Trabajo" },
                    { "CO", new DateOnly(2029, 5, 14), "Ascensión del Señor" },
                    { "CO", new DateOnly(2029, 6, 4), "Corpus Christi" },
                    { "CO", new DateOnly(2029, 6, 11), "Sagrado Corazón de Jesús" },
                    { "CO", new DateOnly(2029, 7, 2), "San Pedro y San Pablo" },
                    { "CO", new DateOnly(2029, 7, 20), "Día de la Independencia" },
                    { "CO", new DateOnly(2029, 8, 7), "Batalla de Boyacá" },
                    { "CO", new DateOnly(2029, 8, 20), "La Asunción de la Virgen" },
                    { "CO", new DateOnly(2029, 10, 15), "Día de la Raza" },
                    { "CO", new DateOnly(2029, 11, 5), "Día de Todos los Santos" },
                    { "CO", new DateOnly(2029, 11, 12), "Independencia de Cartagena" },
                    { "CO", new DateOnly(2029, 12, 8), "Día de la Inmaculada Concepción" },
                    { "CO", new DateOnly(2029, 12, 25), "Navidad" },
                    { "CO", new DateOnly(2030, 1, 1), "Año Nuevo" },
                    { "CO", new DateOnly(2030, 1, 7), "Día de los Reyes Magos" },
                    { "CO", new DateOnly(2030, 3, 25), "Día de San José" },
                    { "CO", new DateOnly(2030, 4, 18), "Jueves Santo" },
                    { "CO", new DateOnly(2030, 4, 19), "Viernes Santo" },
                    { "CO", new DateOnly(2030, 5, 1), "Día del Trabajo" },
                    { "CO", new DateOnly(2030, 6, 3), "Ascensión del Señor" },
                    { "CO", new DateOnly(2030, 6, 24), "Corpus Christi" },
                    { "CO", new DateOnly(2030, 7, 1), "Sagrado Corazón de Jesús / San Pedro y San Pablo" },
                    { "CO", new DateOnly(2030, 7, 20), "Día de la Independencia" },
                    { "CO", new DateOnly(2030, 8, 7), "Batalla de Boyacá" },
                    { "CO", new DateOnly(2030, 8, 19), "La Asunción de la Virgen" },
                    { "CO", new DateOnly(2030, 10, 14), "Día de la Raza" },
                    { "CO", new DateOnly(2030, 11, 4), "Día de Todos los Santos" },
                    { "CO", new DateOnly(2030, 11, 11), "Independencia de Cartagena" },
                    { "CO", new DateOnly(2030, 12, 8), "Día de la Inmaculada Concepción" },
                    { "CO", new DateOnly(2030, 12, 25), "Navidad" }
                });

            migrationBuilder.InsertData(
                schema: "auth",
                table: "Roles",
                columns: new[] { "Id", "ConcurrencyStamp", "Name", "NormalizedName" },
                values: new object[,]
                {
                    { "6c1a3f5e-8f8a-4d0b-9a55-2f0c8f2b1a01", "b1c3c2f4-0001-4c7e-9d1e-6a1f00000001", "Admin", "ADMIN" },
                    { "6c1a3f5e-8f8a-4d0b-9a55-2f0c8f2b1a02", "b1c3c2f4-0002-4c7e-9d1e-6a1f00000002", "Professional", "PROFESSIONAL" }
                });

            migrationBuilder.CreateIndex(
                name: "IX_Appointment_BusinessId_CustomerId_StartsAt",
                schema: "booking",
                table: "Appointment",
                columns: new[] { "BusinessId", "CustomerId", "StartsAt" },
                descending: new[] { false, false, true });

            migrationBuilder.CreateIndex(
                name: "IX_Appointment_BusinessId_LocalDate",
                schema: "booking",
                table: "Appointment",
                columns: new[] { "BusinessId", "LocalDate" })
                .Annotation("SqlServer:Include", new[] { "Status", "ServiceId", "ProfessionalId", "PriceCop", "LocalHour" });

            migrationBuilder.CreateIndex(
                name: "IX_Appointment_BusinessId_ProfessionalId_StartsAt",
                schema: "booking",
                table: "Appointment",
                columns: new[] { "BusinessId", "ProfessionalId", "StartsAt" })
                .Annotation("SqlServer:Include", new[] { "BlockedUntil", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_Appointment_BusinessId_ServiceId",
                schema: "booking",
                table: "Appointment",
                columns: new[] { "BusinessId", "ServiceId" });

            migrationBuilder.CreateIndex(
                name: "IX_Appointment_PendingReminder",
                schema: "booking",
                table: "Appointment",
                column: "StartsAt",
                filter: "[ReminderSentAt] IS NULL AND [Status] IN (0, 1)")
                .Annotation("SqlServer:Include", new[] { "BusinessId", "ProfessionalId", "CustomerId" });

            migrationBuilder.CreateIndex(
                name: "UX_Appointment_TokenHash",
                schema: "booking",
                table: "Appointment",
                column: "TokenHash",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_AppointmentAudit_ActorUserId",
                schema: "audit",
                table: "AppointmentAudit",
                column: "ActorUserId");

            migrationBuilder.CreateIndex(
                name: "IX_AppointmentAudit_AppointmentId_ChangedAt",
                schema: "audit",
                table: "AppointmentAudit",
                columns: new[] { "AppointmentId", "ChangedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_AppointmentAudit_BusinessId",
                schema: "audit",
                table: "AppointmentAudit",
                column: "BusinessId");

            migrationBuilder.CreateIndex(
                name: "IX_BreakTime_BusinessId_ProfessionalId",
                schema: "scheduling",
                table: "BreakTime",
                columns: new[] { "BusinessId", "ProfessionalId" });

            migrationBuilder.CreateIndex(
                name: "UX_Business_Slug",
                schema: "tenancy",
                table: "Business",
                column: "Slug",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "UX_Customer_BusinessId_PhoneE164",
                schema: "booking",
                table: "Customer",
                columns: new[] { "BusinessId", "PhoneE164" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_NotificationLog_AppointmentId_Type",
                schema: "booking",
                table: "NotificationLog",
                columns: new[] { "AppointmentId", "Type" });

            migrationBuilder.CreateIndex(
                name: "IX_NotificationLog_BusinessId",
                schema: "booking",
                table: "NotificationLog",
                column: "BusinessId");

            migrationBuilder.CreateIndex(
                name: "UX_Professional_UserId",
                schema: "catalog",
                table: "Professional",
                column: "UserId",
                unique: true,
                filter: "[UserId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_ProfessionalService_BusinessId_ServiceId",
                schema: "catalog",
                table: "ProfessionalService",
                columns: new[] { "BusinessId", "ServiceId" });

            migrationBuilder.CreateIndex(
                name: "IX_RoleClaims_RoleId",
                schema: "auth",
                table: "RoleClaims",
                column: "RoleId");

            migrationBuilder.CreateIndex(
                name: "RoleNameIndex",
                schema: "auth",
                table: "Roles",
                column: "NormalizedName",
                unique: true,
                filter: "[NormalizedName] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "UX_Service_BusinessId_Name",
                schema: "catalog",
                table: "Service",
                columns: new[] { "BusinessId", "Name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_TimeOff_BusinessId_ProfessionalId_StartsAt",
                schema: "scheduling",
                table: "TimeOff",
                columns: new[] { "BusinessId", "ProfessionalId", "StartsAt" })
                .Annotation("SqlServer:Include", new[] { "EndsAt" });

            migrationBuilder.CreateIndex(
                name: "IX_UserClaims_UserId",
                schema: "auth",
                table: "UserClaims",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_UserLogins_UserId",
                schema: "auth",
                table: "UserLogins",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_UserPasskeys_UserId",
                schema: "auth",
                table: "UserPasskeys",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_UserRoles_RoleId",
                schema: "auth",
                table: "UserRoles",
                column: "RoleId");

            migrationBuilder.CreateIndex(
                name: "EmailIndex",
                schema: "auth",
                table: "Users",
                column: "NormalizedEmail");

            migrationBuilder.CreateIndex(
                name: "IX_Users_BusinessId",
                schema: "auth",
                table: "Users",
                column: "BusinessId");

            migrationBuilder.CreateIndex(
                name: "UserNameIndex",
                schema: "auth",
                table: "Users",
                column: "NormalizedUserName",
                unique: true,
                filter: "[NormalizedUserName] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_WorkingHours_BusinessId_ProfessionalId",
                schema: "scheduling",
                table: "WorkingHours",
                columns: new[] { "BusinessId", "ProfessionalId" });

            // Yesenia Quejada Rojas - Claude — 02/12/2026: hand-written SQL objects (SPs with range locks,
            // reporting schema and the application role) are versioned in SqlScripts and applied here.
            migrationBuilder.Sql(SqlScripts.CreateReportingSchema);
            migrationBuilder.Sql(SqlScripts.CreateAppointmentProcedure);
            migrationBuilder.Sql(SqlScripts.RescheduleAppointmentProcedure);
            migrationBuilder.Sql(SqlScripts.CreateAppRole);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(SqlScripts.DropAppRole);
            migrationBuilder.Sql(SqlScripts.DropProcedures);
            migrationBuilder.Sql(SqlScripts.DropReportingSchema);

            migrationBuilder.DropTable(
                name: "AppointmentAudit",
                schema: "audit");

            migrationBuilder.DropTable(
                name: "BreakTime",
                schema: "scheduling");

            migrationBuilder.DropTable(
                name: "Holiday",
                schema: "scheduling");

            migrationBuilder.DropTable(
                name: "NotificationLog",
                schema: "booking");

            migrationBuilder.DropTable(
                name: "ProfessionalService",
                schema: "catalog");

            migrationBuilder.DropTable(
                name: "RoleClaims",
                schema: "auth");

            migrationBuilder.DropTable(
                name: "TimeOff",
                schema: "scheduling");

            migrationBuilder.DropTable(
                name: "UserClaims",
                schema: "auth");

            migrationBuilder.DropTable(
                name: "UserLogins",
                schema: "auth");

            migrationBuilder.DropTable(
                name: "UserPasskeys",
                schema: "auth");

            migrationBuilder.DropTable(
                name: "UserRoles",
                schema: "auth");

            migrationBuilder.DropTable(
                name: "UserTokens",
                schema: "auth");

            migrationBuilder.DropTable(
                name: "WorkingHours",
                schema: "scheduling");

            migrationBuilder.DropTable(
                name: "Appointment",
                schema: "booking");

            migrationBuilder.DropTable(
                name: "Roles",
                schema: "auth");

            migrationBuilder.DropTable(
                name: "Customer",
                schema: "booking");

            migrationBuilder.DropTable(
                name: "Professional",
                schema: "catalog");

            migrationBuilder.DropTable(
                name: "Service",
                schema: "catalog");

            migrationBuilder.DropTable(
                name: "Users",
                schema: "auth");

            migrationBuilder.DropTable(
                name: "Business",
                schema: "tenancy");
        }
    }
}
