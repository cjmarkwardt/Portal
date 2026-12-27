namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Makes a portal admin an owner of a suite.
/// </summary>
public sealed record TakeOwnership : IRequest<Done>
{
    /// <summary>The suite.</summary>
    public required string SuiteId { get; init; }
}
