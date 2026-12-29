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
}
