namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// A prompt repeated on a change.
/// </summary>
public sealed record LoopInfo
{
    /// <summary>The prompt.</summary>
    public required string Text { get; init; }

    /// <summary>Minutes between runs.</summary>
    public int IntervalMinutes { get; init; } = 0;

    /// <summary>How many runs at most.</summary>
    public int? MaxRuns { get; init; }

    /// <summary>When it ends.</summary>
    public DateTimeOffset? Until { get; init; }

    /// <summary>Runs made.</summary>
    public int Runs { get; init; } = 0;
}
