namespace Markwardt.Portal.Dev.Protocol;

/// <summary>
/// What a suite uses.
/// </summary>
public sealed record GetSuiteResources : IRequest<ResourceUse>
{
    /// <summary>The suite.</summary>
    public required SuiteRef Suite { get; init; }
}
