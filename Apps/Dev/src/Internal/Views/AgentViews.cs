namespace Markwardt.Portal.Dev;

/// <summary>What a viewer is shown of agents; only within <see cref="IStore.Run{T}" />.</summary>
internal interface IAgentViews
{
    /// <summary>The agents of a suite a user may put work on.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="use">For whom and on what.</param>
    /// <param name="also">An agent listed although they may not put work on it, such as the one a change is on.</param>
    /// <returns>The agents.</returns>
    IReadOnlyList<AgentChoice> Choices(SuiteState suite, AgentUse use, string? also = null);

    /// <summary>An agent of a suite as something to pick.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="agent">The agent.</param>
    /// <param name="use">For whom and on what.</param>
    /// <returns>The choice.</returns>
    AgentChoice Choice(SuiteState suite, AgentData agent, AgentUse use);

    /// <summary>The agents of a suite everyone who may run AI work may pick.</summary>
    /// <param name="suite">The suite.</param>
    /// <returns>Suite agents, then the shared ones.</returns>
    IReadOnlyList<AgentData> Open(SuiteState suite);

}

/// <inheritdoc />
/// <param name="store">The state.</param>
/// <param name="people">The users.</param>
/// <param name="agents">The agents.</param>
internal sealed class AgentViews(IStore store, IPeople people, IAgents agents) : IAgentViews
{
    /// <inheritdoc />
    public IReadOnlyList<AgentChoice> Choices(SuiteState suite, AgentUse use, string? also = null)
    {
        List<AgentData> listed = [.. Open(suite)];
        listed.AddRange(suite.Data.Added.Keys.Except(listed.Select(agent => agent.Id))
            .Select(store.Global.Agents.Find)
            .OfType<AgentData>()
            .Where(agent => agent.OwnerId == use.UserId || agent.Id == also));
        return [.. listed.Select(agent => Choice(suite, agent, use))];
    }

    /// <inheritdoc />
    public AgentChoice Choice(SuiteState suite, AgentData agent, AgentUse use)
        => new()
        {
            Id = agent.Id,
            Name = agent.Name,
            Owner = agent.OwnerId.Length == 0 ? null : people.Person(agent.OwnerId, suite.Data),
            DefaultLevelId = agent.DefaultLevelId,
            Levels = [.. agent.Levels.Select(level => new LevelChoice { Id = level.Id, Name = level.Name, Usage = agents.Usage(suite, new() { AgentId = agent.Id, LevelId = level.Id }, use) })],
        };

    /// <inheritdoc />
    public IReadOnlyList<AgentData> Open(SuiteState suite)
        => [
            .. suite.Data.Agents.OrderBy(agent => agent.Name),
            .. suite.Data.Added.Where(item => item.Value.IsShared).Select(item => store.Global.Agents.Find(item.Key)).OfType<AgentData>().OrderBy(agent => agent.Name),
        ];

}
