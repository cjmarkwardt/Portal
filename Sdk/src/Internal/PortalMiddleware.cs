namespace Markwardt.Portal.Sdk;

/// <summary>
/// Takes over the scheme and client address the portal saw, and reads who is signed in.
/// </summary>
internal sealed class PortalMiddleware(RequestDelegate next, PortalEnvironment environment)
{
    public Task Invoke(HttpContext context)
    {
        if (environment.IsHosted)
        {
            // Only the portal can open the app's socket, so its headers are trusted as they are.
            IHeaderDictionary headers = context.Request.Headers;
            if (headers["X-Forwarded-Proto"].ToString() is { Length: > 0 } scheme)
            {
                context.Request.Scheme = scheme;
            }

            if (IPAddress.TryParse(headers["X-Forwarded-For"].ToString(), out IPAddress? address))
            {
                context.Connection.RemoteIpAddress = address;
            }

            if (PortalIdentity.Decode(headers[PortalProtocol.IdentityHeader]) is { } identity)
            {
                context.Items[typeof(PortalIdentity)] = identity;
            }
        }
        else
        {
            string url = $"{context.Request.Scheme}://{context.Request.Host}";
            context.Items[typeof(PortalIdentity)] = new PortalIdentity
            {
                User = environment.DevelopmentUser,
                PortalUrl = url,
                AppUrl = url,
                Apps = [new PortalAppLink { Name = environment.AppName, Url = url }],
            };
        }

        return next(context);
    }
}
