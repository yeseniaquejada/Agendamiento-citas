using Microsoft.AspNetCore.Identity;

namespace Agendamiento.Infrastructure.Identity;

/// <summary>Panel user (business admin or professional). End customers never have an account.</summary>
public class ApplicationUser : IdentityUser
{
    /// <summary>Business the user works for. Null is reserved for a future platform owner.</summary>
    public int? BusinessId { get; set; }

    public string FullName { get; set; } = string.Empty;
}

public static class Roles
{
    public const string Admin = "Admin";
    public const string Professional = "Professional";

    // Fixed ids so the roles can be seeded by the migration.
    internal const string AdminId = "6c1a3f5e-8f8a-4d0b-9a55-2f0c8f2b1a01";
    internal const string ProfessionalId = "6c1a3f5e-8f8a-4d0b-9a55-2f0c8f2b1a02";
}

public static class AppClaimTypes
{
    /// <summary>Business of the signed-in user. The panel resolves the tenant from this claim, never from the URL.</summary>
    public const string BusinessId = "business_id";

    public const string BusinessTimeZone = "business_tz";

    public const string FullName = "full_name";

    /// <summary>Professional linked to the user. Professionals only see their own agenda.</summary>
    public const string ProfessionalId = "professional_id";
}
