namespace Markwardt.Portal.Api;

/// <summary>
/// An email address.
/// </summary>
public sealed record EmailRequest
{
    /// <summary>Gets the address.</summary>
    public required string Email { get; init; }
}
