namespace Markwardt.Portal.Modules;

/// <summary>
/// Grants a <see cref="PermissionRequirement" /> to users with the permission and to administrators.
/// </summary>
internal sealed class PermissionHandler : AuthorizationHandler<PermissionRequirement>
{
    protected override Task HandleRequirementAsync(AuthorizationHandlerContext context, PermissionRequirement requirement)
    {
        if (context.User.HasClaim(PortalAuthenticationHandler.AdminClaim, "true") || context.User.HasClaim(PortalAuthenticationHandler.PermissionClaim, requirement.Permission))
        {
            context.Succeed(requirement);
        }

        return Task.CompletedTask;
    }
}
