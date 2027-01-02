namespace Markwardt.Portal.Dev.Shared;

/// <summary>An agent that can be picked.</summary>
public sealed record AgentChoice
{
    /// <summary>Its identifier.</summary>
    public required string Id { get; init; }

    /// <summary>Its name.</summary>
    public required string Name { get; init; }

    /// <summary>Whose it is, or null for a suite agent.</summary>
    public Person? Owner { get; init; }

    /// <summary>Its models and usage.</summary>
    public required AgentUsage Usage { get; init; }
}
