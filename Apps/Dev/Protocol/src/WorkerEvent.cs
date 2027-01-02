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

    /// <summary>Whether a script run succeeded.</summary>
    public bool Success { get; init; } = false;

    /// <summary>Files made.</summary>
    public IReadOnlyList<WorkerFile> Files { get; init; } = [];

    /// <summary>Tokens used since the last such event.</summary>
    public long Tokens { get; init; } = 0;

    /// <summary>The model AI work runs with, or null when that is not known.</summary>
    public string? Model { get; init; }

    /// <summary>The engine's usage windows.</summary>
    public IReadOnlyList<UsageWindow> Windows { get; init; } = [];

    /// <summary>What a helper used of its own engine, which is not in the tokens.</summary>
    public HelperUse? HelperUse { get; init; }

    /// <summary>A task handed to a helper, or that ended.</summary>
    public HelperTask? HelperTask { get; init; }

    /// <summary>When a reached limit resets.</summary>
    public DateTimeOffset? ResetsAt { get; init; }

    /// <summary>The place in the queue.</summary>
    public int Position { get; init; } = 0;

    /// <summary>Whether AI work ended before the AI had its prompt.</summary>
    public bool IsUnprompted { get; init; } = false;

    /// <summary>What the AI said of its work as it ended, or null when it did not end by itself.</summary>
    public WorkReport? Report { get; init; }

    /// <summary>Whether AI work failed for want of a sign-in or a tool that can be used.</summary>
    public bool IsUnavailable { get; init; } = false;

    /// <summary>The image asked for.</summary>
    public ImageRequest? Image { get; init; }

    /// <summary>The folder with the files given for it, where those made are put too; each is named by <see cref="ImageFiles" />.</summary>
    public string? ImageFolder { get; init; }

    /// <summary>What is asked of the journals.</summary>
    public JournalCall? Journal { get; init; }
}
