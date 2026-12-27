namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// A suite in a list.
/// </summary>
public sealed record SuiteSummary
{
    /// <summary>The identifier.</summary>
    public required string Id { get; init; }

    /// <summary>The name.</summary>
    public required string Name { get; init; }

    /// <summary>Whether in use.</summary>
    public required LifeState State { get; init; }
}
