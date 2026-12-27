namespace Markwardt.Portal.Api;

/// <summary>
/// A token: of a link, an invite code or an access token.
/// </summary>
public sealed record TokenRequest
{
    /// <summary>Gets the token.</summary>
    public string? Token { get; init; }

    /// <summary>Gets a value indicating whether a saved token is removed.</summary>
    public bool Remove { get; init; }
}
