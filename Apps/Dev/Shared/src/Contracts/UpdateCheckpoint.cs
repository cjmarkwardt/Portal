namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Updates the runnable checkpoint.
/// </summary>
public sealed record UpdateCheckpoint : IRequest<Done>
{
    /// <summary>The change.</summary>
    public required string ChangeId { get; init; }
}
