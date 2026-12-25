namespace Markwardt.Portal;

/// <summary>
/// Shapes a forwarded request: the portal's word about who asks, and nothing a visitor could forge or an app should not see.
/// </summary>
internal sealed class ForwardTransformer(PortalIdentity identity, IPortalCookies cookies) : HttpTransformer
{
    /// <inheritdoc />
    public override async ValueTask TransformRequestAsync(HttpContext httpContext, HttpRequestMessage proxyRequest, string destinationPrefix, CancellationToken cancellationToken)
    {
        await base.TransformRequestAsync(httpContext, proxyRequest, destinationPrefix, cancellationToken);

        List<string> dropped = [.. proxyRequest.Headers
            .Select(header => header.Key)
            .Where(name => name.StartsWith(PortalProtocol.HeaderPrefix, StringComparison.OrdinalIgnoreCase)
                || name.StartsWith("X-Forwarded-", StringComparison.OrdinalIgnoreCase)
                || name.Equals("Forwarded", StringComparison.OrdinalIgnoreCase)
                || name.Equals("Cookie", StringComparison.OrdinalIgnoreCase))];
        foreach (string name in dropped)
        {
            proxyRequest.Headers.Remove(name);
        }

        HttpRequest request = httpContext.Request;
        proxyRequest.Headers.Host = request.Host.Value;
        proxyRequest.Headers.TryAddWithoutValidation("X-Forwarded-For", httpContext.Connection.RemoteIpAddress?.ToString());
        proxyRequest.Headers.TryAddWithoutValidation("X-Forwarded-Proto", request.Scheme);
        proxyRequest.Headers.TryAddWithoutValidation("X-Forwarded-Host", request.Host.Value);
        proxyRequest.Headers.TryAddWithoutValidation(PortalProtocol.IdentityHeader, identity.Encode());
        if (cookies.Without(string.Join("; ", request.Headers.Cookie.ToArray())) is { Length: > 0 } kept)
        {
            proxyRequest.Headers.TryAddWithoutValidation("Cookie", kept);
        }
    }

    /// <inheritdoc />
    public override async ValueTask<bool> TransformResponseAsync(HttpContext httpContext, HttpResponseMessage? proxyResponse, CancellationToken cancellationToken)
    {
        bool copy = await base.TransformResponseAsync(httpContext, proxyResponse, cancellationToken);
        if (httpContext.Response.Headers.SetCookie.Count > 0)
        {
            httpContext.Response.Headers.SetCookie = httpContext.Response.Headers.SetCookie.Select(value => cookies.Confine(value!)).Where(value => value is not null).ToArray();
        }

        return copy;
    }
}
