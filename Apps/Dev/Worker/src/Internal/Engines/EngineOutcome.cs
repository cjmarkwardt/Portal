namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// The end of a run of the AI.
/// </summary>
internal sealed record EngineOutcome
{
    /// <summary>How it ended.</summary>
    public required EngineOutcomeKind Kind { get; init; }

    /// <summary>The final summary, or why it failed.</summary>
    public string Text { get; init; } = "";

    /// <summary>What the AI said of its work, or null when it did not end by itself.</summary>
    public WorkReport? Report { get; init; }

    /// <summary>When a reached limit resets.</summary>
    public DateTimeOffset? ResetsAt { get; init; }

    /// <summary>Whether it failed for want of a sign-in or a tool that can be used.</summary>
    public bool IsUnavailable { get; init; } = false;
}
