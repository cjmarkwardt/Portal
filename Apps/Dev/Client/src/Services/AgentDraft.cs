namespace Markwardt.Portal.Dev.Client;

/// <summary>An agent while it is edited, so that nothing changes until it is saved.</summary>
internal sealed class AgentDraft
{
    /// <summary>The identifier, or empty for a new one.</summary>
    public string Id { get; init; } = "";

    /// <summary>The name.</summary>
    public string Name { get; set; } = "";

    /// <summary>The groups of targets.</summary>
    public List<List<TargetDraft>> Groups { get; init; } = [];

    /// <summary>The image engine, or empty for none.</summary>
    public string ImageEngineId { get; set; } = "";

    /// <summary>The image quality, or empty for the AI to choose.</summary>
    public string ImageQuality { get; set; } = "";

    /// <summary>Whether the work may also change images there are.</summary>
    public bool EditsImages { get; set; }

    /// <summary>How many pieces of work may run at once through the agent, or null for any number.</summary>
    public int? MaxSessions { get; set; }

    /// <summary>The helpers.</summary>
    public List<HelperDraft> Helpers { get; init; } = [];

    /// <summary>Whether its AI may also start helpers on its own model.</summary>
    public bool HelpsItself { get; set; }

    /// <summary>The draft of a saved agent, or of a new one.</summary>
    /// <param name="agent">The agent, or null for a new one.</param>
    /// <returns>The draft.</returns>
    public static AgentDraft From(AgentInfo? agent)
        => agent is null ? new() : new()
        {
            Id = agent.Id,
            Name = agent.Name,
            Groups = [.. agent.Groups.Where(group => group.Count > 0).Select(group => group.Select(TargetDraft.From).ToList())],
            ImageEngineId = agent.ImageEngineId ?? "",
            ImageQuality = agent.ImageQuality ?? "",
            EditsImages = agent.EditsImages,
            MaxSessions = agent.MaxSessions,
            Helpers = [.. agent.Helpers.Select(HelperDraft.From)],
            HelpsItself = agent.HelpsItself,
        };

    /// <summary>Gets what is saved of it, without targets that name nothing and groups left empty.</summary>
    /// <returns>The agent.</returns>
    public AgentInfo Saved()
        => new()
        {
            Id = Id,
            Name = Name.Trim(),
            Groups = [.. Groups.Select(group => (IReadOnlyList<AgentTarget>)[.. group.Select(target => target.Saved()).OfType<AgentTarget>()]).Where(group => group.Count > 0)],
            ImageEngineId = ImageEngineId.Length > 0 ? ImageEngineId : null,
            ImageQuality = ImageEngineId.Length > 0 && ImageQuality.Length > 0 ? ImageQuality : null,
            EditsImages = ImageEngineId.Length > 0 && EditsImages,
            MaxSessions = MaxSessions,
            Helpers = [.. Helpers.Select(helper => helper.Saved()).OfType<AgentHelper>()],
            HelpsItself = HelpsItself,
        };
}
