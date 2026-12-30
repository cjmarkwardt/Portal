namespace Markwardt.Portal.Dev.Shared;

/// <summary>Deletes a personal agent, or removes an agent from a suite.</summary>
public sealed record RemoveAgent : IRequest<Done>
{
    /// <summary>The suite, or null to delete a personal agent.</summary>
    public string? SuiteId { get; init; }

    /// <summary>The agent.</summary>
    public required string AgentId { get; init; }
}
