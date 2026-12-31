namespace Markwardt.Portal.Api;

/// <summary>
/// A token: of a link or an invite code.
/// </summary>
public sealed record TokenRequest
{
    /// <summary>Gets the token.</summary>
    public string? Token { get; init; }
}
