namespace Markwardt.Portal.Dev.Protocol;

/// <summary>
/// Something that happened to a job.
/// </summary>
public sealed record WorkerEvent
{
    /// <summary>Its place, always rising, also across restarts.</summary>
    public required long Number { get; init; }

    /// <summary>The job.</summary>
    public required string JobId { get; init; }

    /// <summary>What happened.</summary>
    public required WorkerEventKind Kind { get; init; }

    /// <summary>What goes with it.</summary>
    public string Text { get; init; } = "";

    /// <summary>A commit.</summary>
    public string? Commit { get; init; }

    /// <summary>Whether files differ.</summary>
    public bool HasChanges { get; init; } = false;

    /// <summary>Whether a run or build succeeded.</summary>
    public bool Success { get; init; } = false;

    /// <summary>Files made.</summary>
    public IReadOnlyList<WorkerFile> Files { get; init; } = [];

    /// <summary>Tokens used since the last such event.</summary>
    public long Tokens { get; init; } = 0;

    /// <summary>The engine's usage windows.</summary>
    public IReadOnlyList<UsageWindow> Windows { get; init; } = [];

    /// <summary>When a reached limit resets.</summary>
    public DateTimeOffset? ResetsAt { get; init; }

    /// <summary>The place in the queue.</summary>
    public int Position { get; init; } = 0;

    /// <summary>Whether AI work ended before the AI had its prompt.</summary>
    public bool IsUnprompted { get; init; } = false;

    /// <summary>Whether a merge failed because the AI rejected the change.</summary>
    public bool IsRejection { get; init; } = false;

    /// <summary>Whether a build failed at its check, which the AI may be able to fix.</summary>
    public bool IsFixable { get; init; } = false;

    /// <summary>The image asked for.</summary>
    public ImageRequest? Image { get; init; }
}
