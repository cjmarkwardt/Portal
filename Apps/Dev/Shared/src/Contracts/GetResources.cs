namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// What a suite uses.
/// </summary>
public sealed record GetResources : IRequest<ResourceUse>
{
    /// <summary>The suite.</summary>
    public required string SuiteId { get; init; }
}
