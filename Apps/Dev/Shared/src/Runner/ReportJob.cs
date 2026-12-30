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

    /// <summary>The files altered so far in the turn, uploaded, or null when none are sent.</summary>
    public IReadOnlyList<SourceFile>? Changed { get; init; }

    /// <summary>The files deleted so far in the turn.</summary>
    public IReadOnlyList<string>? Deleted { get; init; }

    /// <summary>Gets the tokens the work used since it last said, which count against its engine's limit at once.</summary>
    public long Tokens { get; init; }

    /// <summary>Gets the provider's usage windows as last read, or none when nothing new is known.</summary>
    public IReadOnlyList<UsageWindow> Windows { get; init; } = [];
}
