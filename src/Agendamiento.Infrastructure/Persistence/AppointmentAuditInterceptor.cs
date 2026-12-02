using System.Text.Json;
using Agendamiento.Application.Abstractions;
using Agendamiento.Domain.Entities;
using Agendamiento.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Agendamiento.Infrastructure.Persistence;

/// <summary>
/// Fills the audit trail for changes made through EF Core (status changes from the panel).
/// Creation and rescheduling are audited inside their stored procedures.
/// </summary>
public sealed class AppointmentAuditInterceptor(ICurrentUser currentUser, TimeProvider clock) : SaveChangesInterceptor
{
    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        Audit(eventData.Context);
        return result;
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        Audit(eventData.Context);
        return ValueTask.FromResult(result);
    }

    private void Audit(DbContext? context)
    {
        if (context is null)
        {
            return;
        }

        context.ChangeTracker.DetectChanges();
        var now = clock.GetUtcNow();
        var actor = currentUser.UserName;

        foreach (var entry in context.ChangeTracker.Entries<Appointment>().Where(e => e.State == EntityState.Modified).ToList())
        {
            var appointment = entry.Entity;
            appointment.MarkUpdated(now, actor);

            var status = entry.Property(a => a.Status);
            if (!status.IsModified || Equals(status.OriginalValue, status.CurrentValue))
            {
                continue;
            }

            context.Add(new AppointmentAudit
            {
                AppointmentId = appointment.Id,
                BusinessId = appointment.BusinessId,
                Action = appointment.Status == AppointmentStatus.Cancelled ? AuditAction.Cancelled : AuditAction.StatusChanged,
                ActorType = (context as AppDbContext)?.ActorTypeOverride ?? (currentUser.UserId is null ? ActorType.System : ActorType.User),
                ActorUserId = currentUser.UserId,
                Changes = JsonSerializer.Serialize(new { from = status.OriginalValue.ToString(), to = status.CurrentValue.ToString() }),
                ChangedAt = now,
            });
        }

        // MarkUpdated changed tracked properties after the first DetectChanges.
        context.ChangeTracker.DetectChanges();
    }
}
