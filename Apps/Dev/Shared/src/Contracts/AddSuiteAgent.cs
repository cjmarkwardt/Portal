namespace Markwardt.Portal.Dev.Shared;

/// <summary>Adds an own agent to a suite, or changes its sharing there.</summary>
public sealed record AddSuiteAgent : IRequest<Done>
{
    /// <summary>The suite.</summary>
    public required string SuiteId { get; init; }

    /// <summary>The agent.</summary>
    public required string AgentId { get; init; }

    /// <summary>Share With Suite: others may pick it.</summary>
    public bool IsShared { get; init; } = false;

    /// <summary>Others may use the owner's changes on it.</summary>
    public bool OthersCanUse { get; init; } = true;
}
