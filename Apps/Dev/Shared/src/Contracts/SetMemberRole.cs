namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Sets a member's role in a suite, or on one of its products.
/// </summary>
public sealed record SetMemberRole : IRequest<Done>
{
    /// <summary>The suite.</summary>
    public required string SuiteId { get; init; }

    /// <summary>The user.</summary>
    public required string UserId { get; init; }

    /// <summary>The product whose role is set, or null for the suite's.</summary>
    public string? ProductId { get; init; }

    /// <summary>The role. Null, for a product, leaves the member the suite's.</summary>
    public Role? Role { get; init; }
}
