namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Makes the same work a change on another line.
/// </summary>
public sealed record Replicate : IRequest<IdResult>
{
    /// <summary>The change.</summary>
    public required string ChangeId { get; init; }

    /// <summary>The line.</summary>
    public required string LineId { get; init; }
}
