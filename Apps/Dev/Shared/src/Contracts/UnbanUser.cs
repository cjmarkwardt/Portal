namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Unbans an account, without giving its role back or unbanning its addresses.
/// </summary>
public sealed record UnbanUser : IRequest<Done>
{
    /// <summary>The suite.</summary>
    public required string SuiteId { get; init; }

    /// <summary>The account.</summary>
    public required string UserId { get; init; }
}
