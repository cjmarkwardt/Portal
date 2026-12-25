namespace Markwardt.Portal;

/// <summary>
/// The names and options of the portal's cookies, and keeping them away from apps.
/// </summary>
internal interface IPortalCookies
{
    /// <summary>Gets how long browsers keep a session cookie. The session itself ends on the server, after a time unused.</summary>
    TimeSpan Persistence { get; }

    /// <summary>Gets the cookie of a portal session.</summary>
    string Session { get; }

    /// <summary>Gets the cookie of an app session, set on the app's host.</summary>
    string App { get; }

    /// <summary>Gets the cookie that ties a sign-in to the browser that began it.</summary>
    string State(string state);

    /// <summary>Gets a cookie name of the portal with the prefix that pins it to its host.</summary>
    string Name(string name);

    /// <summary>Gets the options every cookie of the portal is set with.</summary>
    CookieOptions Options(TimeSpan? lifetime = null);

    /// <summary>Tells whether a cookie is one of the portal's.</summary>
    bool IsOwn(string name);

    /// <summary>Takes the portal's cookies out of a Cookie header.</summary>
    string Without(string header);

    /// <summary>Makes an app's Set-Cookie value harmless: none for a portal cookie, and never wider than the app's own host.</summary>
    string? Confine(string setCookie);
}

/// <inheritdoc />
internal sealed class PortalCookies(PortalConfig config) : IPortalCookies
{
    /// <inheritdoc />
    public TimeSpan Persistence { get; } = TimeSpan.FromDays(400);

    /// <inheritdoc />
    public string Session => Name("portal_session");

    /// <inheritdoc />
    public string App => Name("portal_app");

    /// <inheritdoc />
    public string State(string state) => Name($"portal_state_{state}");

    /// <inheritdoc />
    public string Name(string name) => config.IsSecure ? $"__Host-{name}" : name;

    /// <inheritdoc />
    public CookieOptions Options(TimeSpan? lifetime = null)
        => new() { HttpOnly = true, Secure = config.IsSecure, SameSite = SameSiteMode.Lax, Path = "/", MaxAge = lifetime };

    /// <inheritdoc />
    public bool IsOwn(string name)
    {
        string bare = name.Trim();
        foreach (string prefix in (string[])["__Host-", "__Secure-"])
        {
            if (bare.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                bare = bare[prefix.Length..];
            }
        }

        return bare.StartsWith("portal_", StringComparison.OrdinalIgnoreCase);
    }

    /// <inheritdoc />
    public string Without(string header)
        => string.Join("; ", header.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Where(pair => !IsOwn(pair.Split('=')[0])));

    /// <inheritdoc />
    public string? Confine(string setCookie)
    {
        string[] parts = setCookie.Split(';');
        if (IsOwn(parts[0].Split('=')[0]))
        {
            return null;
        }

        return string.Join(';', parts.Where((part, index) => index == 0 || !part.TrimStart().StartsWith("domain", StringComparison.OrdinalIgnoreCase)));
    }
}
