namespace Markwardt.Portal.Dev.Shared;

/// <summary>Switches the agent of a change.</summary>
public sealed record SetAgent : IRequest<Done>
{
    /// <summary>The change.</summary>
    public required string ChangeId { get; init; }

    /// <summary>The agent.</summary>
    public required string AgentId { get; init; }
}
