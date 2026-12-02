namespace Agendamiento.Infrastructure.Persistence.Sql;

/// <summary>
/// Hand-written SQL objects applied by the migrations. They live in C# so they are versioned,
/// reviewed and compiled together with the model that they depend on.
/// </summary>
internal static class SqlScripts
{
    public const string CreateReportingSchema = """
        IF SCHEMA_ID(N'reporting') IS NULL EXEC (N'CREATE SCHEMA reporting');
        """;

    /// <summary>
    /// Database role for the application login: CRUD on the data schemas and EXECUTE on the booking procedures.
    /// Deployment adds the real login with: ALTER ROLE agendamiento_app ADD MEMBER [login].
    /// </summary>
    public const string CreateAppRole = """
        IF DATABASE_PRINCIPAL_ID(N'agendamiento_app') IS NULL CREATE ROLE agendamiento_app;
        GRANT SELECT, INSERT, UPDATE, DELETE ON SCHEMA::tenancy    TO agendamiento_app;
        GRANT SELECT, INSERT, UPDATE, DELETE ON SCHEMA::catalog    TO agendamiento_app;
        GRANT SELECT, INSERT, UPDATE, DELETE ON SCHEMA::scheduling TO agendamiento_app;
        GRANT SELECT, INSERT, UPDATE, DELETE ON SCHEMA::booking    TO agendamiento_app;
        GRANT SELECT, INSERT, UPDATE, DELETE ON SCHEMA::auth       TO agendamiento_app;
        GRANT SELECT, INSERT                 ON SCHEMA::audit      TO agendamiento_app;
        GRANT SELECT                         ON SCHEMA::reporting  TO agendamiento_app;
        GRANT EXECUTE                        ON SCHEMA::booking    TO agendamiento_app;
        """;

    public const string DropAppRole = """
        IF DATABASE_PRINCIPAL_ID(N'agendamiento_app') IS NOT NULL DROP ROLE agendamiento_app;
        """;

    /// <summary>
    /// Creates an appointment without ever allowing two active appointments of the same professional to overlap.
    /// See docs/concurrencia.md for why UPDLOCK + HOLDLOCK on the (BusinessId, ProfessionalId, StartsAt) index is enough.
    /// Errors: 50001 slot taken, 50002 professional unavailable, 50003 service not offered,
    /// 50004 service unavailable, 50005 business unavailable.
    /// </summary>
    public const string CreateAppointmentProcedure = """
        CREATE OR ALTER PROCEDURE booking.usp_CreateAppointment
            @BusinessId        int,
            @ProfessionalId    int,
            @ServiceId         int,
            @StartsAt          datetimeoffset(0),
            @CustomerFullName  nvarchar(120),
            @CustomerPhoneE164 varchar(16),
            @CustomerEmail     nvarchar(254) = NULL,
            @Source            tinyint,
            @TokenHash         binary(32),
            @ActorType         tinyint,
            @ActorUserId       nvarchar(450) = NULL,
            @CreatedBy         nvarchar(256) = NULL,
            @AppointmentId     bigint OUTPUT
        AS
        BEGIN
            SET NOCOUNT ON;
            SET XACT_ABORT ON;

            DECLARE @Now              datetimeoffset(3) = SYSDATETIMEOFFSET();
            DECLARE @BufferMinutes    smallint;
            DECLARE @RequiresApproval bit;
            DECLARE @DurationMinutes  smallint;
            DECLARE @PriceCop         decimal(12, 0);
            DECLARE @CustomerId       int;

            BEGIN TRY
                BEGIN TRANSACTION;

                -- Business, professional and service must exist, be active and belong to the same business.
                SELECT @BufferMinutes = b.BufferMinutes, @RequiresApproval = b.RequiresApproval
                FROM tenancy.Business AS b
                WHERE b.Id = @BusinessId AND b.IsActive = 1;

                IF @BufferMinutes IS NULL
                    THROW 50005, N'El negocio no está recibiendo reservas.', 1;

                IF NOT EXISTS (SELECT 1 FROM catalog.Professional AS p
                               WHERE p.BusinessId = @BusinessId AND p.Id = @ProfessionalId AND p.IsActive = 1)
                    THROW 50002, N'El profesional no está disponible.', 1;

                SELECT @DurationMinutes = s.DurationMinutes, @PriceCop = s.PriceCop
                FROM catalog.Service AS s
                WHERE s.BusinessId = @BusinessId AND s.Id = @ServiceId AND s.IsActive = 1;

                IF @DurationMinutes IS NULL
                    THROW 50004, N'El servicio no está disponible.', 1;

                IF NOT EXISTS (SELECT 1 FROM catalog.ProfessionalService AS ps
                               WHERE ps.BusinessId = @BusinessId AND ps.ProfessionalId = @ProfessionalId AND ps.ServiceId = @ServiceId)
                    THROW 50003, N'El profesional no presta ese servicio.', 1;

                -- Duration, buffer and price are frozen now, from the catalog, never from the caller.
                DECLARE @EndsAt       datetimeoffset(0) = DATEADD(MINUTE, @DurationMinutes, @StartsAt);
                DECLARE @BlockedUntil datetimeoffset(0) = DATEADD(MINUTE, @BufferMinutes, @EndsAt);

                -- Yesenia Quejada Rojas - Claude — 02/12/2026: overlap check under key-range locks, the only safe way without exclusion constraints.
                -- Overlap check under range locks.
                -- HOLDLOCK: serializable for this read, locks the scanned key range including the gaps, until COMMIT.
                -- UPDLOCK:  U locks are incompatible with each other, so a second booking waits here instead of deadlocking later.
                -- INDEX:    keeps the locks on this professional's range of the overlap index (never a table scan).
                -- The lower bound is safe because CK_Appointment_MaxBlockedMinutes caps StartsAt..BlockedUntil at 720 minutes.
                IF EXISTS (
                    SELECT 1
                    FROM booking.Appointment AS a WITH (UPDLOCK, HOLDLOCK, INDEX (IX_Appointment_BusinessId_ProfessionalId_StartsAt))
                    WHERE a.BusinessId     = @BusinessId
                      AND a.ProfessionalId = @ProfessionalId
                      AND a.StartsAt      >= DATEADD(MINUTE, -720, @StartsAt)
                      AND a.StartsAt       < @BlockedUntil
                      AND a.BlockedUntil   > @StartsAt
                      AND a.Status IN (0, 1))
                    THROW 50001, N'El horario ya no está disponible.', 1;

                -- Find or create the customer by phone (unique per business).
                SELECT @CustomerId = c.Id
                FROM booking.Customer AS c WITH (UPDLOCK, HOLDLOCK)
                WHERE c.BusinessId = @BusinessId AND c.PhoneE164 = @CustomerPhoneE164;

                IF @CustomerId IS NULL
                BEGIN
                    INSERT booking.Customer (BusinessId, FullName, PhoneE164, Email)
                    VALUES (@BusinessId, @CustomerFullName, @CustomerPhoneE164, @CustomerEmail);

                    SET @CustomerId = CONVERT(int, SCOPE_IDENTITY());
                END
                ELSE IF @CustomerEmail IS NOT NULL
                BEGIN
                    UPDATE booking.Customer SET Email = @CustomerEmail
                    WHERE Id = @CustomerId AND Email IS NULL;
                END;

                -- Public bookings wait for approval only when the business asks for it; panel bookings are confirmed.
                DECLARE @Status tinyint = CASE WHEN @Source = 0 AND @RequiresApproval = 1 THEN 0 ELSE 1 END;

                INSERT booking.Appointment
                    (BusinessId, ProfessionalId, ServiceId, CustomerId, StartsAt, EndsAt, BlockedUntil,
                     Status, Source, PriceCop, TokenHash, CreatedAt, CreatedBy)
                VALUES
                    (@BusinessId, @ProfessionalId, @ServiceId, @CustomerId, @StartsAt, @EndsAt, @BlockedUntil,
                     @Status, @Source, @PriceCop, @TokenHash, @Now, @CreatedBy);

                SET @AppointmentId = CONVERT(bigint, SCOPE_IDENTITY());

                INSERT audit.AppointmentAudit (AppointmentId, BusinessId, Action, ActorType, ActorUserId, Changes, ChangedAt)
                VALUES (@AppointmentId, @BusinessId, 0, @ActorType, @ActorUserId,
                        (SELECT @StartsAt AS startsAt, @EndsAt AS endsAt, @ProfessionalId AS professionalId,
                                @ServiceId AS serviceId, @Status AS status, @PriceCop AS priceCop
                         FOR JSON PATH, WITHOUT_ARRAY_WRAPPER),
                        @Now);

                COMMIT TRANSACTION;
            END TRY
            BEGIN CATCH
                IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
                THROW;
            END CATCH;
        END;
        """;

    /// <summary>
    /// Moves an active appointment (optionally to another professional) with the same lock strategy,
    /// excluding the appointment itself from the overlap check. Duration and buffer stay frozen.
    /// Extra errors: 50006 not found, 50007 not active.
    /// </summary>
    public const string RescheduleAppointmentProcedure = """
        CREATE OR ALTER PROCEDURE booking.usp_RescheduleAppointment
            @AppointmentId     bigint,
            @BusinessId        int,
            @NewStartsAt       datetimeoffset(0),
            @NewProfessionalId int = NULL,
            @ActorType         tinyint,
            @ActorUserId       nvarchar(450) = NULL,
            @UpdatedBy         nvarchar(256) = NULL
        AS
        BEGIN
            SET NOCOUNT ON;
            SET XACT_ABORT ON;

            DECLARE @Now               datetimeoffset(3) = SYSDATETIMEOFFSET();
            DECLARE @OldStartsAt       datetimeoffset(0);
            DECLARE @OldEndsAt         datetimeoffset(0);
            DECLARE @OldBlockedUntil   datetimeoffset(0);
            DECLARE @OldProfessionalId int;
            DECLARE @ServiceId         int;
            DECLARE @Status            tinyint;

            BEGIN TRY
                BEGIN TRANSACTION;

                -- Lock the appointment row first so two reschedules of the same appointment run one after the other.
                SELECT @OldStartsAt = a.StartsAt, @OldEndsAt = a.EndsAt, @OldBlockedUntil = a.BlockedUntil,
                       @OldProfessionalId = a.ProfessionalId, @ServiceId = a.ServiceId, @Status = a.Status
                FROM booking.Appointment AS a WITH (UPDLOCK, ROWLOCK)
                WHERE a.Id = @AppointmentId AND a.BusinessId = @BusinessId;

                IF @OldStartsAt IS NULL
                    THROW 50006, N'No encontramos la cita.', 1;

                IF @Status NOT IN (0, 1)
                    THROW 50007, N'La cita ya no está activa.', 1;

                DECLARE @ProfessionalId int = COALESCE(@NewProfessionalId, @OldProfessionalId);

                IF @ProfessionalId <> @OldProfessionalId
                BEGIN
                    IF NOT EXISTS (SELECT 1 FROM catalog.Professional AS p
                                   WHERE p.BusinessId = @BusinessId AND p.Id = @ProfessionalId AND p.IsActive = 1)
                        THROW 50002, N'El profesional no está disponible.', 1;

                    IF NOT EXISTS (SELECT 1 FROM catalog.ProfessionalService AS ps
                                   WHERE ps.BusinessId = @BusinessId AND ps.ProfessionalId = @ProfessionalId AND ps.ServiceId = @ServiceId)
                        THROW 50003, N'El profesional no presta ese servicio.', 1;
                END;

                DECLARE @NewEndsAt       datetimeoffset(0) = DATEADD(MINUTE, DATEDIFF(MINUTE, @OldStartsAt, @OldEndsAt), @NewStartsAt);
                DECLARE @NewBlockedUntil datetimeoffset(0) = DATEADD(MINUTE, DATEDIFF(MINUTE, @OldEndsAt, @OldBlockedUntil), @NewEndsAt);

                IF EXISTS (
                    SELECT 1
                    FROM booking.Appointment AS a WITH (UPDLOCK, HOLDLOCK, INDEX (IX_Appointment_BusinessId_ProfessionalId_StartsAt))
                    WHERE a.BusinessId     = @BusinessId
                      AND a.ProfessionalId = @ProfessionalId
                      AND a.StartsAt      >= DATEADD(MINUTE, -720, @NewStartsAt)
                      AND a.StartsAt       < @NewBlockedUntil
                      AND a.BlockedUntil   > @NewStartsAt
                      AND a.Status IN (0, 1)
                      AND a.Id            <> @AppointmentId)
                    THROW 50001, N'El horario ya no está disponible.', 1;

                -- A moved appointment needs a new reminder.
                UPDATE booking.Appointment
                SET StartsAt = @NewStartsAt, EndsAt = @NewEndsAt, BlockedUntil = @NewBlockedUntil,
                    ProfessionalId = @ProfessionalId, ReminderSentAt = NULL,
                    UpdatedAt = @Now, UpdatedBy = @UpdatedBy
                WHERE Id = @AppointmentId;

                INSERT audit.AppointmentAudit (AppointmentId, BusinessId, Action, ActorType, ActorUserId, Changes, ChangedAt)
                VALUES (@AppointmentId, @BusinessId, 1, @ActorType, @ActorUserId,
                        (SELECT @OldStartsAt AS [from.startsAt], @OldProfessionalId AS [from.professionalId],
                                @NewStartsAt AS [to.startsAt], @ProfessionalId AS [to.professionalId]
                         FOR JSON PATH, WITHOUT_ARRAY_WRAPPER),
                        @Now);

                COMMIT TRANSACTION;
            END TRY
            BEGIN CATCH
                IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
                THROW;
            END CATCH;
        END;
        """;

    public const string DropProcedures = """
        DROP PROCEDURE IF EXISTS booking.usp_RescheduleAppointment;
        DROP PROCEDURE IF EXISTS booking.usp_CreateAppointment;
        """;

    public const string DropReportingSchema = """
        IF SCHEMA_ID(N'reporting') IS NOT NULL EXEC (N'DROP SCHEMA reporting');
        """;
}
