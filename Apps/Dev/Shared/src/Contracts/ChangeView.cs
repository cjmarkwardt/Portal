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

    /// <summary>When the runnable checkpoint was made.</summary>
    public DateTimeOffset? CheckpointTime { get; init; }

    /// <summary>Whether there is work after the checkpoint.</summary>
    public bool CheckpointBehind { get; init; } = false;

    /// <summary>Whether it completes by itself.</summary>
    public bool AutoComplete { get; init; } = false;

    /// <summary>Whether it merges by itself.</summary>
    public bool AutoMerge { get; init; } = false;

    /// <summary>The delay of auto update in minutes, 0 for none, or null when it is off.</summary>
    public int? AutoUpdateMinutes { get; init; }

    /// <summary>About how many minutes lie between the reports of the AI while it works, 0 for none.</summary>
    public int StatusMinutes { get; init; }

    /// <summary>Whether the AI first says what it understood of a prompt.</summary>
    public bool ConfirmsPrompts { get; init; } = false;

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

    /// <summary>Whether an update someone asked for waits for an agent.</summary>
    public bool IsUpdateWaiting { get; init; } = false;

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

    /// <summary>Who wrote what was reported.</summary>
    public Person? ReportAuthor { get; init; }

    /// <summary>Whether the viewer may edit what was reported.</summary>
    public bool CanEditReport { get; init; } = false;

    /// <summary>Whether the viewer may cancel it.</summary>
    public bool CanCancel { get; init; } = false;

    /// <summary>Whether it is kept whole rather than compacted.</summary>
    public bool IsKept { get; init; } = false;

    /// <summary>Whether its AI conversation, prompts and files were removed for good.</summary>
    public bool IsCompacted { get; init; } = false;

    /// <summary>Gets the files attached to what was reported.</summary>
    public IReadOnlyList<Attachment> ReportAttachments { get; init; } = [];

    /// <summary>The agent of its work, or what would be used.</summary>
    public ChangeAgent? Agent { get; init; }

    /// <summary>The agents the viewer may switch it to.</summary>
    public IReadOnlyList<AgentChoice> Agents { get; init; } = [];

    /// <summary>The default agents for its side chats, or none for the change's own.</summary>
    public IReadOnlyList<IReadOnlyList<string>> SideChatAgentIds { get; init; } = [];

    /// <summary>Whether the viewer may ban the reporter from the suite.</summary>
    public bool CanBanReporter { get; init; } = false;

    /// <summary>Whether the viewer may switch its mode.</summary>
    public bool CanSetMode { get; init; } = false;

    /// <summary>Whether a waiting merge can be taken out by the viewer.</summary>
    public bool CanWithdraw { get; init; } = false;
}
