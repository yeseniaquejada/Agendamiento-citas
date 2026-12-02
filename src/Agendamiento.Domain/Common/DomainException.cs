namespace Agendamiento.Domain.Common;

/// <summary>A business rule was violated. Thrown only for programming errors, not for expected outcomes.</summary>
public sealed class DomainException : Exception
{
    public DomainException(string message) : base(message) { }

    public DomainException() { }

    public DomainException(string message, Exception innerException) : base(message, innerException) { }
}
