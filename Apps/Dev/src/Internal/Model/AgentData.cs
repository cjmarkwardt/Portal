namespace Markwardt.Portal.Dev;

/// <summary>An agent: a person's own, or a suite's.</summary>
internal sealed record AgentData
{
    /// <summary>Gets or sets its identifier.</summary>
    public required string Id { get; set; }

    /// <summary>Gets or sets whose it is, or empty for a suite agent.</summary>
    public string OwnerId { get; set; } = "";

    /// <summary>Gets or sets its name.</summary>
    public string Name { get; set; } = "";

    /// <summary>Gets or sets its targets, in groups that take turns and fall back.</summary>
    public IReadOnlyList<IReadOnlyList<AgentTarget>> Groups { get; set; } = [];

    /// <summary>Gets or sets the image engine its work makes images with.</summary>
    public string? ImageEngineId { get; set; }

    /// <summary>Gets or sets the image model it named while an agent could, only read to give it to the image engine.</summary>
    public string? ImageModel { get; set; }

    /// <summary>Gets or sets the image quality, or null for the AI to choose.</summary>
    public string? ImageQuality { get; set; }

    /// <summary>Gets or sets a value indicating whether its work may also change images there are.</summary>
    public bool EditsImages { get; set; }

    /// <summary>Gets or sets how many pieces of work may run at once through it, or null for any number.</summary>
    public int? MaxSessions { get; set; }

    /// <summary>Gets or sets a value indicating whether its owner paused it, so that no work runs through it.</summary>
    public bool IsPaused { get; set; }

    /// <summary>Gets or sets the agents its AI may hand tasks to.</summary>
    public IReadOnlyList<AgentHelper> Helpers { get; set; } = [];

    /// <summary>Gets or sets a value indicating whether its AI may also hand tasks to helpers on its own model.</summary>
    public bool HelpsItself { get; set; }

    /// <summary>
    /// Gets or sets the agent and level it was while agents had levels, by which records from then name it, such as
    /// those of a suite restored from an old backup. Null for one made since.
    /// </summary>
    public LevelPick? Origin { get; set; }

    /// <summary>Gets or sets the levels from when agents had them, only read to make agents of them.</summary>
    public List<LevelData> Levels { get; set; } = [];

    /// <summary>Gets or sets which of those levels was the default, only read with them.</summary>
    public string DefaultLevelId { get; set; } = "";
}
