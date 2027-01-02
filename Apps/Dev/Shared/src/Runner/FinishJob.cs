namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Says how a job ended; files are uploaded before this.
/// </summary>
public sealed record FinishJob : IRequest<Done>
{
    /// <summary>The job.</summary>
    public required string JobId { get; init; }

    /// <summary>Whether it succeeded.</summary>
    public required bool Success { get; init; }

    /// <summary>What went wrong.</summary>
    public string? Error { get; init; }

    /// <summary>The AI's final summary.</summary>
    public string? Summary { get; init; }

    /// <summary>Whether it ended because it was paused.</summary>
    public bool Paused { get; init; } = false;

    /// <summary>The commit pushed with what the AI altered in the product worked on, or null when it altered nothing.</summary>
    public string? Pushed { get; init; }

    /// <summary>The files an action or script handed back.</summary>
    public IReadOnlyList<HandedFile> Files { get; init; } = [];

    /// <summary>When the provider says there is room again, after a usage limit.</summary>
    public DateTimeOffset? ResetsAt { get; init; }

    /// <summary>
    /// The prompts sent to the work that it took, by the jobs that brought them; the others are queued again. Null from
    /// a runner that does not say.
    /// </summary>
    public IReadOnlyList<string>? Joined { get; init; }

    /// <summary>Whether it ended before the AI had the prompt, which then has to be given again.</summary>
    public bool IsUnprompted { get; init; } = false;

    /// <summary>What the work said of itself, or null when it did not end by itself or the runner is of a version that does not say.</summary>
    public WorkReport? Report { get; init; }

    /// <summary>Tokens the work used.</summary>
    public long Tokens { get; init; } = 0;

    /// <summary>The model the work runs with, or null when that is not known.</summary>
    public string? Model { get; init; }

    /// <summary>What the provider said of its usage while it worked.</summary>
    public IReadOnlyList<UsageWindow> Windows { get; init; } = [];

    /// <summary>What its helpers used of their engines since it last said, which is not in the tokens of the work.</summary>
    public IReadOnlyList<HelperUse> HelperUses { get; init; } = [];

    /// <summary>What a runner of another version says that this one does not know.</summary>
    [JsonExtensionData]
    public IDictionary<string, JsonElement>? Other { get; init; }
}
