namespace Markwardt.Portal.Dev;

/// <summary>A change.</summary>
internal sealed record ChangeData
{
    /// <summary>The identifier.</summary>
    public required string Id { get; set; }

    /// <summary>Its number.</summary>
    public int Number { get; set; }

    /// <summary>The product.</summary>
    public string ProductId { get; set; } = "";

    /// <summary>The line.</summary>
    public string? LineId { get; set; }

    /// <summary>The title.</summary>
    public string Title { get; set; } = "";

    /// <summary>Whether a person set the title.</summary>
    public bool HasOwnTitle { get; set; }

    /// <summary>What was reported.</summary>
    public string Report { get; set; } = "";

    /// <summary>The files attached to the report.</summary>
    public List<string> ReportAttachmentIds { get; set; } = [];

    /// <summary>Who reported it, empty for the cycle that made it.</summary>
    public string ReporterId { get; set; } = "";

    /// <summary>Gets or sets the role the reporter had when they reported it.</summary>
    public Role ReporterRole { get; set; }

    /// <summary>Gets or sets who wrote what was reported, when that is not the reporter, as on a replicated change.</summary>
    public string? ReportWriterId { get; set; }

    /// <summary>Gets or sets whether it was reported and no developer has opened it yet.</summary>
    public bool IsUnopened { get; set; }

    /// <summary>Gets or sets whether it is kept whole rather than compacted.</summary>
    public bool IsKept { get; set; }

    /// <summary>Gets or sets whether it was compacted.</summary>
    public bool IsCompacted { get; set; }

    /// <summary>Gets or sets when it was last cancelled.</summary>
    public DateTimeOffset? Cancelled { get; set; }

    /// <summary>Labels.</summary>
    public HashSet<string> LabelIds { get; set; } = [];

    /// <summary>Whether a person chose the labels; false when the AI did, null when neither has yet.</summary>
    public bool? OwnLabels { get; set; }

    /// <summary>The state.</summary>
    public ChangeState State { get; set; }

    /// <summary>Gets or sets whether it is being planned or done; changes from before modes are done.</summary>
    public ChangeMode Mode { get; set; }

    /// <summary>When reported.</summary>
    public DateTimeOffset Created { get; set; }

    /// <summary>When last changed.</summary>
    public DateTimeOffset Updated { get; set; }

    /// <summary>Discussion.</summary>
    public List<CommentData> Comments { get; set; } = [];

    /// <summary>Only moderators comment.</summary>
    public bool DiscussionLocked { get; set; }

    /// <summary>Prepared prompts.</summary>
    public List<PromptData> Prepared { get; set; } = [];

    /// <summary>Queued prompts.</summary>
    public List<PromptData> Queued { get; set; } = [];

    /// <summary>The AI thread.</summary>
    public List<ThreadData> Thread { get; set; } = [];

    /// <summary>The job under way.</summary>
    public string? JobId { get; set; }

    /// <summary>The job under way that writes the title and labels from the report.</summary>
    public string? TitleJobId { get; set; }

    /// <summary>Summary for an engine without the conversation.</summary>
    public string? History { get; set; }

    /// <summary>When the checkpoint was made.</summary>
    public DateTimeOffset? CheckpointTime { get; set; }

    /// <summary>The checkpoint or merged commit.</summary>
    public string? Commit { get; set; }

    /// <summary>Work after the checkpoint.</summary>
    public bool CheckpointBehind { get; set; }

    /// <summary>Files altered.</summary>
    public bool HasFiles { get; set; }

    /// <summary>The changes merged into its line that it does not have.</summary>
    public List<string> Missing { get; set; } = [];

    /// <summary>The changes it depends on.</summary>
    public List<DependencyData> Dependencies { get; set; } = [];

    /// <summary>Whether it last waited on what it depends on, so that what was held back goes on once it no longer does.</summary>
    public bool WasBlocked { get; set; }

    /// <summary>What was missing when it was last updated, so that an update that did not land is not started by itself again.</summary>
    public string? UpdateTried { get; set; }

    /// <summary>Why the last update from its line did not happen.</summary>
    public string? UpdateFailure { get; set; }

    /// <summary>Whether an update may have altered files since the AI last worked on it.</summary>
    public bool ReadAgain { get; set; }

    /// <summary>Binary files altered.</summary>
    public List<string> BinaryPaths { get; set; } = [];

    /// <summary>Whether ever worked on.</summary>
    public bool WorkedOn { get; set; }

    /// <summary>Whether the worker was told to record the commit of its line it starts from.</summary>
    public bool IsPinned { get; set; }

    /// <summary>Whether the server holds a copy of its files, which a queued job, or one on a local engine, has not made yet.</summary>
    public bool HasCopy { get; set; }

    /// <summary>Whether paused work can be continued.</summary>
    public bool Interrupted { get; set; }

    /// <summary>Why paused.</summary>
    public PauseData? Pause { get; set; }

    /// <summary>A running loop.</summary>
    public LoopData? Loop { get; set; }

    /// <summary>Completes by itself.</summary>
    public bool AutoComplete { get; set; }

    /// <summary>Who set it, empty for the cycle that made the change.</summary>
    public string? AutoCompleteBy { get; set; }

    /// <summary>
    /// Whether the last turn of work ended with auto complete on, so that the change completes once nothing stands in the
    /// way: being on completes nothing by itself.
    /// </summary>
    public bool CompletionDue { get; set; }

    /// <summary>Merges by itself.</summary>
    public bool AutoMerge { get; set; }

    /// <summary>Who set it, empty for the cycle that made the change.</summary>
    public string? AutoMergeBy { get; set; }

    /// <summary>The delay of auto update in minutes, or null when it is off.</summary>
    public int? AutoUpdateMinutes { get; set; }

    /// <summary>When the delay of auto update began to run, or null when a check is due at once.</summary>
    public DateTimeOffset? AutoUpdateFrom { get; set; }

    /// <summary>
    /// About how many minutes lie between the reports of the AI while it works, 0 for none, or null for a change from when
    /// the suite said so; read with <see cref="SuiteState.StatusMinutes" />.
    /// </summary>
    public int? StatusMinutes { get; set; }

    /// <summary>Whether the AI first says what it understood of a prompt.</summary>
    public bool ConfirmsPrompts { get; set; } = true;

    /// <summary>Why cancelled.</summary>
    public string? CancelReason { get; set; }

    /// <summary>Who cancelled it, whose reason goes with what they wrote.</summary>
    public string? CancelledBy { get; set; }

    /// <summary>Who asked for an update that waits to be started, since maintenance or a paused agent held it.</summary>
    public string? UpdateAfter { get; set; }

    /// <summary>Gets or sets the change that already covers it, when it was cancelled as a duplicate.</summary>
    public string? DuplicateOf { get; set; }

    /// <summary>Why the merge failed.</summary>
    public string? FailureReason { get; set; }

    /// <summary>Why the AI rejected the change at a merge, until a prompt's work alters its files.</summary>
    public string? RejectionReason { get; set; }

    /// <summary>Whether the merge under way was asked for despite a rejection.</summary>
    public bool MergesDespite { get; set; }

    /// <summary>Who asked for the merge.</summary>
    public string? MergeUserId { get; set; }

    /// <summary>When it joined the merge queue.</summary>
    public DateTimeOffset? MergeRequested { get; set; }

    /// <summary>When a merge waiting on a limit goes on.</summary>
    public DateTimeOffset? MergeRetryAt { get; set; }

    /// <summary>When merged.</summary>
    public DateTimeOffset? Merged { get; set; }

    /// <summary>The release it is in.</summary>
    public string? ReleaseId { get; set; }

    /// <summary>The change it was replicated from, the first of its family.</summary>
    public string? OriginalId { get; set; }

    /// <summary>Belongs on a newer line.</summary>
    public string? CompatibilityWarning { get; set; }

    /// <summary>Who took part.</summary>
    public HashSet<string> CreditIds { get; set; } = [];

    /// <summary>Those who pressed Follow, and so asked to hear what happens to it.</summary>
    public HashSet<string> FollowedByIds { get; set; } = [];

    /// <summary>When each saw it.</summary>
    public Dictionary<string, DateTimeOffset> Seen { get; set; } = new();

    /// <summary>The cycle that made it.</summary>
    public string? CycleId { get; set; }

    /// <summary>The name of that cycle, which its changes keep once it is removed.</summary>
    public string? CycleName { get; set; }

    /// <summary>A prompt whose work failed before it began, run again on resuming.</summary>
    public PromptData? Retry { get; set; }

    /// <summary>Gets or sets the agent of its work.</summary>
    public string? AgentId { get; set; }

    /// <summary>Gets or sets the agent and level of its work from when agents had levels, only read to carry it over.</summary>
    public LevelPick? Agent { get; set; }

    /// <summary>Gets or sets the engine and settings its work was last given.</summary>
    public AgentTarget? Target { get; set; }

    /// <summary>Gets or sets, for each engine that has a conversation of it, the last entry of the thread it saw.</summary>
    public Dictionary<string, string> Sessions { get; set; } = new();

    /// <summary>Gets or sets whether others may use it on its owner's unshared agent, or null to follow the agent.</summary>
    public bool? OthersCanUse { get; set; }

    /// <summary>Gets or sets the files a runner sent back during a turn that was cut off, still to be taken in.</summary>
    public UnappliedData? Unapplied { get; set; }

    /// <summary>Gets or sets a value indicating whether its title and labels still wait to be written.</summary>
    public bool NeedsTitle { get; set; }

    /// <summary>Gets or sets the runners that keep files or conversations of it.</summary>
    public HashSet<string> RunnerIds { get; set; } = [];
}
