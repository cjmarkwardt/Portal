namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// A member's role on one product.
/// </summary>
public sealed record MemberOverride
{
    /// <summary>The product's name.</summary>
    public required string ProductName { get; init; }

    /// <summary>The role there.</summary>
    public required Role Role { get; init; }
}
