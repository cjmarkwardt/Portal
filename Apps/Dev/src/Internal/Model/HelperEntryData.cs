namespace Markwardt.Portal.Dev;

/// <summary>That an entry of an AI thread is a task handed to a helper, and how that went.</summary>
internal sealed record HelperEntryData
{
    /// <summary>Gets or sets the job whose AI handed it over.</summary>
    public required string JobId { get; set; }

    /// <summary>Gets or sets what tells the task from the others of the job.</summary>
    public required string TaskId { get; set; }

    /// <summary>Gets or sets the agent that helps, or null for a helper on the model of the work itself.</summary>
    public string? AgentName { get; set; }

    /// <summary>Gets or sets how it stood when last heard of.</summary>
    public HelperState State { get; set; }

    /// <summary>Gets or sets why it failed.</summary>
    public string? Problem { get; set; }
}
