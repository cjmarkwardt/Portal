namespace Markwardt.Portal.Dev;

/// <summary>A helper a job was handed out with.</summary>
internal sealed record HelperData
{
    /// <summary>Gets or sets its name in the job.</summary>
    public required string Name { get; set; }

    /// <summary>Gets or sets the agent it is, as shown.</summary>
    public string AgentName { get; set; } = "";

    /// <summary>Gets or sets the agents its engine was reached through, itself included.</summary>
    public List<string> AgentIds { get; set; } = [];

    /// <summary>Gets or sets the engine it runs on, which what it uses counts for.</summary>
    public required string EngineId { get; set; }

    /// <summary>Gets or sets the model.</summary>
    public string? Model { get; set; }
}
