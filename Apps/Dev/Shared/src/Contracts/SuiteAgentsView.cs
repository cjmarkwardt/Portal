namespace Markwardt.Portal.Dev.Shared;

/// <summary>The agents of a suite.</summary>
public sealed record SuiteAgentsView
{
    /// <summary>The added personal agents and the suite agents.</summary>
    public IReadOnlyList<AgentView> Agents { get; init; } = [];

    /// <summary>The viewer's own agents not yet added.</summary>
    public IReadOnlyList<AgentView> Addable { get; init; } = [];

    /// <summary>What a suite agent's level may name.</summary>
    public IReadOnlyList<AgentChoice> Targets { get; init; } = [];

    /// <summary>What a job or a default may name: agents open to everyone who may run AI work.</summary>
    public IReadOnlyList<AgentChoice> Open { get; init; } = [];

    /// <summary>Who does each job.</summary>
    public IReadOnlyList<SuiteJob> Jobs { get; init; } = [];

    /// <summary>The suite's default agent and level.</summary>
    public AgentPick? Default { get; init; }

    /// <summary>The products' defaults.</summary>
    public IReadOnlyList<ProductDefault> Products { get; init; } = [];

    /// <summary>Whether the viewer may add their own agents.</summary>
    public bool CanAdd { get; init; } = false;

    /// <summary>Whether the viewer may make suite agents, set defaults and assign jobs.</summary>
    public bool CanManage { get; init; } = false;

    /// <summary>Whether the suite is a single product suite.</summary>
    public bool IsSingle { get; init; } = false;
}
