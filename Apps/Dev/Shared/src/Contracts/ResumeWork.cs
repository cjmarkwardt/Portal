namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Continues paused work.
/// </summary>
public sealed record ResumeWork : IRequest<Done>
{
    /// <summary>The change.</summary>
    public required string ChangeId { get; init; }
}
