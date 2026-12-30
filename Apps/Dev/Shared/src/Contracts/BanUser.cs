namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Bans an account from a suite, and the addresses it used there.
/// </summary>
public sealed record BanUser : IRequest<Done>
{
    /// <summary>The suite.</summary>
    public required string SuiteId { get; init; }

    /// <summary>The account.</summary>
    public required string UserId { get; init; }
}
