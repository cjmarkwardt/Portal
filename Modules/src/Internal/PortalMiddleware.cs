namespace Markwardt.Portal.Modules;

/// <summary>
/// Reads who is signed in.
/// </summary>
internal sealed class PortalMiddleware(RequestDelegate next, PortalEnvironment environment)
{
    public Task Invoke(HttpContext context)
    {
        // Inside the portal the identity comes with the request as a feature, which no visitor can forge.
        PortalIdentity? identity = environment.IsHosted ? context.Features.Get<PortalIdentity>() : StandIn(context.Request);
        if (identity is not null)
        {
            context.Items[typeof(PortalIdentity)] = identity;
        }

        return next(context);
    }

    private PortalIdentity StandIn(HttpRequest request)
    {
        string url = $"{request.Scheme}://{request.Host}";
        return new PortalIdentity
        {
            User = environment.DevelopmentUser,
            PortalUrl = url,
            AppUrl = url,
            Apps = [new PortalAppLink { Name = environment.AppName, Url = url }],
        };
    }
}
