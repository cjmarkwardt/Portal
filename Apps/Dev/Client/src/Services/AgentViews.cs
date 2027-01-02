namespace Markwardt.Portal.Dev.Client;

/// <summary>
/// How agents and their usage are read and named.
/// </summary>
internal static class AgentViews
{
    extension(AgentUsage usage)
    {
        /// <summary>Gets a value indicating whether what is in use is in a group behind the first.</summary>
        public bool IsInUseLater => usage.Groups.Skip(1).Any(group => group.Engines.Any(engine => engine.IsInUse));

        /// <summary>Gets what is said when nothing is available, or null when something is.</summary>
        public string? Notice => usage.IsAvailable ? null : usage.IsPaused ? "Paused" : !usage.IsAtLimit ? "Unavailable" : usage.LimitedBy is { } scope ? $"{scope} At Limit" : "At Limit";

        /// <summary>Gets the providers and models, those taking turns together and each fallback after the word then, empty when there are none.</summary>
        public string Models
            => string.Join(" then ", usage.Groups.Select(group => string.Join(", ", group.Models.Select(model => model.Titled).Distinct())).Where(names => names.Length > 0));
    }

    extension(AgentModel model)
    {
        /// <summary>Gets the provider with the model and effort, such as <c>Claude Opus 5.6 High</c>.</summary>
        public string Titled => string.Join(" ", new[] { model.Provider.ToString(), model.Model?.Capitalized, model.Effort?.Capitalized }.Where(part => part is { Length: > 0 }));
    }

    extension(IReadOnlyList<AgentChoice> agents)
    {
        /// <summary>Names an agent.</summary>
        /// <param name="agentId">The agent.</param>
        /// <returns>The name, or null when it is not among these.</returns>
        public string? Named(string? agentId)
            => agents.FirstOrDefault(agent => agent.Id == agentId)?.Name;

        /// <summary>Names groups of agents, those taking turns together and each fallback after the word then.</summary>
        /// <param name="groups">The groups.</param>
        /// <returns>The names, empty when nothing is named.</returns>
        public string Named(IReadOnlyList<IReadOnlyList<string>> groups)
            => string.Join(" then ", groups.Where(group => group.Count > 0).Select(group => string.Join(", ", group.Select(id => agents.Named(id) ?? "Not Available"))));
    }

    extension(AgentView view)
    {
        /// <summary>Gets the agent as one to pick.</summary>
        /// <returns>The choice.</returns>
        public AgentChoice Choice()
            => new() { Id = view.Agent.Id, Name = view.Agent.Name, Owner = view.Owner, Usage = view.Usage };
    }

    extension(AgentInfo agent)
    {
        /// <summary>Gets a new agent set up as this one.</summary>
        /// <returns>The agent, which has no identifier until it is saved.</returns>
        public AgentInfo Duplicate()
            => agent with { Id = string.Empty, Name = $"{(agent.Name.Length > 75 ? agent.Name[..75] : agent.Name)} Copy" };
    }

    extension(AgentChoice agent)
    {
        /// <summary>Gets the agent's name, with whose it is for one of a person.</summary>
        public string Titled => agent.Owner is { } owner ? $"{agent.Name} ({owner.Name})" : agent.Name;
    }

    extension(DefaultUse use)
    {
        /// <summary>Gets what the use is called.</summary>
        public string Titled => use switch
        {
            DefaultUse.NewChanges => "New Changes",
            DefaultUse.SideChats => "Side Chats",
            DefaultUse.TitlesAndLabels => "Titles And Labels",
            DefaultUse.LabelSuggestions => "Label Suggestions",
            _ => use.ToString(),
        };
    }
}
