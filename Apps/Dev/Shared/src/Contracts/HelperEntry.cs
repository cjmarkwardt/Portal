namespace Markwardt.Portal.Dev.Shared;

/// <summary>Who a task in a change's AI thread was handed to, and how that went.</summary>
public sealed record HelperEntry
{
    /// <summary>The agent that helps, or null for a helper on the model of the work itself.</summary>
    public string? AgentName { get; init; }

    /// <summary>How it stands.</summary>
    public required HelperState State { get; init; }

    /// <summary>Why it failed, when that is known.</summary>
    public string? Problem { get; init; }
}
