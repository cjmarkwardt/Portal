namespace Markwardt.Portal.Dev.Shared;

/// <summary>Pauses an agent, which stops its work at once and has new work wait, or has it go on with all of that.</summary>
public sealed record PauseAgent : IRequest<Done>
{
    /// <summary>The suite whose own agent it is, or null for a personal agent, which only its owner pauses.</summary>
    public string? SuiteId { get; init; }

    /// <summary>The agent.</summary>
    public required string AgentId { get; init; }

    /// <summary>Whether it is to be paused.</summary>
    public required bool IsPaused { get; init; }
}
