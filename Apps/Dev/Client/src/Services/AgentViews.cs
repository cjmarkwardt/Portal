namespace Markwardt.Portal.Dev.Client;

/// <summary>
/// How agents, their levels and the usage of a level are read and named.
/// </summary>
internal static class AgentViews
{
    extension(LevelUsage usage)
    {
        /// <summary>Gets a value indicating whether what is in use is in a group behind the first.</summary>
        public bool IsInUseLater => usage.Groups.Skip(1).Any(group => group.Engines.Any(engine => engine.IsInUse));

        /// <summary>Gets the engine work goes to now, or the first while none is in use.</summary>
        private UsageEngine? Current
            => usage.Groups.SelectMany(group => group.Engines).FirstOrDefault(engine => engine.IsInUse)
                ?? usage.Groups.SelectMany(group => group.Engines).FirstOrDefault();

        /// <summary>Gets a value indicating whether what work goes to now has no limit.</summary>
        public bool IsUnlimited => usage.Current?.IsUnlimited == true;

        /// <summary>Gets the fullest window on all of what work goes to now, or null when none was read.</summary>
        public UsageWindow? Shown => usage.Current?.Windows.Where(window => window.Scope is null).MaxBy(window => window.Percent);

        /// <summary>Gets what is said when nothing is available, or null when something is.</summary>
        public string? Notice => usage.IsAvailable ? null : !usage.IsAtLimit ? "Unavailable" : usage.LimitedBy is { } scope ? $"{scope} At Limit" : "At Limit";
    }

    extension(IReadOnlyList<AgentChoice> agents)
    {
        /// <summary>Finds the agent and level a pick names.</summary>
        /// <param name="pick">The pick.</param>
        /// <returns>The agent and level, or null when either is not among these.</returns>
        public (AgentChoice Agent, LevelChoice Level)? Find(AgentPick? pick)
            => pick is not null && agents.FirstOrDefault(agent => agent.Id == pick.AgentId) is { } agent
                && agent.Levels.FirstOrDefault(level => level.Id == pick.LevelId) is { } level
                    ? (agent, level)
                    : null;

        /// <summary>Names a pick as agent and level, such as <c>Daily · Standard</c>.</summary>
        /// <param name="pick">The pick.</param>
        /// <returns>The name, or null when it is not among these.</returns>
        public string? Named(AgentPick? pick)
            => agents.Find(pick) is var (agent, level) ? $"{agent.Name} · {level.Name}" : null;

        /// <summary>Names groups of picks, those taking turns together and each fallback after the word then.</summary>
        /// <param name="groups">The groups.</param>
        /// <returns>The names, empty when there is nothing to name.</returns>
        public string Named(IReadOnlyList<IReadOnlyList<AgentPick>> groups)
            => string.Join(" then ", groups.Select(group => string.Join(", ", group.Select(pick => agents.Named(pick)).OfType<string>())).Where(names => names.Length > 0));
    }

    extension(AgentView view)
    {
        /// <summary>Gets the agent as one to pick, with the usage of each level.</summary>
        /// <returns>The choice.</returns>
        public AgentChoice Choice()
            => new()
            {
                Id = view.Agent.Id,
                Name = view.Agent.Name,
                Owner = view.Owner,
                DefaultLevelId = view.Agent.DefaultLevelId,
                Levels = [.. view.Agent.Levels.Select(level => new LevelChoice { Id = level.Id, Name = level.Name, Usage = view.UsageOf(level.Id) })],
            };

        /// <summary>Gets the usage of one level.</summary>
        /// <param name="levelId">The level.</param>
        /// <returns>The usage, empty when none was given.</returns>
        public LevelUsage UsageOf(string levelId)
            => view.Usage.FirstOrDefault(usage => usage.LevelId == levelId) ?? new() { LevelId = levelId };
    }

    extension(AgentChoice agent)
    {
        /// <summary>Gets the agent's name, with whose it is for one of a person.</summary>
        public string Titled => agent.Owner is { } owner ? $"{agent.Name} ({owner.Name})" : agent.Name;

        /// <summary>Gets the pick of its default level, or of its first when that is gone.</summary>
        public AgentPick? DefaultPick
            => (agent.Levels.FirstOrDefault(level => level.Id == agent.DefaultLevelId) ?? (agent.Levels.Count > 0 ? agent.Levels[0] : null)) is { } level
                ? new() { AgentId = agent.Id, LevelId = level.Id }
                : null;
    }
}
