namespace Markwardt.Portal.Api;

/// <summary>
/// Whose password a link sets.
/// </summary>
public sealed record LinkView
{
    /// <summary>Gets the email.</summary>
    public required string Email { get; init; }
}
