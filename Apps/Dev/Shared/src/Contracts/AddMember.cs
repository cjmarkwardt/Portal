namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Adds a portal user.
/// </summary>
public sealed record AddMember : IRequest<Done>
{
    /// <summary>The suite.</summary>
    public required string SuiteId { get; init; }

    /// <summary>The user.</summary>
    public required string UserId { get; init; }

    /// <summary>The normal role.</summary>
    public required string RoleId { get; init; }
}
