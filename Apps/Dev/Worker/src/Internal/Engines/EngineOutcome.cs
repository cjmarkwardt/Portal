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

    /// <summary>Whether the AI itself said it cannot, so asking again is no use.</summary>
    public bool IsRefusal { get; init; } = false;

    /// <summary>When a reached limit resets.</summary>
    public DateTimeOffset? ResetsAt { get; init; }
}
