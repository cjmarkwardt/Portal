namespace Markwardt.Portal.Dev.Client;

/// <summary>A level of an agent while it is edited.</summary>
internal sealed class LevelDraft
{
    /// <summary>The identifier, which a new level is given here.</summary>
    public string Id { get; init; } = Guid.NewGuid().ToString("n");

    /// <summary>The name.</summary>
    public string Name { get; set; } = "";

    /// <summary>The groups of targets.</summary>
    public List<List<TargetDraft>> Groups { get; init; } = [];

    /// <summary>The image engine, or empty for none.</summary>
    public string ImageEngineId { get; set; } = "";

    /// <summary>The image model, or empty for the service's own choice.</summary>
    public string ImageModel { get; set; } = "";

    /// <summary>The image quality, or empty for the AI to choose.</summary>
    public string ImageQuality { get; set; } = "";

    /// <summary>How many pieces of work may run at once through the level, or null for any number.</summary>
    public int? MaxSessions { get; set; }

    /// <summary>The draft of a saved level.</summary>
    /// <param name="level">The level.</param>
    /// <returns>The draft.</returns>
    public static LevelDraft From(AgentLevel level)
        => new()
        {
            Id = level.Id,
            Name = level.Name,
            Groups = [.. level.Groups.Where(group => group.Count > 0).Select(group => group.Select(TargetDraft.From).ToList())],
            ImageEngineId = level.ImageEngineId ?? "",
            ImageModel = level.ImageModel ?? "",
            ImageQuality = level.ImageQuality ?? "",
            MaxSessions = level.MaxSessions,
        };

    /// <summary>Gets what is saved of it, without targets that name nothing and groups left empty.</summary>
    /// <returns>The level.</returns>
    public AgentLevel Saved()
        => new()
        {
            Id = Id,
            Name = Name.Trim(),
            Groups = [.. Groups.Select(group => (IReadOnlyList<AgentTarget>)[.. group.Select(target => target.Saved()).OfType<AgentTarget>()]).Where(group => group.Count > 0)],
            ImageEngineId = ImageEngineId.Length > 0 ? ImageEngineId : null,
            ImageModel = ImageEngineId.Length > 0 && ImageModel.Length > 0 ? ImageModel : null,
            ImageQuality = ImageEngineId.Length > 0 && ImageQuality.Length > 0 ? ImageQuality : null,
            MaxSessions = MaxSessions,
        };
}
