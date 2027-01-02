namespace Markwardt.Portal.Dev.Shared;

/// <summary>A product's own default agents.</summary>
public sealed record ProductDefaults
{
    /// <summary>The product.</summary>
    public required string ProductId { get; init; }

    /// <summary>Its name.</summary>
    public required string ProductName { get; init; }

    /// <summary>What it sets itself; any other use follows the suite.</summary>
    public IReadOnlyList<AgentDefault> Defaults { get; init; } = [];
}
