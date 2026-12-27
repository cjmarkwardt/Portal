namespace Markwardt.Portal.Api;

/// <summary>
/// The address a link moves the account to.
/// </summary>
public sealed record EmailChangeView
{
    /// <summary>Gets the address.</summary>
    public required string Email { get; init; }
}
