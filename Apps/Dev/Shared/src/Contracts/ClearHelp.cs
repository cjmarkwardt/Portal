namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Forgets the viewer's help chat in a suite.
/// </summary>
public sealed record ClearHelp : IRequest<Done>
{
    /// <summary>The suite.</summary>
    public required string SuiteId { get; init; }
}
