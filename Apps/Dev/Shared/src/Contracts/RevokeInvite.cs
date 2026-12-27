namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Revokes an invite link.
/// </summary>
public sealed record RevokeInvite : IRequest<Done>
{
    /// <summary>The suite.</summary>
    public required string SuiteId { get; init; }

    /// <summary>The invite.</summary>
    public required string InviteId { get; init; }
}
