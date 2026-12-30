namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Unbans one address.
/// </summary>
public sealed record UnbanAddress : IRequest<Done>
{
    /// <summary>The suite.</summary>
    public required string SuiteId { get; init; }

    /// <summary>The address.</summary>
    public required string Address { get; init; }
}
