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

    /// <summary>Whether handed to whoever runs it.</summary>
    public bool IsSent { get; set; }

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

    /// <summary>Place in the queue.</summary>
    public int Position { get; set; }

    /// <summary>The prompt.</summary>
    public string? Prompt { get; set; }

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

    /// <summary>A summary for an engine move.</summary>
    public bool IsMove { get; set; }

    /// <summary>The summary is by the new engine.</summary>
    public bool ByNewEngine { get; set; }

    /// <summary>Whether whoever runs it has begun.</summary>
    public bool IsStarted { get; set; }

    /// <summary>The model the prompt itself asks for.</summary>
    public string? AskedModel { get; set; }

    /// <summary>The effort the prompt itself asks for.</summary>
    public string? AskedEffort { get; set; }

    /// <summary>The merged changes an update was started to bring in.</summary>
    public List<string> Includes { get; set; } = [];

    /// <summary>The state an updated change goes back to.</summary>
    public ChangeState? Before { get; set; }

    /// <summary>Whether the change's own conversation is left alone.</summary>
    public bool IsAside { get; set; }

    /// <summary>Prompts sent to the work after it started.</summary>
    public List<PromptData> Joined { get; set; } = [];

    /// <summary>What goes first when work waits: the lower.</summary>
    public int Priority { get; set; }
}
