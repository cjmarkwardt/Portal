namespace Markwardt.Portal;

/// <summary>
/// Turns a request to the portal into one for a module: the portal's word about who asks, and nothing a visitor could forge or a module should not see.
/// </summary>
internal interface IModuleRequests
{
    /// <summary>Makes the features a module's pipeline runs on.</summary>
    IFeatureCollection For(HttpContext context, PortalIdentity identity);
}

/// <inheritdoc />
internal sealed class ModuleRequests(IPortalCookies cookies) : IModuleRequests
{
    // What belongs to the connection. Everything the portal worked out about the request, such as its services, stays behind.
    private readonly Type[] shared =
    [
        typeof(IHttpResponseFeature), typeof(IHttpResponseBodyFeature), typeof(IHttpUpgradeFeature), typeof(IHttpExtendedConnectFeature),
        typeof(IHttpRequestLifetimeFeature), typeof(IHttpConnectionFeature), typeof(ITlsConnectionFeature), typeof(IHttpRequestBodyDetectionFeature),
        typeof(IHttpMaxRequestBodySizeFeature), typeof(IHttpRequestTrailersFeature), typeof(IHttpResponseTrailersFeature), typeof(IHttpResetFeature),
        typeof(IHttpBodyControlFeature), typeof(IHttpMinRequestBodyDataRateFeature), typeof(IHttpMinResponseDataRateFeature), typeof(IHttpRequestIdentifierFeature),
    ];

    /// <inheritdoc />
    public IFeatureCollection For(HttpContext context, PortalIdentity identity)
    {
        FeatureCollection features = new();
        foreach (Type type in shared)
        {
            if (context.Features[type] is { } feature)
            {
                features[type] = feature;
            }
        }

        IHttpRequestFeature original = context.Features.GetRequiredFeature<IHttpRequestFeature>();
        HeaderDictionary headers = [];
        foreach ((string name, StringValues value) in original.Headers)
        {
            if (!name.StartsWith("X-Portal-", StringComparison.OrdinalIgnoreCase)
                && !name.StartsWith("X-Forwarded-", StringComparison.OrdinalIgnoreCase)
                && !name.Equals("Forwarded", StringComparison.OrdinalIgnoreCase)
                && !name.Equals("Cookie", StringComparison.OrdinalIgnoreCase))
            {
                headers[name] = value;
            }
        }

        if (cookies.Without(string.Join("; ", context.Request.Headers.Cookie.ToArray())) is { Length: > 0 } kept)
        {
            headers["Cookie"] = kept;
        }

        features.Set<IHttpRequestFeature>(new HttpRequestFeature
        {
            Protocol = original.Protocol,
            Scheme = context.Request.Scheme,
            Method = original.Method,
            PathBase = context.Request.PathBase.Value ?? string.Empty,
            Path = context.Request.Path.Value ?? string.Empty,
            QueryString = context.Request.QueryString.Value ?? string.Empty,
            RawTarget = original.RawTarget,
            Headers = headers,
            Body = context.Request.Body,
        });
        features.Set(identity);
        return features;
    }
}
