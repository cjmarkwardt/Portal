namespace Markwardt.Portal.Dev.Shared;

/// <summary>Sets the default agents of a suite or a product for a use.</summary>
public sealed record SaveAgentDefault : IRequest<Done>
{
    /// <summary>The suite.</summary>
    public required string SuiteId { get; init; }

    /// <summary>The product, or null for the suite's.</summary>
    public string? ProductId { get; init; }

    /// <summary>The use and its agents, none to leave it to what it otherwise follows.</summary>
    public required AgentDefault Default { get; init; }
}
