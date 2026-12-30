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

    /// <summary>Files the AI added or altered in the product worked on.</summary>
    public IReadOnlyList<SourceFile> Changed { get; init; } = [];

    /// <summary>Files it deleted.</summary>
    public IReadOnlyList<string> Deleted { get; init; } = [];

    /// <summary>Names of files an action handed back.</summary>
    public IReadOnlyList<string> OutputFiles { get; init; } = [];

    /// <summary>When the provider says there is room again, after a usage limit.</summary>
    public DateTimeOffset? ResetsAt { get; init; }

    /// <summary>
    /// The prompts sent to the work that it took, by the jobs that brought them; the others are queued again. Null from
    /// a runner that does not say.
    /// </summary>
    public IReadOnlyList<string>? Joined { get; init; }

    /// <summary>Whether it ended before the AI had the prompt, which then has to be given again.</summary>
    public bool IsUnprompted { get; init; } = false;

    /// <summary>Tokens the work used.</summary>
    public long Tokens { get; init; } = 0;

    /// <summary>What the provider said of its usage while it worked.</summary>
    public IReadOnlyList<UsageWindow> Windows { get; init; } = [];
}
