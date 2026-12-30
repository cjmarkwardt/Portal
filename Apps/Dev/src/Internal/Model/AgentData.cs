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

    /// <summary>Gets or sets its levels.</summary>
    public List<AgentLevel> Levels { get; set; } = [];

    /// <summary>Gets or sets the level selected when it is picked.</summary>
    public string DefaultLevelId { get; set; } = "";
}
