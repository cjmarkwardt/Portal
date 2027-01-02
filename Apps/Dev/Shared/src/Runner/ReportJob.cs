namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Sends what a job printed and what the AI said.
/// </summary>
public sealed record ReportJob : IRequest<Done>
{
    /// <summary>The job.</summary>
    public required string JobId { get; init; }

    /// <summary>More output.</summary>
    public string? Output { get; init; }

    /// <summary>A status update of the AI.</summary>
    public string? Status { get; init; }

    /// <summary>What it is doing or waiting for, which is shown only while so.</summary>
    public string? Activity { get; init; }

    /// <summary>How far that is, in percent, when it can be told.</summary>
    public int? Progress { get; init; }

    /// <summary>The commit pushed with what was altered so far in the turn, or null when nothing was pushed.</summary>
    public string? Pushed { get; init; }

    /// <summary>Gets the tokens the work used since it last said, which count against its engine's limit at once.</summary>
    public long Tokens { get; init; }

    /// <summary>Gets the model the work runs with, or null when that is not known.</summary>
    public string? Model { get; init; }

    /// <summary>Gets the provider's usage windows as last read, or none when nothing new is known.</summary>
    public IReadOnlyList<UsageWindow> Windows { get; init; } = [];

    /// <summary>Gets what its helpers used of their engines since it last said, which is not in the tokens of the work.</summary>
    public IReadOnlyList<HelperUse> HelperUses { get; init; } = [];

    /// <summary>Gets a task the AI handed to a helper, or that ended.</summary>
    public HelperTask? HelperTask { get; init; }
}
