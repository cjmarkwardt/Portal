namespace Markwardt.Portal.Dev.Shared;

/// <summary>Switches the agent or level of a change.</summary>
public sealed record SetAgent : IRequest<Done>
{
    /// <summary>The change.</summary>
    public required string ChangeId { get; init; }

    /// <summary>The agent and level.</summary>
    public required AgentPick Pick { get; init; }
}
