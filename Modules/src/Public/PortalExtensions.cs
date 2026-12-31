namespace Markwardt.Portal.Modules;

/// <summary>
/// What a module asks about a request, and limits it puts on endpoints.
/// </summary>
public static class PortalExtensions
{
    extension(IServiceCollection services)
    {
        /// <summary>
        /// Adds what <c>RequirePermission</c> and <see cref="PermissionAttribute" /> need: the user the portal names, as the
        /// request's principal. The portal does this once for all modules.
        /// </summary>
        /// <returns>The services.</returns>
        public IServiceCollection AddPortalPermissions()
        {
            services.AddAuthentication(PortalAuthenticationHandler.SchemeName)
                .AddScheme<AuthenticationSchemeOptions, PortalAuthenticationHandler>(PortalAuthenticationHandler.SchemeName, null);
            services.AddSingleton<IAuthorizationPolicyProvider, PermissionPolicyProvider>();
            services.AddSingleton<IAuthorizationHandler, PermissionHandler>();
            services.AddAuthorization();
            return services;
        }
    }

    extension(HttpContext context)
    {
        /// <summary>Gets what the portal says about the request, or <see langword="null" /> when it did not come through the portal.</summary>
        public PortalIdentity? PortalIdentity => context.Items[typeof(PortalIdentity)] as PortalIdentity;

        /// <summary>Gets the signed-in user, or <see langword="null" /> for a visitor.</summary>
        public PortalUser? PortalUser => context.PortalIdentity?.User;
    }

    extension<TBuilder>(TBuilder endpoint)
        where TBuilder : IEndpointConventionBuilder
    {
        /// <summary>
        /// Lets only users with a permission reach the endpoint.
        /// </summary>
        /// <param name="permission">The identifier of the permission in the manifest.</param>
        /// <returns>The endpoint.</returns>
        public TBuilder RequirePermission(string permission)
            => endpoint.RequireAuthorization(new PermissionAttribute(permission));
    }
}
