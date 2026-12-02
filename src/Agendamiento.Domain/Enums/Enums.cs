namespace Agendamiento.Domain.Enums;

// Numeric values are persisted (tinyint) and used by the stored procedures: never renumber them.

public enum AppointmentStatus : byte
{
    Pending = 0,
    Confirmed = 1,
    Completed = 2,
    Cancelled = 3,
    NoShow = 4,
}

public enum AppointmentSource : byte
{
    Public = 0,
    Panel = 1,
}

public enum AuditAction : byte
{
    Created = 0,
    Rescheduled = 1,
    StatusChanged = 2,
    Cancelled = 3,
}

public enum ActorType : byte
{
    User = 0,
    CustomerToken = 1,
    System = 2,
}

public enum NotificationType : byte
{
    Confirmation = 0,
    Reminder = 1,
    Cancellation = 2,
}

public enum NotificationChannel : byte
{
    Email = 0,
}

public enum NotificationStatus : byte
{
    Pending = 0,
    Sent = 1,
    Failed = 2,
}
