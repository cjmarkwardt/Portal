namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// A change's page.
/// </summary>
public sealed record ChangeView
{
    /// <summary>The change.</summary>
    public required ChangeSummary Summary { get; init; }

    /// <summary>What the viewer may do on its product.</summary>
    public IReadOnlyList<string> Can { get; init; } = [];

    /// <summary>The discussion.</summary>
    public IReadOnlyList<Comment> Comments { get; init; } = [];

    /// <summary>The AI thread, empty when the viewer may not see it.</summary>
    public IReadOnlyList<ThreadEntry> Thread { get; init; } = [];

    /// <summary>Prepared prompts.</summary>
    public IReadOnlyList<Prompt> Prepared { get; init; } = [];

    /// <summary>Queued prompts, in order.</summary>
    public IReadOnlyList<Prompt> Queued { get; init; } = [];

    /// <summary>Why it is paused.</summary>
    public PauseInfo? Pause { get; init; }

    /// <summary>A running loop.</summary>
    public LoopInfo? Loop { get; init; }

    /// <summary>The engine it is locked to.</summary>
    public string? EngineId { get; init; }

    /// <summary>The model in use or chosen.</summary>
    public string? Model { get; init; }

    /// <summary>The effort in use or chosen.</summary>
    public string? Effort { get; init; }

    /// <summary>The engines the viewer may use for it.</summary>
    public IReadOnlyList<EngineChoice> Engines { get; init; } = [];

    /// <summary>The usage of the change's engine, if it has one and the viewer may see it.</summary>
    public EngineUse? Usage { get; init; }

    /// <summary>When the runnable checkpoint was made.</summary>
    public DateTimeOffset? CheckpointTime { get; init; }

    /// <summary>Whether there is work after the checkpoint.</summary>
    public bool CheckpointBehind { get; init; } = false;

    /// <summary>Whether it is being moved to another engine.</summary>
    public bool IsMoving { get; init; } = false;

    /// <summary>Whether it completes by itself.</summary>
    public bool AutoComplete { get; init; } = false;

    /// <summary>The engine used when none is chosen, if the viewer may use it.</summary>
    public string? DefaultEngineId { get; init; }

    /// <summary>Whether it merges by itself.</summary>
    public bool AutoMerge { get; init; } = false;

    /// <summary>Whether only moderators may comment.</summary>
    public bool DiscussionLocked { get; init; } = false;

    /// <summary>Why it was cancelled.</summary>
    public string? CancelReason { get; init; }

    /// <summary>The change that already covers it, when it was cancelled as a duplicate.</summary>
    public ChangeLink? DuplicateOf { get; init; }

    /// <summary>Why its merge failed.</summary>
    public string? FailureReason { get; init; }

    /// <summary>Why the AI rejected it at a merge, while only a manager can merge it.</summary>
    public string? RejectionReason { get; init; }

    /// <summary>Why its last update from its line did not happen.</summary>
    public string? UpdateFailure { get; init; }

    /// <summary>Its place in a queue, 0 when not waiting.</summary>
    public int QueuePosition { get; init; } = 0;

    /// <summary>What is happening now.</summary>
    public string? Activity { get; init; }

    /// <summary>The changes it depends on.</summary>
    public IReadOnlyList<ChangeDependency> Dependencies { get; init; } = [];

    /// <summary>The changes that depend on it, each followed by those that depend on that one.</summary>
    public IReadOnlyList<FollowUp> FollowUps { get; init; } = [];

    /// <summary>The same work on other lines.</summary>
    public IReadOnlyList<ReplicatedChange> Related { get; init; } = [];

    /// <summary>Who took part.</summary>
    public IReadOnlyList<Person> Credits { get; init; } = [];

    /// <summary>The release it is in.</summary>
    public string? ReleaseVersion { get; init; }

    /// <summary>A warning that it looks to belong to a newer line.</summary>
    public string? CompatibilityWarning { get; init; }

    /// <summary>Whether it has altered files the viewer may see.</summary>
    public bool HasFiles { get; init; } = false;

    /// <summary>A warning that another unmerged change alters the same binary or large file, which cannot be merged.</summary>
    public string? ConflictWarning { get; init; }

    /// <summary>
    /// What was reported, which starts the discussion.
    /// </summary>
    public string? Report { get; init; }

    /// <summary>Gets the files attached to what was reported.</summary>
    public IReadOnlyList<Attachment> ReportAttachments { get; init; } = [];
}
