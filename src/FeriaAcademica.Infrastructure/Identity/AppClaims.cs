using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;

namespace FeriaAcademica.Infrastructure.Identity;

public static class AppClaims
{
    public const string SuperAdmin = "feria:superadmin";
    public const string SuperAdminPolicy = "SuperAdmin";
    public const string Coordinator = "feria:coordinator";
    public const string CoordinatorPolicy = "Coordinator";
    /// <summary>Super admin or coordinator: the lists both of them need.</summary>
    public const string StaffPolicy = "Staff";
}

/// <summary>Adds the global role claims to the session cookie, so the policy needs no database lookup per request.</summary>
internal sealed class AppClaimsPrincipalFactory(UserManager<ApplicationUser> users, IOptions<IdentityOptions> options)
    : UserClaimsPrincipalFactory<ApplicationUser>(users, options)
{
    protected override async Task<ClaimsIdentity> GenerateClaimsAsync(ApplicationUser user)
    {
        var identity = await base.GenerateClaimsAsync(user);
        if (user.IsSuperAdmin) identity.AddClaim(new Claim(AppClaims.SuperAdmin, "true"));
        if (user.IsCoordinator) identity.AddClaim(new Claim(AppClaims.Coordinator, "true"));
        return identity;
    }
}
