namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Removes a member.
/// </summary>
public sealed record RemoveMember : IRequest<Done>
{
    /// <summary>The suite.</summary>
    public required string SuiteId { get; init; }

    /// <summary>The user.</summary>
    public required string UserId { get; init; }
}
