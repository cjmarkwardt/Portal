namespace Markwardt.Portal.Dev.Shared;

/// <summary>A product's own default agent.</summary>
public sealed record ProductDefault
{
    /// <summary>The product.</summary>
    public required string ProductId { get; init; }

    /// <summary>Its name.</summary>
    public required string ProductName { get; init; }

    /// <summary>The default, or null to follow the suite.</summary>
    public AgentPick? Pick { get; init; }
}
