namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Adds a change that is open for work, as developers do, with whatever of its handling they may settle at once.
/// It needs the discussion, the prompt, or both.
/// </summary>
public sealed record AddChange : IRequest<IdResult>
{
    /// <summary>The product.</summary>
    public required string ProductId { get; init; }

    /// <summary>The line, if known.</summary>
    public string? LineId { get; init; }

    /// <summary>What starts the change's discussion, which the AI is not told unless a prompt says it.</summary>
    public string Discussion { get; init; } = "";

    /// <summary>Files attached to the discussion.</summary>
    public IReadOnlyList<string> DiscussionAttachmentIds { get; init; } = [];

    /// <summary>The first prompt for the AI.</summary>
    public string Prompt { get; init; } = "";

    /// <summary>Files attached to the prompt.</summary>
    public IReadOnlyList<string> PromptAttachmentIds { get; init; } = [];

    /// <summary>The version the problem was seen in.</summary>
    public string? SeenInVersion { get; init; }

    /// <summary>Whether the AI starts on the prompt at once.</summary>
    public bool Start { get; init; } = false;

    /// <summary>Whether it completes by itself once its work is done.</summary>
    public bool AutoComplete { get; init; } = false;

    /// <summary>Whether it merges by itself once complete.</summary>
    public bool AutoMerge { get; init; } = false;

    /// <summary>The delay of auto update in minutes, 0 for none, or null to leave it off.</summary>
    public int? AutoUpdateMinutes { get; init; }

    /// <summary>The mode set by hand, or null for Plan, or Act where work starts at once.</summary>
    public ChangeMode? Mode { get; init; }

    /// <summary>The changes it depends on.</summary>
    public IReadOnlyList<DependencyChoice> Dependencies { get; init; } = [];

    /// <summary>Its labels.</summary>
    public IReadOnlyList<string> LabelIds { get; init; } = [];

    /// <summary>The agent chosen, or null for the default.</summary>
    public string? AgentId { get; init; }

    /// <summary>The level chosen.</summary>
    public string? LevelId { get; init; }
}
