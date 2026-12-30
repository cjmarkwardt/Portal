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

    /// <summary>What is still missing for AI work, for those who can do something about it.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="userId">Who looks.</param>
    /// <returns>The steps, none for others and when nothing is missing.</returns>
    IReadOnlyList<SetupItem> Setup(SuiteState suite, string? userId);
}

/// <inheritdoc />
/// <param name="store">The state.</param>
/// <param name="access">The permissions.</param>
/// <param name="people">The users.</param>
/// <param name="agents">The agents.</param>
internal sealed class AgentViews(IStore store, IAccess access, IPeople people, IAgents agents) : IAgentViews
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
            Owner = agent.OwnerId.Length == 0 ? null : people.Person(agent.OwnerId),
            DefaultLevelId = agent.DefaultLevelId,
            Levels = [.. agent.Levels.Select(level => new LevelChoice { Id = level.Id, Name = level.Name, Usage = agents.Usage(suite, new() { AgentId = agent.Id, LevelId = level.Id }, use) })],
        };

    /// <inheritdoc />
    public IReadOnlyList<AgentData> Open(SuiteState suite)
        => [
            .. suite.Data.Agents.OrderBy(agent => agent.Name),
            .. suite.Data.Added.Where(item => item.Value.IsShared).Select(item => store.Global.Agents.Find(item.Key)).OfType<AgentData>().OrderBy(agent => agent.Name),
        ];

    /// <inheritdoc />
    public IReadOnlyList<SetupItem> Setup(SuiteState suite, string? userId)
    {
        if (userId is null || suite.Data.State == LifeState.Retired || !access.Has(suite.Data, userId, PermissionKeys.ManageAgents))
        {
            return [];
        }

        string page = $"suites/{suite.Data.UrlId}?tab=agents";
        if (Open(suite).Count == 0)
        {
            return
            [
                new() { Text = "Register a runner", Address = "agents?tab=computer", IsDone = store.Global.Runners.Any(runner => runner.UserId == userId && !runner.IsRemoved) },
                new() { Text = "Add an engine to it", Address = "agents?tab=runners", IsDone = store.Global.Engines.Any(engine => engine.OwnerId == userId) },
                new() { Text = "Make an agent from it", Address = "agents", IsDone = store.Global.Agents.Any(agent => agent.OwnerId == userId) },
                new() { Text = "Add it to the suite and share it", Address = page },
            ];
        }

        (SuiteJobKind Kind, string Name)[] kinds =
        [
            (SuiteJobKind.Merge, "merges"),
            (SuiteJobKind.Release, "releases"),
            (SuiteJobKind.Titles, "titles and labels"),
            (SuiteJobKind.LabelSuggestions, "label suggestions"),
            (SuiteJobKind.Help, "help"),
        ];
        return [.. kinds.Where(kind => agents.Job(suite, kind.Kind, null).Count == 0).Select(kind => new SetupItem { Text = $"Choose who does {kind.Name}", Address = page })];
    }
}
