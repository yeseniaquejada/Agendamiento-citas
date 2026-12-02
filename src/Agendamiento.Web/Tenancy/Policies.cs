namespace Agendamiento.Web.Tenancy;

public static class Policies
{
    /// <summary>Any panel user (Admin or Professional) that belongs to a business.</summary>
    public const string Panel = "Panel";

    /// <summary>Business administrators only.</summary>
    public const string AdminOnly = "AdminOnly";
}
