using System.Data;
using Agendamiento.Application.Abstractions;
using Agendamiento.Application.Booking;
using Agendamiento.Application.Common;
using Agendamiento.Infrastructure.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Agendamiento.Infrastructure.Booking;

/// <summary>Calls the booking stored procedures and maps their THROW codes to <see cref="BookingErrors"/>.</summary>
public sealed class AppointmentBookingStore(AppDbContext db) : IAppointmentBookingStore
{
    public async Task<Result<long>> CreateAsync(CreateAppointmentRequest request, CancellationToken cancellationToken = default)
    {
        var appointmentId = new SqlParameter("@AppointmentId", SqlDbType.BigInt) { Direction = ParameterDirection.Output };

        var error = await ExecuteAsync(
            "booking.usp_CreateAppointment",
            [
                Int("@BusinessId", request.BusinessId),
                Int("@ProfessionalId", request.ProfessionalId),
                Int("@ServiceId", request.ServiceId),
                new SqlParameter("@StartsAt", SqlDbType.DateTimeOffset) { Value = request.StartsAt, Scale = 0 },
                NVarChar("@CustomerFullName", request.CustomerFullName, 120),
                new SqlParameter("@CustomerPhoneE164", SqlDbType.VarChar, 16) { Value = request.CustomerPhoneE164 },
                NVarChar("@CustomerEmail", request.CustomerEmail, 254),
                TinyInt("@Source", (byte)request.Source),
                new SqlParameter("@TokenHash", SqlDbType.Binary, 32) { Value = request.TokenHash },
                TinyInt("@ActorType", (byte)request.ActorType),
                NVarChar("@ActorUserId", request.ActorUserId, 450),
                NVarChar("@CreatedBy", request.CreatedBy, 256),
                appointmentId,
            ],
            cancellationToken);

        return error is null ? Result.Success((long)appointmentId.Value) : Result.Failure<long>(error);
    }

    public async Task<Result> RescheduleAsync(RescheduleAppointmentRequest request, CancellationToken cancellationToken = default)
    {
        var error = await ExecuteAsync(
            "booking.usp_RescheduleAppointment",
            [
                new SqlParameter("@AppointmentId", SqlDbType.BigInt) { Value = request.AppointmentId },
                Int("@BusinessId", request.BusinessId),
                new SqlParameter("@NewStartsAt", SqlDbType.DateTimeOffset) { Value = request.NewStartsAt, Scale = 0 },
                new SqlParameter("@NewProfessionalId", SqlDbType.Int) { Value = (object?)request.NewProfessionalId ?? DBNull.Value },
                TinyInt("@ActorType", (byte)request.ActorType),
                NVarChar("@ActorUserId", request.ActorUserId, 450),
                NVarChar("@UpdatedBy", request.UpdatedBy, 256),
            ],
            cancellationToken);

        return error is null ? Result.Success() : Result.Failure(error);
    }

    private async Task<Error?> ExecuteAsync(string procedure, SqlParameter[] parameters, CancellationToken cancellationToken)
    {
        var connection = (SqlConnection)db.Database.GetDbConnection();
        var mustClose = connection.State != ConnectionState.Open;
        if (mustClose)
        {
            await connection.OpenAsync(cancellationToken);
        }

        try
        {
            await using var command = connection.CreateCommand();
            command.CommandType = CommandType.StoredProcedure;
            command.CommandText = procedure;
            command.Transaction = (SqlTransaction?)db.Database.CurrentTransaction?.GetDbTransaction();
            command.Parameters.AddRange(parameters);

            await command.ExecuteNonQueryAsync(cancellationToken);
            return null;
        }
        catch (SqlException ex) when (MapError(ex.Number) is { } error)
        {
            return error;
        }
        finally
        {
            if (mustClose)
            {
                await connection.CloseAsync();
            }
        }
    }

    private static Error? MapError(int number) => number switch
    {
        50001 => BookingErrors.SlotTaken,
        50002 => BookingErrors.ProfessionalUnavailable,
        50003 => BookingErrors.ServiceNotOffered,
        50004 => BookingErrors.ServiceUnavailable,
        50005 => BookingErrors.BusinessUnavailable,
        50006 => BookingErrors.AppointmentNotFound,
        50007 => BookingErrors.AppointmentNotActive,
        _ => null,
    };

    private static SqlParameter Int(string name, int value) => new(name, SqlDbType.Int) { Value = value };

    private static SqlParameter TinyInt(string name, byte value) => new(name, SqlDbType.TinyInt) { Value = value };

    private static SqlParameter NVarChar(string name, string? value, int size) =>
        new(name, SqlDbType.NVarChar, size) { Value = (object?)value ?? DBNull.Value };
}
