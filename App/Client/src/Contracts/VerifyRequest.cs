namespace Markwardt.Portal.Api;

/// <summary>
/// Giving or removing a checkmark.
/// </summary>
public sealed record VerifyRequest
{
    /// <summary>Gets whether the account is to have it.</summary>
    public required bool Verified { get; init; }

    /// <summary>Gets the name that was looked at.</summary>
    public string Name { get; init; } = string.Empty;
}
