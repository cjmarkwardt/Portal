namespace Markwardt.Portal.Dev;

/// <summary>A job of the worker or a runner.</summary>
internal sealed record JobData
{
    /// <summary>The identifier.</summary>
    public required string Id { get; set; }

    /// <summary>What it is.</summary>
    public JobKind Kind { get; set; }

    /// <summary>The change.</summary>
    public string ChangeId { get; set; } = "";

    /// <summary>The line whose files it reads, for what is about no change.</summary>
    public string? LineId { get; set; }

    /// <summary>The cycle whose planner it is for.</summary>
    public string? CycleId { get; set; }

    /// <summary>How many changes it may pick.</summary>
    public int Count { get; set; }

    /// <summary>The last entry of the planner's chat it takes into the brief.</summary>
    public string? UntilId { get; set; }

    /// <summary>The changes, all over, whose picks it sums up.</summary>
    public List<string> FoldedIds { get; set; } = [];

    /// <summary>The side chat whose question it answers.</summary>
    public string? ChatId { get; set; }

    /// <summary>For what only reads, when the files its runner was given were as they were.</summary>
    public DateTimeOffset? FilesTime { get; set; }

    /// <summary>The engine.</summary>
    public string? EngineId { get; set; }

    /// <summary>Model.</summary>
    public string? Model { get; set; }

    /// <summary>Effort.</summary>
    public string? Effort { get; set; }

    /// <summary>Who asked.</summary>
    public string UserId { get; set; } = "";

    /// <summary>When.</summary>
    public DateTimeOffset Created { get; set; }

    /// <summary>The computer of a local job.</summary>
    public string? ComputerId { get; set; }

    /// <summary>When a runner took it.</summary>
    public DateTimeOffset? Delivered { get; set; }

    /// <summary>A soft pause waits.</summary>
    public bool Pausing { get; set; }

    /// <summary>Who paused it.</summary>
    public string? PausedBy { get; set; }

    /// <summary>Pausing at a usage limit.</summary>
    public bool LimitPause { get; set; }

    /// <summary>Restart with new settings once paused.</summary>
    public bool Restart { get; set; }

    /// <summary>What happens now.</summary>
    public string Activity { get; set; } = "";

    /// <summary>The prompt.</summary>
    public string? Prompt { get; set; }

    /// <summary>
    /// Gets or sets the prompts people wrote that the job was given before anyone had it, which say who wrote them;
    /// empty for work Dev asks for itself, whose prompt stands as it is.
    /// </summary>
    public List<PromptData> Asked { get; set; } = [];

    /// <summary>The instructions.</summary>
    public string? Instructions { get; set; }

    /// <summary>Whether a merge may end with the AI rejecting the change.</summary>
    public bool MayReject { get; set; }

    /// <summary>Continues interrupted work.</summary>
    public bool Continue { get; set; }

    /// <summary>Earlier conversation.</summary>
    public string? History { get; set; }

    /// <summary>Files.</summary>
    public List<string> AttachmentIds { get; set; } = [];

    /// <summary>Whether whoever runs it has begun.</summary>
    public bool IsStarted { get; set; }

    /// <summary>The merged changes an update was started to bring in.</summary>
    public List<string> Includes { get; set; } = [];

    /// <summary>The state an updated change goes back to.</summary>
    public ChangeState? Before { get; set; }

    /// <summary>Prompts sent to the work after it started.</summary>
    public List<PromptData> Joined { get; set; } = [];

    /// <summary>What goes first when work waits: the lower.</summary>
    public int Priority { get; set; }

    /// <summary>Gets or sets the release it is for, rather than a change.</summary>
    public string? ReleaseId { get; set; }

    /// <summary>Gets or sets which script of the release it runs.</summary>
    public ReleaseStep? Step { get; set; }

    /// <summary>Gets or sets the agent it works for.</summary>
    public string? AgentId { get; set; }

    /// <summary>Gets or sets the agent and level it works for from when agents had levels, only read to carry it over.</summary>
    public LevelPick? Agent { get; set; }

    /// <summary>Gets or sets the agent as shown.</summary>
    public string? AgentName { get; set; }

    /// <summary>Gets or sets whose engine does it.</summary>
    public string? OwnerId { get; set; }

    /// <summary>Gets or sets a value indicating whether it is its engine owner's own work, up to their own limit.</summary>
    public bool IsOwn { get; set; }

    /// <summary>Gets or sets a value indicating whether its runner was given the services linked to the engine's account.</summary>
    public bool HasConnectors { get; set; }

    /// <summary>Gets or sets what its engine's conversation has not seen.</summary>
    public string? Missed { get; set; }

    /// <summary>Gets or sets the whole history of the change.</summary>
    public string? Record { get; set; }

    /// <summary>Gets or sets how it makes images.</summary>
    public ImageUse? Image { get; set; }

    /// <summary>Gets or sets the helpers it was handed out with, for whose engines alone use is taken in.</summary>
    public List<HelperData> Helpers { get; set; } = [];

    /// <summary>Gets or sets a value indicating whether it was handed out with helpers on its own model.</summary>
    public bool HelpsItself { get; set; }

    /// <summary>Gets or sets the agents it counts for.</summary>
    public List<string> AgentIds { get; set; } = [];

    /// <summary>Gets or sets the levels it counts for from when agents had them, only read to carry it over.</summary>
    public List<string> LevelIds { get; set; } = [];

    /// <summary>Gets or sets the states its runner was given, the product worked on first.</summary>
    public List<SourceState> Sources { get; set; } = [];

    /// <summary>Gets or sets the commit its runner last pushed.</summary>
    public string? Received { get; set; }

    /// <summary>Gets or sets what was sent back during its turn.</summary>
    public UnappliedData? Partial { get; set; }

    /// <summary>Gets or sets how many times it was tried before.</summary>
    public int Attempt { get; set; }

    /// <summary>Told to stop for maintenance, after which its change goes on by itself.</summary>
    public bool IsHeld { get; set; }
}
