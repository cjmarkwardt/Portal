namespace Markwardt.Portal.Modules;

/// <summary>
/// Turns the user the portal names into the request's <see cref="ClaimsPrincipal" />.
/// </summary>
internal sealed class PortalAuthenticationHandler(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    public static string SchemeName { get; } = "Portal";

    public static string PermissionClaim { get; } = "portal:permission";

    public static string AdminClaim { get; } = "portal:admin";

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (Context.PortalUser is not { } user)
        {
            return Task.FromResult(AuthenticateResult.NoResult());
        }

        List<Claim> claims = [new(ClaimTypes.NameIdentifier, user.Id), new(ClaimTypes.Name, user.Email), new(ClaimTypes.Email, user.Email)];
        claims.AddRange(user.Roles.Select(role => new Claim(ClaimTypes.Role, role)));
        claims.AddRange(user.Permissions.Select(permission => new Claim(PermissionClaim, permission)));
        if (user.IsAdmin)
        {
            claims.Add(new Claim(AdminClaim, "true"));
        }

        ClaimsPrincipal principal = new(new ClaimsIdentity(claims, SchemeName));
        return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(principal, SchemeName)));
    }
}
