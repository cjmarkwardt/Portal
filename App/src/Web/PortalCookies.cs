namespace Markwardt.Portal;

/// <summary>
/// The sign-in cookie, one for the portal's own host and every module's below its domain.
/// </summary>
internal interface IPortalCookies
{
    /// <summary>Gets the name of the cookie.</summary>
    string Session { get; }

    /// <summary>Gets how the cookie is set and taken away.</summary>
    /// <param name="lifetime">How long the browser keeps it, or <see langword="null" /> when taking it away.</param>
    /// <returns>The options.</returns>
    CookieOptions Options(TimeSpan? lifetime = null);

    /// <summary>Gets the name of the cookie a browser keeps for a code it was asked to enter.</summary>
    /// <param name="purpose">What the code is for.</param>
    /// <returns>The name.</returns>
    string Code(CodePurpose purpose);

    /// <summary>Gets how that cookie is set and taken away: for the one address that asked, and sent by no other site.</summary>
    /// <param name="lifetime">How long the browser keeps it, or <see langword="null" /> when taking it away.</param>
    /// <returns>The options.</returns>
    CookieOptions CodeOptions(TimeSpan? lifetime = null);
}

/// <inheritdoc />
internal sealed class PortalCookies(PortalConfig config) : IPortalCookies
{
    /// <inheritdoc />
    public string Session => config.IsSecure ? "__Secure-portal_session" : "portal_session";

    /// <inheritdoc />
    public CookieOptions Options(TimeSpan? lifetime = null)
        => new()
        {
            HttpOnly = true,
            Secure = config.IsSecure,
            SameSite = SameSiteMode.Lax,
            Path = "/",
            MaxAge = lifetime,

            // A browser takes no cookie for a whole domain of one label, such as localhost, so it stays with its host there.
            Domain = config.Domain.Contains('.') ? config.Domain : null,
        };

    /// <inheritdoc />
    public string Code(CodePurpose purpose)
        => $"{(config.IsSecure ? "__Host-" : string.Empty)}portal_code_{purpose.ToString().ToLowerInvariant()}";

    /// <inheritdoc />
    public CookieOptions CodeOptions(TimeSpan? lifetime = null)
        => new() { HttpOnly = true, Secure = config.IsSecure, SameSite = SameSiteMode.Strict, Path = "/", MaxAge = lifetime };
}
