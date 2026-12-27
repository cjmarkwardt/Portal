namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Makes an invite link.
/// </summary>
public sealed record CreateInvite : IRequest<TextResult>
{
    /// <summary>The suite.</summary>
    public required string SuiteId { get; init; }

    /// <summary>The role those joining get.</summary>
    public required string RoleId { get; init; }

    /// <summary>How many may join, or null for any number.</summary>
    public int? Uses { get; init; }

    /// <summary>When it stops.</summary>
    public DateTimeOffset? Expires { get; init; }

    /// <summary>Whether new accounts need approval.</summary>
    public bool NeedsApproval { get; init; } = true;
}
