namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Repeats a prompt on a change.
/// </summary>
public sealed record StartLoop : IRequest<Done>
{
    /// <summary>The change.</summary>
    public required string ChangeId { get; init; }

    /// <summary>The prompt.</summary>
    public required string Text { get; init; }

    /// <summary>Minutes between runs.</summary>
    public int IntervalMinutes { get; init; } = 0;

    /// <summary>How many at most.</summary>
    public int? MaxRuns { get; init; }

    /// <summary>When it ends.</summary>
    public DateTimeOffset? Until { get; init; }

    /// <summary>The engine, for a change not yet locked to one.</summary>
    public string? EngineId { get; init; }
}
