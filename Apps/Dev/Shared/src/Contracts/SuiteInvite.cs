namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// An invite link.
/// </summary>
public sealed record SuiteInvite
{
    /// <summary>The identifier.</summary>
    public required string Id { get; init; }

    /// <summary>The link.</summary>
    public required string Url { get; init; }

    /// <summary>The role those joining get.</summary>
    public required string RoleId { get; init; }

    /// <summary>How many more may join.</summary>
    public int? UsesLeft { get; init; }

    /// <summary>When it stops.</summary>
    public DateTimeOffset? Expires { get; init; }

    /// <summary>Whether new accounts need approval.</summary>
    public bool NeedsApproval { get; init; } = false;

    /// <summary>Whether people without an account can use it.</summary>
    public bool AllowsNewAccounts { get; init; } = false;
}
