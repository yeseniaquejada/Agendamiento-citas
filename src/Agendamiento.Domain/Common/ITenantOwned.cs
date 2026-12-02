namespace Agendamiento.Domain.Common;

/// <summary>
/// Marks an entity that belongs to exactly one business (tenant).
/// The persistence layer applies the "Tenant" query filter to every type that implements it.
/// </summary>
public interface ITenantOwned
{
    int BusinessId { get; }
}
