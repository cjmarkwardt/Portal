namespace Markwardt.Portal.Dev.Client;

/// <summary>An agent while it is edited, so that nothing changes until it is saved.</summary>
internal sealed class AgentDraft
{
    /// <summary>The identifier, or empty for a new one.</summary>
    public string Id { get; init; } = "";

    /// <summary>The name.</summary>
    public string Name { get; set; } = "";

    /// <summary>The levels.</summary>
    public List<LevelDraft> Levels { get; init; } = [];

    /// <summary>The level selected when the agent is picked.</summary>
    public string DefaultLevelId { get; set; } = "";

    /// <summary>The draft of a saved agent, or of a new one with its first level.</summary>
    /// <param name="agent">The agent, or null for a new one.</param>
    /// <returns>The draft.</returns>
    public static AgentDraft From(AgentInfo? agent)
    {
        if (agent is null)
        {
            LevelDraft first = new() { Name = "Standard" };
            return new() { Levels = [first], DefaultLevelId = first.Id };
        }

        return new() { Id = agent.Id, Name = agent.Name, Levels = [.. agent.Levels.Select(LevelDraft.From)], DefaultLevelId = agent.DefaultLevelId };
    }

    /// <summary>Removes a level; the default passes to the first of those left.</summary>
    /// <param name="level">The level.</param>
    public void Remove(LevelDraft level)
    {
        Levels.Remove(level);
        if (DefaultLevelId == level.Id && Levels.Count > 0)
        {
            DefaultLevelId = Levels[0].Id;
        }
    }

    /// <summary>Gets what is saved of it.</summary>
    /// <returns>The agent.</returns>
    public AgentInfo Saved()
        => new()
        {
            Id = Id,
            Name = Name.Trim(),
            Levels = [.. Levels.Select(level => level.Saved())],
            DefaultLevelId = Levels.Any(level => level.Id == DefaultLevelId) || Levels.Count == 0 ? DefaultLevelId : Levels[0].Id,
        };
}
