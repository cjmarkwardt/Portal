namespace Markwardt.Portal.Dev.Protocol;

/// <summary>
/// Joins a prompt to work under way.
/// </summary>
public sealed record SendToJob : IRequest<Done>
{
    /// <summary>The job.</summary>
    public required string JobId { get; init; }

    /// <summary>The prompt.</summary>
    public required string Text { get; init; }

    /// <summary>Files.</summary>
    public IReadOnlyList<JobAttachment> Attachments { get; init; } = [];
}
